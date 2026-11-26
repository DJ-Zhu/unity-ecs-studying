using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    public sealed class CandidateWaveWindow : EditorWindow
    {
        enum RunMode { 验证候选波次, 观察候选整局 }

        [SerializeField] RunMode mode;
        [SerializeField] string candidatePath = "";
        [SerializeField] string seedText = "1";
        [SerializeField] string runId = "";
        [SerializeField] string status = "";
        [SerializeField] string reportJson = "";
        [SerializeField] string feedback = "";
        [SerializeField] bool showCandidateJson;
        [SerializeField] string candidateJson = "";
        Vector2 reportScroll;
        Vector2 candidateScroll;

        [MenuItem("Arena Demo/PCG/验证候选波次")]
        public static void Open()
        {
            Open(RunMode.验证候选波次);
        }

        [MenuItem("Arena Demo/PCG/观察候选整局")]
        public static void OpenMatchObservation()
        {
            Open(RunMode.观察候选整局);
        }

        static void Open(RunMode selectedMode)
        {
            var window = GetWindow<CandidateWaveWindow>("候选运行观察");
            window.mode = selectedMode;
            window.minSize = new Vector2(520, 380);
            window.Show();
        }

        void OnGUI()
        {
            mode = (RunMode)EditorGUILayout.EnumPopup("运行模式", mode);
            EditorGUILayout.HelpBox(mode == RunMode.验证候选波次
                ? "验证逐波出生；观察到最后一波即结束。选择候选和种子后开始，手动刷新结果。"
                : "圆圈固定在地面中心，运行至胜负并记录基地血量等信息。选择候选和种子后开始，手动刷新结果。", MessageType.Info);
            EditorGUILayout.Space();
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
            seedText = EditorGUILayout.TextField("种子（1 至 4294967295）", seedText);
            showCandidateJson = EditorGUILayout.Foldout(showCandidateJson, "候选 JSON（启动时重新读取文件）", true);
            if (showCandidateJson)
            {
                if (GUILayout.Button("读取候选 JSON"))
                {
                    try { candidateJson = File.ReadAllText(candidatePath); }
                    catch (Exception e) { feedback = "读取失败：" + e.Message; }
                }
                candidateScroll = EditorGUILayout.BeginScrollView(candidateScroll, GUILayout.Height(120));
                EditorGUILayout.TextArea(candidateJson ?? "", GUILayout.ExpandHeight(true));
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.Space();
            if (GUILayout.Button(mode == RunMode.验证候选波次 ? "开始验证" : "开始整局观察")) StartRun();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("运行 ID", string.IsNullOrEmpty(runId) ? "无" : runId);
            EditorGUILayout.LabelField("状态", string.IsNullOrEmpty(status) ? "无" : status);
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(runId)))
                if (GUILayout.Button("刷新结果")) RefreshRun();
            if (!string.IsNullOrEmpty(feedback)) EditorGUILayout.HelpBox(feedback, MessageType.Info);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("报告 JSON（可选择复制）", EditorStyles.boldLabel);
            reportScroll = EditorGUILayout.BeginScrollView(reportScroll);
            EditorGUILayout.TextArea(reportJson ?? "", GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        void StartRun()
        {
            try
            {
                if (!uint.TryParse(seedText, NumberStyles.None, CultureInfo.InvariantCulture, out uint seed) || seed == 0)
                    throw new ArgumentException("种子必须是 1 至 4294967295 的整数。");
                if (string.IsNullOrWhiteSpace(candidatePath)) throw new ArgumentException("请先选择候选 JSON 文件。");
                candidateJson = File.ReadAllText(candidatePath);
                var result = mode == RunMode.验证候选波次
                    ? CandidateWaveRun.Start(candidateJson, seed)
                    : CandidateWaveRun.StartMatchObservation(candidateJson, seed);
                ApplyReport(result);
                feedback = "已读取启动结果，可手动刷新。";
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
