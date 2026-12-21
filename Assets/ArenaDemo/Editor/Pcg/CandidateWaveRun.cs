using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    // SessionState 只保存本次运行的所有权，输入与结果保存在项目根 Pcg。
    [InitializeOnLoad]
    public static class CandidateWaveRun
    {
        const string ActiveKey = "ArenaDemo.Pcg.WaveRun.Active";
        const string StartedKey = "ArenaDemo.Pcg.WaveRun.Started";
        const string SimulationStartedKey = "ArenaDemo.Pcg.WaveRun.SimulationStarted";
        const string BackgroundOverrideKey = "ArenaDemo.Pcg.WaveRun.BackgroundOverride";
        const double TimeoutSeconds = 300;
        static CandidateWaveReport report;
        static CandidateWaveVerifier verifier;
        static readonly HashSet<Entity> seen = new HashSet<Entity>();
        static bool stopping;

        [Serializable]
        sealed class RunRequest
        {
            public string runId, candidateHash, createdUtc, scenePath, inputPolicy;
            public string runMode, strategyId, unityVersion, runtimeModuleVersionId, monsterCatalogHash;
            public uint requestedSeed, effectiveSeed;
            public double timeoutSeconds;
        }

        static CandidateWaveRun()
        {
            WaveSpawnSystem.WaveSpawned += OnWaveSpawned;
            ArenaBootstrap.OverrideEditorInput += OverrideInput;
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.quitting += OnQuitting;
            Application.logMessageReceived += OnLog;
        }

        public static CandidateWaveReport Start(string candidateJson, uint seed) =>
            Start(candidateJson, seed, CandidateWaveReport.WaveCheck);

        public static CandidateWaveReport StartMatchObservation(string candidateJson, uint seed) =>
            Start(candidateJson, seed, CandidateWaveReport.MatchObservation);

        static CandidateWaveReport Start(string candidateJson, uint seed, string runMode)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("请先退出运行模式并等待编译完成。");
            if (!string.IsNullOrEmpty(SessionState.GetString(ActiveKey, "")))
                throw new InvalidOperationException("已有候选观测正在结束，请先读取其结果。");

            if (seed == 0) throw new ArgumentOutOfRangeException(nameof(seed), "种子必须大于零。");

            string id = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string hash = PcgFingerprint.Hash(candidateJson);
            report = new CandidateWaveReport
            {
                runId = id, seed = seed, candidateHash = hash, status = "running", waveStatus = "running",
                runMode = runMode, strategyId = CandidateWaveReport.CenterHoldStrategy
            };
            stopping = false;
            seen.Clear();
            string directory = RunDirectory(id);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "candidate.json"), candidateJson ?? "");
            var request = new RunRequest
            {
                runId = id, candidateHash = hash, createdUtc = DateTime.UtcNow.ToString("O"),
                scenePath = ArenaSceneSetup.ScenePath, inputPolicy = "固定地面原点圆圈；屏蔽鼠标、R 和重开按钮；场景默认属性。",
                runMode = runMode, strategyId = report.strategyId, unityVersion = Application.unityVersion,
                requestedSeed = seed, effectiveSeed = report.seed, timeoutSeconds = TimeoutSeconds
            };
            File.WriteAllText(Path.Combine(directory, "request.json"), JsonUtility.ToJson(request, true));

            try
            {
                LevelData level;
                try
                {
                    level = ParseCandidate(candidateJson);
                    var rules = new WaveGenerationRules();
                    if (level.waves.Length > rules.maxWaves)
                        throw new ArgumentException("候选波次数超过当前生成规则上限。");
                    foreach (var wave in level.waves)
                    {
                        long count = 0;
                        foreach (var group in wave.groups) count += group.count;
                        if (count > rules.absoluteMaxPerWave)
                            throw new ArgumentException("候选单波怪物数量超过当前生成规则上限。");
                    }
                }
                catch (Exception e)
                {
                    Finish("invalid", "候选输入无效：" + e.Message, false);
                    return Get(id);
                }
                verifier = new CandidateWaveVerifier(level, report);
                Save();
                SessionState.SetString(ActiveKey, id);
                SessionState.SetString(StartedKey, DateTime.UtcNow.ToString("O"));
                CandidatePlaySession.StartSnapshot(candidateJson, Path.Combine(directory, "candidate.json"), report.seed, id);
            }
            catch (Exception e)
            {
                Finish("error", "无法启动候选观测：" + e.Message, false);
            }
            return Get(id);
        }

        public static CandidateWaveReport Get(string runId)
        {
            if (string.IsNullOrEmpty(runId) || !Regex.IsMatch(runId, @"\A[0-9]{8}T[0-9]{9}-[0-9a-f]{8}\z"))
                throw new ArgumentException("无效的运行 ID。", nameof(runId));
            string path = Path.Combine(RunDirectory(runId), "report.json");
            if (!File.Exists(path)) throw new FileNotFoundException("找不到候选观测报告。", path);
            var archived = JsonUtility.FromJson<CandidateWaveReport>(File.ReadAllText(path));
            // 旧的逐波归档用同一个 status 表示运行和波次结果。
            if (string.IsNullOrEmpty(archived.runMode)) archived.runMode = CandidateWaveReport.WaveCheck;
            if (string.IsNullOrEmpty(archived.strategyId)) archived.strategyId = CandidateWaveReport.CenterHoldStrategy;
            if (string.IsNullOrEmpty(archived.waveStatus)) archived.waveStatus = archived.status;
            archived.match ??= new CandidateMatchObservation();
            // 编辑器异常退出后，磁盘上的 running 记录已没有能继续观测的会话。
            if (archived.status == "running" && ActiveId != runId)
            {
                archived.status = "incomplete";
                if (archived.waveStatus == "running") archived.waveStatus = "incomplete";
                archived.message = "原编辑器会话已中断，候选观测未完成。";
                SaveReport(archived);
            }
            return archived;
        }

        static LevelData ParseCandidate(string json)
        {
            int expectedLevelId = (int?)JObject.Parse(json)["levelId"] ?? 0;
            return LevelJson.Parse(json, expectedLevelId);
        }

        static string RunDirectory(string id) => Path.Combine(Directory.GetCurrentDirectory(), "Pcg", "PlayRuns", id);
        static string ActiveId => SessionState.GetString(ActiveKey, "");

        static bool EnsureLoaded()
        {
            string id = ActiveId;
            if (string.IsNullOrEmpty(id)) return false;
            if (report != null && report.runId == id) return true;
            report = Get(id);
            if (report.status != "running") return true;
            // 进入 Play 的域重载前尚无观测；运行中重载则拒绝继续拼接不完整证据。
            if (SessionState.GetBool(SimulationStartedKey, false) || report.waves.Exists(wave => wave.observed))
            {
                Finish("error", "观测期间发生域重载，实体记录不完整。", true);
                return false;
            }
            verifier = new CandidateWaveVerifier(ParseCandidate(File.ReadAllText(Path.Combine(RunDirectory(id), "candidate.json"))), report);
            seen.Clear();
            return true;
        }

        static bool OverrideInput(ArenaBootstrap bootstrap)
        {
            if (string.IsNullOrEmpty(ActiveId) || !CandidatePlaySession.IsOwnedBy(ActiveId)
                || bootstrap.gameObject.scene.path != ArenaSceneSetup.ScenePath) return false;
            if (!bootstrap.Ready || stopping || !EnsureLoaded()) return true;

            if (!SessionState.GetBool(SimulationStartedKey, false))
            {
                SessionState.SetBool(SimulationStartedKey, true);
                try
                {
                    // CLI 运行时 Game 视图常在后台，允许玩家循环继续推进。
                    if (!Application.runInBackground)
                    {
                        SessionState.SetBool(BackgroundOverrideKey, true);
                        Application.runInBackground = true;
                    }
                    SaveRunEnvironment(bootstrap);
                }
                catch (Exception e)
                {
                    Finish("error", "无法记录对局环境：" + e.Message, true);
                    return true;
                }
            }

            var circle = bootstrap.Circle;
            circle.Center = float2.zero;
            circle.Active = bootstrap.State.Phase == MatchPhase.Playing;
            bootstrap.Manager.SetComponentData(bootstrap.Match, circle);
            return true;
        }

        static void SaveRunEnvironment(ArenaBootstrap bootstrap)
        {
            string directory = RunDirectory(ActiveId);
            File.WriteAllText(Path.Combine(directory, "scene-config.json"), JsonUtility.ToJson(bootstrap.config, true));

            var catalog = Resources.Load<TextAsset>("ArenaTables/tbmonster");
            if (catalog == null) throw new InvalidOperationException("缺少实测使用的怪物目录。");

            string path = Path.Combine(directory, "request.json");
            var request = JsonUtility.FromJson<RunRequest>(File.ReadAllText(path));
            request.runtimeModuleVersionId = typeof(GameState).Module.ModuleVersionId.ToString("D");
            request.monsterCatalogHash = PcgFingerprint.Hash(catalog.text);
            File.WriteAllText(path, JsonUtility.ToJson(request, true));
        }

        static void OnWaveSpawned(EntityManager manager, int waveIndex, double elapsed, float deltaTime)
        {
            try
            {
                if (stopping || !CandidatePlaySession.IsOwnedBy(ActiveId) || !EnsureLoaded()) return;
                var bootstrap = FindReadyBootstrap();
                if (bootstrap == null || !bootstrap.Manager.Equals(manager)) return;
                if (bootstrap.State.Seed != report.seed)
                {
                    Finish("mismatch", "实际对局种子与请求不符。", true);
                    return;
                }
                using var query = manager.CreateEntityQuery(new EntityQueryDesc
                {
                    All = new[] { ComponentType.ReadOnly<Enemy>(), ComponentType.ReadOnly<EnemyType>() },
                    None = new[] { ComponentType.ReadOnly<Summoned>() }
                });
                using var entities = query.ToEntityArray(Allocator.Temp);
                var types = new List<int>();
                foreach (var entity in entities)
                    if (seen.Add(entity)) types.Add(manager.GetComponentData<EnemyType>(entity).Id);
                verifier.Observe(waveIndex, elapsed, deltaTime, types);
                Save();
            }
            catch (Exception e)
            {
                Finish("error", "读取实际波次失败：" + e.Message, true);
            }
        }

        static void Update()
        {
            try
            {
                if (!EnsureLoaded() || stopping) return;
                if (report.status != "running")
                {
                    Finish(report.status, report.message, true);
                    return;
                }
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    Finish("canceled", "进入运行模式已取消或观测被手动结束。", false);
                    return;
                }
                if (DateTime.TryParse(SessionState.GetString(StartedKey, ""), null, System.Globalization.DateTimeStyles.RoundtripKind, out var started)
                    && (DateTime.UtcNow - started.ToUniversalTime()).TotalSeconds > TimeoutSeconds)
                {
                    Finish("timeout", "超过五分钟观测上限，候选观测未完成。", true);
                    return;
                }
                if (!EditorApplication.isPlaying) return;
                if (!CandidatePlaySession.IsOwnedBy(ActiveId))
                {
                    Finish("error", "候选运行所有权丢失。", false);
                    return;
                }
                var bootstrap = FindReadyBootstrap();
                if (bootstrap == null) return;
                var state = bootstrap.State;
                if (state.Seed != report.seed)
                {
                    Finish("mismatch", "实际对局种子与请求不符。", true);
                    return;
                }
                int observed = report.waves.FindIndex(wave => !wave.observed);
                if (observed < 0) observed = report.waves.Count;
                if (state.NextWave != observed)
                {
                    Finish("mismatch", "实际波次推进与观测记录不符，存在遗漏事件。", true);
                    return;
                }

                if (state.Phase != MatchPhase.Playing)
                {
                    if (report.runMode == CandidateWaveReport.MatchObservation) CompleteMatch(bootstrap, state);
                    else Finish("incomplete", "对局在全部波次生成前结束，无法验证剩余波次。", true);
                }
                else if (observed < report.waves.Count && state.Elapsed > report.waves[observed].plannedTime + 0.00001)
                    Finish("mismatch", $"已过第 {observed + 1} 波计划时间，尚未观测到出生。", true);
            }
            catch (Exception e)
            {
                Finish("error", "候选观测异常：" + e.Message, true);
            }
        }

        static ArenaBootstrap FindReadyBootstrap()
        {
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<ArenaBootstrap>();
            return bootstrap != null && bootstrap.Ready && bootstrap.gameObject.scene.path == ArenaSceneSetup.ScenePath
                ? bootstrap : null;
        }

        static void CompleteMatch(ArenaBootstrap bootstrap, GameState state)
        {
            if (state.Phase != MatchPhase.Won && state.Phase != MatchPhase.Lost)
                throw new InvalidOperationException("对局状态无法识别：" + state.Phase);
            if (state.Phase == MatchPhase.Won && report.waveStatus != "passed")
            {
                Finish("mismatch", "对局已胜利，但尚有波次未核对。", true);
                return;
            }

            // 终局后对局状态和实体数已稳定。剩余只统计场上存活实体。
            var health = bootstrap.BaseHealth;
            report.match = new CandidateMatchObservation
            {
                observed = true,
                outcome = state.Phase == MatchPhase.Won ? "won" : "lost",
                baseHealth = health.Current,
                baseMaxHealth = health.Maximum,
                elapsedSeconds = state.Elapsed,
                spawned = state.Spawned,
                killed = state.Killed,
                remaining = bootstrap.EnemyCount
            };
            Finish("completed", report.waveStatus == "passed"
                ? "已记录真实对局结果。"
                : "对局已失败，剩余波次未生成。", true);
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode && state != PlayModeStateChange.EnteredEditMode) return;
            if (string.IsNullOrEmpty(ActiveId)) return;
            if (!stopping && EnsureLoaded() && report.status == "running")
                Finish("canceled", "运行模式已退出，观测未完成。", false);
            if (state == PlayModeStateChange.EnteredEditMode) ClearOwnership();
        }

        static void OnLog(string message, string stackTrace, LogType type)
        {
            if (string.IsNullOrEmpty(ActiveId) || stopping || !CandidatePlaySession.IsOwnedBy(ActiveId)) return;
            if (type == LogType.Exception || type == LogType.Error)
                Finish("error", "运行期间发生错误：" + message, true);
        }

        static void OnQuitting()
        {
            if (!string.IsNullOrEmpty(ActiveId)) Finish("canceled", "编辑器关闭，观测中断。", false);
        }

        static void Save() => SaveReport(report);

        static void SaveReport(CandidateWaveReport value)
        {
            // 外部工具可以同时读报告，先写完临时文件再替换。
            string path = Path.Combine(RunDirectory(value.runId), "report.json");
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(value, true));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        static void Finish(string status, string message, bool stopPlay)
        {
            if (stopping) return;
            stopping = true;
            if (report == null && !string.IsNullOrEmpty(ActiveId)) report = Get(ActiveId);
            if (report != null)
            {
                report.status = status;
                if (status == "mismatch" || status == "invalid") report.waveStatus = status;
                else if (report.waveStatus == "running") report.waveStatus = "incomplete";
                report.message = message;
                Save();
            }
            string ownedId = ActiveId;
            if (stopPlay && CandidatePlaySession.IsOwnedBy(ownedId))
            {
                // 不在 ECS 回调内退出，也不能停止后来启动的手动运行。
                EditorApplication.delayCall += () =>
                {
                    if (ActiveId == ownedId && CandidatePlaySession.IsOwnedBy(ownedId) && EditorApplication.isPlayingOrWillChangePlaymode)
                        EditorApplication.isPlaying = false;
                    else if (!EditorApplication.isPlayingOrWillChangePlaymode) ClearOwnership();
                };
            }
            else ClearOwnership();
        }

        static void ClearOwnership()
        {
            if (SessionState.GetBool(BackgroundOverrideKey, false))
            {
                Application.runInBackground = false;
                SessionState.EraseBool(BackgroundOverrideKey);
            }
            SessionState.EraseString(ActiveKey);
            SessionState.EraseString(StartedKey);
            SessionState.EraseBool(SimulationStartedKey);
            report = null;
            verifier = null;
            seen.Clear();
            stopping = false;
        }
    }
}
