using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ArenaDemo.Tests
{
    // 真实场景、真实 PlayerLoop 与 Input System。只输入鼠标/按键，不修改玩法实体。
    public sealed class ArenaPlayTests
    {
        Mouse mouse;
        Keyboard keyboard;
        float oldScale;
        bool oldBackground;
        InputSettings.BackgroundBehavior oldInputBackground;
#if UNITY_EDITOR
        InputSettings.EditorInputBehaviorInPlayMode oldEditorInput;
#endif
        readonly List<string> evidence = new();
        string folder, evidenceFile;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            evidence.Clear();
            evidenceFile = "play-evidence.txt";
            oldScale = Time.timeScale;
            oldBackground = Application.runInBackground;
            oldInputBackground = InputSystem.settings.backgroundBehavior;
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            oldEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            // CLI 运行时 Game View 可能不持有焦点；测试设备仍须送进玩家循环。
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            Time.timeScale = 3;
            mouse = InputSystem.AddDevice<Mouse>("ArenaTestMouse");
            keyboard = InputSystem.AddDevice<Keyboard>("ArenaTestKeyboard");
            folder = Path.Combine(Application.dataPath, "../Logs/ArenaValidation");
            Directory.CreateDirectory(folder);
            yield return SceneManager.LoadSceneAsync("ArenaDemo");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = oldScale;
            Application.runInBackground = oldBackground;
            InputSystem.settings.backgroundBehavior = oldInputBackground;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
#endif
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (folder != null) File.WriteAllLines(Path.Combine(folder, evidenceFile), evidence);
            yield return null;
        }

        void Move(Vector2 point) => InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
        void Record(ArenaBootstrap arena, string label)
        {
            evidence.Add($"{label}: t={arena.State.Elapsed:F4}, waves={arena.State.NextWave}, spawned={arena.State.Spawned}, alive={arena.EnemyCount}, killed={arena.State.Killed}, base={arena.BaseHealth.Current:F2}, phase={arena.State.Phase}, screen={Screen.width}x{Screen.height}");
        }
        void Capture(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator SummonerFinishesFirstCastAndMouseInterruptsSecond()
        {
            var arena = Object.FindAnyObjectByType<ArenaBootstrap>();
            evidenceFile = "summoner-play-evidence.txt";
            var config = arena.config;
            var path = Path.Combine(Application.dataPath, "../Pcg/Examples/summon-interrupt-playtest.json");
            var level = LevelJson.Parse(File.ReadAllText(path), config.levelId);
            var content = ArenaContent.FromLevel(ArenaContent.LoadTables(), level, config.levelId, config.arenaSize * 0.5f);
            Move(new Vector2(-20, -20));
            arena.StartPreparedMatch(config, config.seed, content);

            float deadline = Time.realtimeSinceStartup + 30;
            while (arena.EnemyCount < 3 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(arena.EnemyCount, Is.EqualTo(3));
            Assert.That(arena.State.Spawned, Is.EqualTo(1));
            Record(arena, "first cast summoned two");

            using var query = arena.Manager.CreateEntityQuery(typeof(SummonState));
            var caster = query.GetSingletonEntity();
            while (arena.Manager.GetComponentData<SummonState>(caster).Phase != SummonPhase.Casting &&
                   Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(arena.Manager.GetComponentData<SummonState>(caster).Phase, Is.EqualTo(SummonPhase.Casting));
            // 等橙条填到可见长度，仍留足 0.3 秒给真实鼠标输入打断。
            while (arena.Manager.GetComponentData<SummonState>(caster).CastElapsed < 0.45f &&
                   arena.Manager.GetComponentData<SummonState>(caster).Phase == SummonPhase.Casting &&
                   Time.realtimeSinceStartup < deadline)
                yield return null;
            Capture("summoner-casting");

            var pos = arena.Manager.GetComponentData<Unity.Transforms.LocalTransform>(caster).Position;
            Move(arena.arenaCamera.WorldToScreenPoint(new Vector3(pos.x, 0, pos.z)));
            while (arena.Manager.Exists(caster) && arena.Manager.GetComponentData<SummonState>(caster).Phase == SummonPhase.Casting &&
                   Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(arena.Manager.Exists(caster), Is.True);
            Assert.That(arena.Manager.GetComponentData<SummonState>(caster).Phase, Is.EqualTo(SummonPhase.Stunned));
            Assert.That(arena.EnemyCount, Is.EqualTo(3));
            Move(new Vector2(-20, -20));
            Record(arena, "mouse interrupted second cast");
            yield return null;
            Capture("summoner-stunned");
            yield return null;
        }

        // 前两个出生点在相对的场地边缘，给同帧开始读条的两只召唤师留出独立的覆盖空间。
        const uint SummonTestSeed = 20260918;
        static readonly Vector2 OffArena = new Vector2(-20, -20);

        [UnityTest]
        public IEnumerator TwoSummonersCastingTogetherOnlyCoveredOneIsInterrupted()
        {
            evidenceFile = "summoner-dual-play-evidence.txt";
            var arena = Object.FindAnyObjectByType<ArenaBootstrap>();
            StartSummonMatch(arena, @"{
                ""schemaVersion"": 1, ""levelId"": 1,
                ""waves"": [{ ""delaySeconds"": 2, ""groups"": [{ ""monsterId"": 1003, ""count"": 2 }] }]
            }");
            using var casters = arena.Manager.CreateEntityQuery(typeof(SummonState));
            using var summons = arena.Manager.CreateEntityQuery(typeof(Summoned));
            yield return WaitFor(() => casters.CalculateEntityCount() == 2, "both summoners to spawn");
            Entity covered, free;
            using (var entities = casters.ToEntityArray(Allocator.Temp))
            {
                covered = entities[0];
                free = entities[1];
            }

            var manager = arena.Manager;
            SummonState StateOf(Entity entity) => manager.GetComponentData<SummonState>(entity);
            var skill = manager.GetComponentData<SummonSkillConfig>(free);
            yield return WaitFor(() => StateOf(covered).Phase == SummonPhase.Casting &&
                                       StateOf(free).Phase == SummonPhase.Casting, "both summoners to cast");
            Assert.That(summons.CalculateEntityCount(), Is.Zero);
            var coveredAt = EnemyPosition(arena, covered);
            var freeAt = EnemyPosition(arena, free);
            float separation = math.distance(coveredAt, freeAt);
            Assert.That(separation, Is.GreaterThan(2 * arena.Circle.Radius));
            Record(arena, $"both casting, separation={separation:F2}");

            AimAt(arena, covered);
            yield return WaitFor(() =>
            {
                Assert.That(StateOf(free).Phase, Is.EqualTo(SummonPhase.Casting));
                Assert.That(StateOf(free).CoveredElapsed, Is.Zero);
                Assert.That(summons.CalculateEntityCount(), Is.Zero, "No batch before the covered cast is interrupted.");
                return StateOf(covered).Phase == SummonPhase.Stunned;
            }, "the covered summoner to be stunned");
            Assert.That(arena.Circle.Contains(coveredAt), Is.True);
            Assert.That(arena.Circle.Contains(freeAt), Is.False);
            Assert.That(StateOf(covered).StunRemaining, Is.GreaterThan(0));
            Assert.That(StateOf(covered).SpawnPending, Is.False);
            Record(arena, "only covered summoner stunned, zero summons");
            Move(OffArena);

            yield return WaitFor(() => StateOf(free).Phase != SummonPhase.Casting, "the uncovered cast to finish");
            Assert.That(StateOf(covered).Phase, Is.EqualTo(SummonPhase.Stunned));
            Assert.That(StateOf(free).CooldownRemaining, Is.EqualTo(skill.Cooldown).Within(0.001f));
            Assert.That(summons.CalculateEntityCount(), Is.EqualTo(skill.SummonCount));
            double observeThrough = arena.State.Elapsed + 0.5;
            yield return WaitFor(() =>
            {
                Assert.That(summons.CalculateEntityCount(), Is.EqualTo(skill.SummonCount));
                Assert.That(arena.State.Spawned, Is.EqualTo(2));
                Assert.That(arena.EnemyCount, Is.EqualTo(2 + skill.SummonCount));
                using var entities = summons.ToEntityArray(Allocator.Temp);
                foreach (var entity in entities)
                {
                    Assert.That(manager.GetComponentData<EnemyType>(entity).Id, Is.EqualTo(skill.SummonedMonsterId));
                    Assert.That(math.distance(EnemyPosition(arena, entity), freeAt), Is.LessThan(arena.Circle.Radius));
                }
                return arena.State.Elapsed >= observeThrough;
            }, "the completed cast to emit exactly one batch");
            Record(arena, $"uncovered summoner completed one batch of {skill.SummonCount}");
        }

        [UnityTest]
        public IEnumerator MixedWavesCountOnlyPlannedSpawnsAndSummonsDelayVictory()
        {
            evidenceFile = "summoner-mixed-play-evidence.txt";
            var arena = Object.FindAnyObjectByType<ArenaBootstrap>();
            var path = Path.Combine(Application.dataPath, "../Pcg/Examples/summon-mixed-wave-playtest.json");
            StartSummonMatch(arena, File.ReadAllText(path));
            using var casters = arena.Manager.CreateEntityQuery(typeof(SummonState));
            using var summons = arena.Manager.CreateEntityQuery(typeof(Summoned));

            yield return WaitFor(() => arena.State.NextWave == 1, "the mixed wave to spawn");
            Assert.That(arena.State.Spawned, Is.EqualTo(2));
            Assert.That(arena.EnemyCount, Is.EqualTo(2));
            Assert.That(summons.CalculateEntityCount(), Is.Zero);
            var caster = casters.GetSingletonEntity();
            var skill = arena.Manager.GetComponentData<SummonSkillConfig>(caster);
            Record(arena, "mixed wave spawned before the first cast");
            yield return WaitFor(() => summons.CalculateEntityCount() == skill.SummonCount, "the first batch to spawn");
            Assert.That(arena.State.NextWave, Is.EqualTo(1));
            Assert.That(arena.State.Spawned, Is.EqualTo(2));
            Assert.That(arena.EnemyCount, Is.EqualTo(2 + skill.SummonCount));
            Record(arena, "summons increased live count only");

            yield return WaitFor(() => arena.State.NextWave == 2, "the second planned wave to spawn");
            Assert.That(arena.State.Spawned, Is.EqualTo(3));
            Assert.That(arena.EnemyCount, Is.EqualTo(3 + skill.SummonCount));
            var planned = new List<Entity> { caster };
            using (var entities = arena.Enemies.ToEntityArray(Allocator.Temp))
            {
                foreach (var entity in entities)
                {
                    if (entity == caster || arena.Manager.HasComponent<Summoned>(entity)) continue;
                    Assert.That(arena.Manager.GetComponentData<EnemyType>(entity).Id, Is.EqualTo(1001));
                    planned.Add(entity);
                }
            }
            Assert.That(planned.Count, Is.EqualTo(3));
            Record(arena, "second planned wave with summons still alive");

            // 优先杀召唤师，赶在它的第二次读条前结束；随后逐只清掉计划刷出的普通怪。
            foreach (var entity in planned)
                yield return KillWithMouse(arena, entity);
            Move(OffArena);
            Assert.That(arena.State.Killed, Is.EqualTo(3));
            Assert.That(arena.EnemyCount, Is.EqualTo(skill.SummonCount));
            Assert.That(summons.CalculateEntityCount(), Is.EqualTo(skill.SummonCount));
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Playing));
            Record(arena, "all planned enemies dead, summons keep match playing");

            float baseBefore = arena.BaseHealth.Current;
            yield return WaitFor(() => arena.BaseHealth.Current < baseBefore, "a surviving summon to damage the base");
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Playing));
            Record(arena, "summons damaged base after all planned enemies died");

            Entity[] remaining;
            using (var entities = summons.ToEntityArray(Allocator.Temp))
                remaining = entities.ToArray();
            foreach (var entity in remaining)
                yield return KillWithMouse(arena, entity);
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Won));
            Assert.That(arena.State.Spawned, Is.EqualTo(3));
            Assert.That(arena.State.Killed, Is.EqualTo(3 + skill.SummonCount));
            Assert.That(arena.EnemyCount, Is.Zero);
            Record(arena, "victory after the last summon died");

            var oldMatch = arena.Match;
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
            Move(OffArena);
            yield return WaitFor(() => arena.Match != oldMatch, "R to restart the prepared match");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(arena.Manager.Exists(oldMatch), Is.False);
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Playing));
            Assert.That(arena.State.Seed, Is.EqualTo(SummonTestSeed));
            Assert.That(arena.State.TotalEnemies, Is.EqualTo(3));
            Assert.That(arena.State.TotalWaves, Is.EqualTo(2));
            Assert.That(arena.State.NextWave, Is.Zero);
            Assert.That(arena.State.Spawned, Is.Zero);
            Assert.That(arena.State.Killed, Is.Zero);
            Assert.That(arena.EnemyCount, Is.Zero);
            Assert.That(casters.CalculateEntityCount(), Is.Zero);
            Assert.That(summons.CalculateEntityCount(), Is.Zero);
            Assert.That(arena.BaseHealth.Current, Is.EqualTo(arena.config.baseHealth));
            Assert.That(arena.GetComponent<ArenaView>().VisibleEnemies, Is.Zero);
            Record(arena, "R restarted with clean counts, health and view");
            yield return WaitFor(() => arena.State.NextWave == 1, "the mixed wave to spawn again after restart");
            Assert.That(arena.State.Spawned, Is.EqualTo(2));
            Assert.That(arena.EnemyCount, Is.EqualTo(2));
            Assert.That(casters.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(summons.CalculateEntityCount(), Is.Zero);
        }

        void StartSummonMatch(ArenaBootstrap arena, string json)
        {
            var config = arena.config;
            var level = LevelJson.Parse(json, config.levelId);
            var content = ArenaContent.FromLevel(ArenaContent.LoadTables(), level, config.levelId, config.arenaSize * 0.5f);
            Move(OffArena);
            arena.StartPreparedMatch(config, SummonTestSeed, content);
        }

        static float2 EnemyPosition(ArenaBootstrap arena, Entity enemy) =>
            arena.Manager.GetComponentData<LocalTransform>(enemy).Position.xz;

        void AimAt(ArenaBootstrap arena, Entity enemy)
        {
            var position = EnemyPosition(arena, enemy);
            Move(arena.arenaCamera.WorldToScreenPoint(new Vector3(position.x, 0, position.y)));
        }

        IEnumerator KillWithMouse(ArenaBootstrap arena, Entity enemy) =>
            WaitFor(() =>
            {
                if (!arena.Manager.Exists(enemy)) return true;
                AimAt(arena, enemy);
                return false;
            }, $"player circle to kill {enemy}");

        static IEnumerator WaitFor(System.Func<bool> ready, string description)
        {
            float deadline = Time.realtimeSinceStartup + 20;
            while (!ready())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), description);
                yield return null;
            }
        }

        // 固定样本回归，覆盖三波归档与重开。要换候选和种子，请打开 Arena Demo > PCG > 候选自动运行观察。
        // 在 CandidateWaveWindow 中选择「仅核对刷怪波次」或「跑完整局观察胜负」。
        [UnityTest]
        public IEnumerator ArchivedCandidateSpawnsByTypeAndTimeAndSurvivesRestart()
        {
            var arena = Object.FindAnyObjectByType<ArenaBootstrap>();
            evidenceFile = "candidate-play-evidence.txt";
            var level = arena.config;
            uint seed = level.seed;
            Vector2 center = arena.arenaCamera.WorldToScreenPoint(Vector3.zero);

            // 读取归档的候选关卡，作为本次运行的测试输入。
            string path = Path.Combine(Application.dataPath,
                "../Pcg/RepairRuns/b415df1025db454dac838587982d6529/attempt-02/candidate.json");
            Assert.That(File.Exists(path), Is.True);
            var candidate = LevelJson.Parse(File.ReadAllText(path), level.levelId);
            var content = ArenaContent.FromLevel(ArenaContent.LoadTables(), candidate,
                level.levelId, level.arenaSize * 0.5f);

            // 模拟鼠标将圆圈放在基地中央，让对局推进到第三波。
            Move(center);
            arena.StartPreparedMatch(level, seed, content);

            // 按归档样本写出独立的预期值，用于核对实际运行结果。
            Assert.That(arena.State.TotalWaves, Is.EqualTo(3));
            Assert.That(arena.State.TotalEnemies, Is.EqualTo(84));

            var seen = new HashSet<Entity>();
            int[] commonCounts = { 10, 21, 30 }, fastCounts = { 0, 3, 20 };
            double[] times = { 5, 20, 35 };

            uint firstWaveRandom = 0;
            float deadline = Time.realtimeSinceStartup + 40;
            int observed = 0;

            while (observed < 3 && Time.realtimeSinceStartup < deadline)
            {
                Move(center);
                Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Playing));

                if (arena.State.NextWave > observed)
                {
                    Assert.That(arena.State.NextWave, Is.EqualTo(observed + 1));
                    Assert.That(arena.State.Elapsed, Is.InRange(times[observed] - 0.0001, times[observed] + 0.5));
                    int common = 0, fast = 0;

                    // 前几波的怪物可能已经被击杀。用 seen 只统计本波首次出现的实体。
                    using (var entities = arena.Enemies.ToEntityArray(Allocator.Temp))
                    {
                        foreach (var entity in entities)
                        {
                            if (!seen.Add(entity))
                                continue;

                            int type = arena.Manager.GetComponentData<EnemyType>(entity).Id;

                            if (type == 1001)
                                common++;
                            else if (type == 1002)
                                fast++;
                            else
                                Assert.Fail("Unexpected runtime enemy type " + type);
                        }
                    }

                    Assert.That(common, Is.EqualTo(commonCounts[observed]));
                    Assert.That(fast, Is.EqualTo(fastCounts[observed]));

                    Assert.That(arena.State.Spawned, Is.EqualTo(seen.Count));
                    if (observed == 0) firstWaveRandom = arena.State.RandomState;
                    Record(arena, $"candidate wave {observed + 1}, normal={common}, fast={fast}");
                    observed++;
                }

                yield return null;
            }

            Assert.That(observed, Is.EqualTo(3), "Candidate must stay active through 35 seconds.");

            // 模拟按 R 重开，检查候选内容和随机种子是否保留并从头运行。
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
            deadline = Time.realtimeSinceStartup + 2;
            while (arena.State.NextWave != 0 && Time.realtimeSinceStartup < deadline)
                yield return null;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());

            Assert.That(arena.config, Is.SameAs(level));
            Assert.That(arena.State.Seed, Is.EqualTo(seed));
            Assert.That(arena.State.Elapsed, Is.LessThan(1));
            Assert.That(arena.State.NextWave, Is.Zero);
            Assert.That(arena.State.Spawned, Is.Zero);
            Assert.That(arena.State.Killed, Is.Zero);
            Assert.That(arena.State.TotalWaves, Is.EqualTo(3));
            Assert.That(arena.State.TotalEnemies, Is.EqualTo(84));
            Assert.That(arena.EnemyCount, Is.Zero);
            Assert.That(arena.BaseHealth.Current, Is.EqualTo(level.baseHealth));

            // 等到第一波重新生成，核对相同种子下生成后的随机状态。
            deadline = Time.realtimeSinceStartup + 10;
            while (arena.State.NextWave == 0 && Time.realtimeSinceStartup < deadline)
            {
                Move(center);
                yield return null;
            }
            Assert.That(arena.State.NextWave, Is.EqualTo(1));
            Assert.That(arena.EnemyCount, Is.EqualTo(10));
            Assert.That(arena.State.RandomState, Is.EqualTo(firstWaveRandom));

            // 正常重新加载场景后，应恢复场景原本的正式关卡配置。
            yield return SceneManager.LoadSceneAsync("ArenaDemo");
            yield return null;
            arena = Object.FindAnyObjectByType<ArenaBootstrap>();
            Assert.That(arena.config, Is.SameAs(level));
            Assert.That(arena.State.TotalWaves, Is.EqualTo(2));
            Assert.That(arena.State.TotalEnemies, Is.EqualTo(50));
            var waves = arena.Manager.GetBuffer<Wave>(arena.Match);
            Assert.That(waves.Length, Is.EqualTo(2));
            Assert.That(waves[0].Count, Is.EqualTo(10));
            Assert.That(waves[0].Delay, Is.EqualTo(5));
            Assert.That(waves[1].Count, Is.EqualTo(40));
            Assert.That(waves[1].Delay, Is.EqualTo(15));
        }
#endif

        [UnityTest]
        public IEnumerator RealSceneInputWavesVictoryRestartAndDefeat()
        {
            var arena = Object.FindAnyObjectByType<ArenaBootstrap>();
            Assert.That(arena, Is.Not.Null); Assert.That(arena.Ready, Is.True);
            Assert.That(arena.config.arenaSize, Is.EqualTo(50));
            Assert.That(arena.config.circleRadius, Is.EqualTo(5));
            var content = ArenaContent.Load(arena.config);
            Assert.That(content.Waves[0].Count, Is.EqualTo(10));
            Assert.That(content.Waves[0].Delay, Is.EqualTo(5));
            Assert.That(content.Waves[1].Count, Is.EqualTo(40));
            Assert.That(content.Waves[1].Delay, Is.EqualTo(15));
            Vector2 offCenter = arena.arenaCamera.WorldToScreenPoint(new Vector3(12, 0, -8));
            for (int i = 0; i < 4; i++) { Move(offCenter); yield return null; }
            Assert.That(arena.Circle.Active, Is.True);
            Assert.That(arena.Circle.Center.x, Is.EqualTo(12).Within(0.01));
            Assert.That(arena.Circle.Center.y, Is.EqualTo(-8).Within(0.01));
            evidence.Add("Input System screen-to-ground round-trip (12,-8): PASS");
            Vector2 center = arena.arenaCamera.WorldToScreenPoint(Vector3.zero);
            int observedWaves = 0;
            bool sawGap = false, capturedSecond = false;
            float deadline = Time.realtimeSinceStartup + 50;
            while (arena.State.Phase == MatchPhase.Playing && Time.realtimeSinceStartup < deadline)
            {
                Move(center);
                var state = arena.State;
                if (state.NextWave > observedWaves)
                {
                    observedWaves = state.NextWave;
                    double expected = observedWaves == 1 ? 5 : 20;
                    Assert.That(state.Elapsed, Is.InRange(expected - 0.0001, expected + 0.4));
                    Assert.That(state.Spawned, Is.EqualTo(observedWaves == 1 ? 10 : 50));
                    Record(arena, "wave " + observedWaves);
                    if (observedWaves == 1) Capture("wave-1");
                }
                if (state.NextWave == 1 && state.Killed == 10)
                {
                    Assert.That(state.Phase, Is.EqualTo(MatchPhase.Playing));
                    sawGap = true;
                }
                if (!capturedSecond && state.Elapsed >= 22 && state.NextWave == 2)
                {
                    Capture("wave-2"); capturedSecond = true;
                }
                yield return null;
            }
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Won));
            Assert.That(arena.State.Killed, Is.EqualTo(50));
            Assert.That(arena.EnemyCount, Is.Zero);
            Assert.That(arena.BaseHealth.Current, Is.GreaterThan(0));
            yield return null;
            Assert.That(arena.GetComponent<ArenaView>().VisibleEnemies, Is.Zero);
            Record(arena, "victory");
            evidence.Add("Observed empty gap before second wave: " + sawGap + " (depends on travel distances)");
            Capture("victory");
            yield return null;

            // R 使用与玩家相同的输入路径，而非直接调用重置方法。
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
            Move(new Vector2(-20, -20));
            // 等待真实输入消费，避免假定测试协程与动态输入更新只隔一帧。
            deadline = Time.realtimeSinceStartup + 2;
            while (arena.State.Phase == MatchPhase.Won && Time.realtimeSinceStartup < deadline)
                yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Playing));
            Assert.That(arena.State.Elapsed, Is.LessThan(1));
            Assert.That(arena.State.Spawned, Is.Zero);
            Assert.That(arena.State.Killed, Is.Zero);
            Assert.That(arena.BaseHealth.Current, Is.EqualTo(arena.config.baseHealth));
            Assert.That(arena.Circle.Active, Is.False);
            Record(arena, "R restart after victory");
            Capture("restart");

            bool attacked = false;
            deadline = Time.realtimeSinceStartup + 50;
            while (arena.State.Phase == MatchPhase.Playing && Time.realtimeSinceStartup < deadline)
            {
                Move(new Vector2(-20, -20));
                if (arena.BaseHealth.Current < arena.config.baseHealth) attacked = true;
                yield return null;
            }
            Assert.That(attacked, Is.True);
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Lost));
            Assert.That(arena.BaseHealth.Current, Is.Zero);
            Assert.That(arena.State.Spawned, Is.EqualTo(50));
            Record(arena, "defeat without attacking"); Capture("defeat");
            double frozen = arena.State.Elapsed;
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(arena.State.Elapsed, Is.EqualTo(frozen));
            arena.RestartMatch(); // HUD 按钮调用的同一公开入口。
            Assert.That(arena.State.Elapsed, Is.Zero);
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Playing));
            Assert.That(arena.EnemyCount, Is.Zero);
            Assert.That(arena.GetComponent<ArenaView>().VisibleEnemies, Is.Zero);
            Record(arena, "HUD restart entry after defeat");
            evidence.Add("PASS: real-scene victory, defeat, R input, restart, display cleanup, terminal freeze");
        }
    }
}
