using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    public sealed class CandidateWaveWindow : EditorWindow
    {
        enum RunMode { WaveCheck, MatchObservation }

        [SerializeField] RunMode mode;
        [SerializeField] string candidatePath = "";
        [SerializeField] string seedText = "1";
        [SerializeField] string runId = "";
        [SerializeField] string status = "";
        [SerializeField] string reportJson = "";
        [SerializeField] string feedback = "";
        [SerializeField] bool showCandidateJson;
        [SerializeField] string candidateJson = "";
        [SerializeField] bool useSnapshot;
        [SerializeField] bool showReport;
        [SerializeField] string runSource = "";
        [SerializeField] Vector2 scroll = Vector2.zero;
        [SerializeField] double nextRefresh;
        [SerializeField] bool refreshAfterModeChange;
        Vector2 reportScroll;
        Vector2 candidateScroll;

        [MenuItem("Arena Demo/PCG/候选自动运行观察", false, 101)]
        public static void Open() => ShowWindow();

        static CandidateWaveWindow ShowWindow()
        {
            var window = GetWindow<CandidateWaveWindow>("候选自动运行观察");
            window.minSize = new Vector2(520, 420);
            window.Show();
            return window;
        }

        public static void OpenSnapshot(string candidateJson, uint seed)
        {
            var window = ShowWindow();
            window.useSnapshot = true;
            window.candidatePath = "";
            window.candidateJson = candidateJson;
            window.seedText = seed.ToString(CultureInfo.InvariantCulture);
            window.mode = RunMode.MatchObservation;
            window.feedback = "已载入工作台快照，请确认种子后手动开始。";
            window.Repaint();
        }

        void OnEnable()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += PollRun;
            nextRefresh = 0;
            refreshAfterModeChange = false;
            if (!string.IsNullOrEmpty(runId)) RefreshRun();
        }

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.update -= PollRun;
        }

        void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode || state == PlayModeStateChange.EnteredPlayMode)
            {
                nextRefresh = 0;
                refreshAfterModeChange = true;
                Repaint();
            }
        }

        void PollRun()
        {
            if ((!refreshAfterModeChange && status != "running") || string.IsNullOrEmpty(runId) ||
                EditorApplication.timeSinceStartup < nextRefresh) return;
            refreshAfterModeChange = false;
            nextRefresh = EditorApplication.timeSinceStartup + 1;
            RefreshRun();
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            bool busy = EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || status == "running";
            using (new EditorGUI.DisabledScope(busy))
            {
                mode = (RunMode)GUILayout.Toolbar((int)mode, new[] { "仅核对刷怪波次", "跑完整局观察胜负" });
                EditorGUILayout.HelpBox(mode == RunMode.WaveCheck
                    ? "逐波核对出生，观察到最后一波即结束。"
                    : "圆圈固定在地面中心，运行至胜负并记录基地血量等信息。", MessageType.Info);
                DrawSource();
                seedText = EditorGUILayout.TextField("种子（1 至 4294967295）", seedText);
                bool validSeed = uint.TryParse(seedText, NumberStyles.None, CultureInfo.InvariantCulture, out uint seed) && seed > 0;
                if (!validSeed)
                    EditorGUILayout.HelpBox("请填写正整数种子（1 至 4294967295）。", MessageType.Warning);
                EditorGUILayout.HelpBox("实机运行使用 ArenaDemo 场景绑定配置。", MessageType.Info);
                using (new EditorGUI.DisabledScope(!validSeed || (useSnapshot
                    ? string.IsNullOrWhiteSpace(candidateJson) : string.IsNullOrWhiteSpace(candidatePath))))
                    if (GUILayout.Button(mode == RunMode.WaveCheck ? "开始验证" : "开始整局观察"))
                        StartRun(seed);
            }
            if (busy) EditorGUILayout.HelpBox("等待当前运行或编辑器状态切换结束。", MessageType.Info);
            EditorGUILayout.Space();
            DrawResult();
            EditorGUILayout.EndScrollView();
        }

        void DrawSource()
        {
            EditorGUILayout.LabelField("候选来源", EditorStyles.boldLabel);
            if (useSnapshot)
            {
                EditorGUILayout.LabelField("工作台快照（启动使用已载入的原始文本）", EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("改用本地 JSON 文件"))
                {
                    useSnapshot = false;
                    candidatePath = "";
                    candidateJson = "";
                }
            }
            else
            {
                EditorGUILayout.LabelField("本地 JSON 文件（启动时重新读取）");
                EditorGUILayout.BeginHorizontal();
                string previousPath = candidatePath;
                candidatePath = EditorGUILayout.TextField("候选文件", candidatePath);
                if (GUILayout.Button("选择文件", GUILayout.Width(80)))
                {
                    string folder = File.Exists(candidatePath) ? Path.GetDirectoryName(Path.GetFullPath(candidatePath))
                        : Path.Combine(Directory.GetCurrentDirectory(), "Pcg");
                    string path = EditorUtility.OpenFilePanel("选择候选 JSON", folder, "json");
                    if (!string.IsNullOrEmpty(path)) candidatePath = path;
                }
                EditorGUILayout.EndHorizontal();
                if (candidatePath != previousPath) candidateJson = "";
            }

            showCandidateJson = EditorGUILayout.Foldout(showCandidateJson, "候选 JSON", true);
            if (!showCandidateJson) return;
            if (!useSnapshot && GUILayout.Button("读取候选 JSON"))
            {
                try { candidateJson = File.ReadAllText(candidatePath); }
                catch (Exception e) { feedback = "读取失败：" + e.Message; }
            }
            candidateScroll = EditorGUILayout.BeginScrollView(candidateScroll, GUILayout.Height(120));
            EditorGUILayout.TextArea(candidateJson ?? "", GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        void DrawResult()
        {
            EditorGUILayout.LabelField("本次运行战报", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("运行 ID", string.IsNullOrEmpty(runId) ? "无" : runId);
            EditorGUILayout.LabelField("运行状态", string.IsNullOrEmpty(status) ? "无" : status);
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(runId)))
                if (GUILayout.Button("刷新结果")) RefreshRun();
            if (!string.IsNullOrEmpty(feedback)) EditorGUILayout.HelpBox(feedback, MessageType.Info);
            if (string.IsNullOrEmpty(reportJson)) return;

            try
            {
                var report = JsonConvert.DeserializeObject<CandidateWaveReport>(reportJson);
                if (report == null) throw new JsonException("报告为空。");
                EditorGUILayout.LabelField("本次来源：" + (string.IsNullOrEmpty(runSource) ? "已归档候选" : runSource), EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField($"模式：{(report.runMode == CandidateWaveReport.MatchObservation ? "整局观察" : "波次核对")} | 种子：{report.seed}");
                int observed = report.waves?.Count(wave => wave != null && wave.observed) ?? 0;
                EditorGUILayout.LabelField($"波次核对：{report.waveStatus}（已观察 {observed}/{report.waves?.Count ?? 0} 波）");
                if (report.match?.observed == true)
                {
                    var match = report.match;
                    string outcome = match.outcome == "won" ? "胜利" : match.outcome == "lost" ? "失败" : match.outcome;
                    EditorGUILayout.HelpBox($"本局{outcome} · 耗时 {match.elapsedSeconds:F2} 秒", MessageType.Info);
                    EditorGUILayout.LabelField($"基地血量：{match.baseHealth:F2} / {match.baseMaxHealth:F2}");
                    EditorGUILayout.LabelField($"出生：{match.spawned}  击杀：{match.killed}  剩余：{match.remaining}");
                }
                else
                    EditorGUILayout.LabelField("尚无实测终局胜负");
                EditorGUILayout.LabelField(report.message ?? "", EditorStyles.wordWrappedLabel);
            }
            catch (JsonException e) { EditorGUILayout.HelpBox("报告解析失败：" + e.Message, MessageType.Error); }

            showReport = EditorGUILayout.Foldout(showReport, "原始报告 JSON", true);
            if (showReport)
            {
                reportScroll = EditorGUILayout.BeginScrollView(reportScroll, GUILayout.Height(180));
                EditorGUILayout.TextArea(reportJson, GUILayout.ExpandHeight(true));
                EditorGUILayout.EndScrollView();
            }
            if (GUILayout.Button("复制报告 JSON")) EditorGUIUtility.systemCopyBuffer = reportJson;
        }

        void StartRun(uint seed)
        {
            try
            {
                if (!useSnapshot)
                {
                    if (!string.Equals(Path.GetExtension(candidatePath), ".json", StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("请选择 .json 候选文件。");
                    candidateJson = File.ReadAllText(candidatePath);
                }
                var result = mode == RunMode.WaveCheck
                    ? CandidateWaveRun.Start(candidateJson, seed)
                    : CandidateWaveRun.StartMatchObservation(candidateJson, seed);
                ApplyReport(result);
                runSource = useSnapshot ? "工作台快照" : Path.GetFullPath(candidatePath);
                feedback = "已读取启动结果，运行中自动刷新。";
            }
            catch (Exception e) { feedback = "开始失败：" + e.Message; }
        }

        void RefreshRun()
        {
            try
            {
                ApplyReport(CandidateWaveRun.Get(runId));
                feedback = "已刷新结果。";
            }
            catch (Exception e) { feedback = "刷新失败：" + e.Message; }
            Repaint();
        }

        void ApplyReport(CandidateWaveReport report)
        {
            if (report == null || string.IsNullOrEmpty(report.runId))
                throw new InvalidOperationException("未返回有效的运行记录。");
            string json = JsonConvert.SerializeObject(report, Formatting.Indented);
            runId = report.runId;
            status = report.status;
            reportJson = json;
        }
    }
}
