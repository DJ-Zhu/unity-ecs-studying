using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    public sealed class CandidateValidationWindow : EditorWindow
    {
        [SerializeField] CandidateValidationRequest request = new CandidateValidationRequest();
        [SerializeField] GenerationContextRequest contextRequest = new GenerationContextRequest();
        [SerializeField] string reportJson = "";
        [SerializeField] string error = "";
        [SerializeField] string contextFeedback = "";
        [SerializeField] string userRequest = "";
        [SerializeField] string generationFeedback = "";
        [SerializeField] bool showRepairRun;
        [SerializeField] string repairRunId = "";
        [SerializeField] string changeSummary = "";
        RepairRunSummary repairRun;
        string repairRunFeedback = "";
        Vector2 scroll;
        readonly Vector2[] inputScroll = new Vector2[3];
        Vector2 reportScroll;
        SerializedObject serialized;

        [MenuItem("Arena Demo/PCG/校验候选关卡")]
        public static void Open()
        {
            var window = GetWindow<CandidateValidationWindow>("校验候选关卡");
            window.minSize = new Vector2(620, 520);
            window.Show();
        }

        [MenuItem("Arena Demo/PCG/准备配置初稿")]
        public static void OpenGeneration() => Open();

        [MenuItem("Arena Demo/PCG/准备单次修复")]
        public static void OpenRepair() => Open();

        [MenuItem("Arena Demo/PCG/有限修复")]
        public static void OpenRepairRun()
        {
            Open();
            GetWindow<CandidateValidationWindow>().showRepairRun = true;
        }

        void OnEnable()
        {
            request ??= new CandidateValidationRequest();
            contextRequest ??= new GenerationContextRequest();
            serialized = new SerializedObject(this);
        }
        void OnDisable() { serialized?.Dispose(); serialized = null; }
        void ClearOutput() { reportJson = ""; error = ""; generationFeedback = ""; }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("仅作静态校验，不证明实际难度。校验快照保存到 Pcg/ValidationRuns；有限修复开始和提交保存到 Pcg/RepairRuns。输入变化会清除旧校验报告。", MessageType.Info);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            serialized.Update();
            EditorGUI.BeginChangeCheck();
            GenerationContextWindow.DrawRequestFields(serialized.FindProperty(nameof(contextRequest)));
            bool contextChanged = EditorGUI.EndChangeCheck();
            serialized.ApplyModifiedProperties();
            if (contextChanged) { ClearOutput(); contextFeedback = ""; }
            if (GUILayout.Button("获取当前上下文（保留已有 Intent）"))
                GenerateContextAndIntent();
            EditorGUILayout.HelpBox("获取最新 Context；只有 Intent 输入为空时才填入模板。清空 Intent 后再次获取可重建模板。", MessageType.None);
            if (!string.IsNullOrEmpty(contextFeedback)) EditorGUILayout.HelpBox(contextFeedback, MessageType.Info);
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            EditorGUILayout.HelpBox("Intent v2：preferences 仅指导 AI；数量/占比/跨波次增量由程序检查。waveCount=0 允许自由选择波数，但填写按波约束时需要固定波数。", MessageType.None);
            EditorGUILayout.LabelField("用户原始需求（可选）", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            userRequest = EditorGUILayout.TextArea(userRequest, GUILayout.MinHeight(40));
            if (EditorGUI.EndChangeCheck()) ClearOutput();
            DrawInput("候选关卡 JSON", ref request.candidateJson, 0);
            DrawInput("生成意图 JSON", ref request.intentJson, 1);
            DrawInput("生成上下文 JSON", ref request.contextJson, 2);
            if (GUILayout.Button("检查输入并复制 AI 生成任务")) PrepareGeneration();
            if (GUILayout.Button("重新校验并复制 AI 修复任务")) PrepareRepair();
            if (!string.IsNullOrEmpty(generationFeedback)) EditorGUILayout.HelpBox(generationFeedback, MessageType.Info);
            EditorGUILayout.HelpBox("将生成或修复任务交给 AI，取得候选后粘贴回来校验。修复仅在候选被拒绝时准备；按钮不调用模型、不自动重试、不保存快照。", MessageType.None);
            DrawRepairRun();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("校验并保存快照"))
            {
                ClearOutput();
                reportJson = CandidateValidationService.ReportJson(PcgCommands.ValidateCandidate(request));
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(reportJson)))
                if (GUILayout.Button("复制校验报告")) EditorGUIUtility.systemCopyBuffer = reportJson;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("本次校验报告", EditorStyles.boldLabel);
            // 输出可选中复制；编辑显示不会改写已保存的报告。
            reportScroll = EditorGUILayout.BeginScrollView(reportScroll, GUILayout.Height(180));
            EditorGUILayout.TextArea(reportJson, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndScrollView();
        }

        void DrawRepairRun()
        {
            showRepairRun = EditorGUILayout.Foldout(showRepairRun, "有限修复（最多2次）", true);
            if (!showRepairRun) return;
            EditorGUILayout.HelpBox("开始时保存当前需求、候选、Intent 和 Context；提交使用存档中的原始 Intent 和 Context。将 AI 修改后的候选粘贴到上方候选框，填写修改说明后提交。", MessageType.Info);
            if (GUILayout.Button("开始有限修复"))
                RunRepairAction(() => PcgCommands.StartRepairRun(new RepairTaskRequest {
                    userRequest = userRequest, candidateJson = request.candidateJson,
                    intentJson = request.intentJson, contextJson = request.contextJson
                }), true);
            EditorGUI.BeginChangeCheck();
            repairRunId = EditorGUILayout.TextField("运行 ID", repairRunId);
            if (EditorGUI.EndChangeCheck()) { repairRun = null; repairRunFeedback = "运行 ID 已变更，请读取记录。"; }
            if (GUILayout.Button("读取记录"))
                RunRepairAction(() => PcgCommands.GetRepairRun(new RepairRunGetRequest { runId = repairRunId }));
            bool ready = repairRun != null && repairRun.runId == repairRunId && repairRun.status == "ready";
            if (repairRun != null && repairRun.runId == repairRunId)
            {
                EditorGUILayout.LabelField("已保存记录的状态", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"状态：{repairRun.status}；修复次数：{repairRun.attemptsUsed}/{repairRun.maxAttempts}");
                EditorGUILayout.LabelField("停止原因：" + (string.IsNullOrEmpty(repairRun.stopReason) ? "无" : repairRun.stopReason));
                using (new EditorGUI.DisabledScope(repairRun.currentReport == null))
                    if (GUILayout.Button("复制已保存的详细报告"))
                        EditorGUIUtility.systemCopyBuffer = CandidateValidationService.ReportJson(repairRun.currentReport);
            }
            if (!string.IsNullOrEmpty(repairRunFeedback)) EditorGUILayout.HelpBox(repairRunFeedback, MessageType.Info);
            using (new EditorGUI.DisabledScope(!ready || repairRun.nextTask == null || string.IsNullOrEmpty(repairRun.nextTask.repairPrompt)))
                if (GUILayout.Button("复制当前修复任务"))
                {
                    EditorGUIUtility.systemCopyBuffer = repairRun.nextTask.repairPrompt;
                    repairRunFeedback = "修复任务已复制；提交前仍需修改候选。";
                }
            EditorGUILayout.LabelField("本次修改说明");
            changeSummary = EditorGUILayout.TextArea(changeSummary, GUILayout.MinHeight(40));
            using (new EditorGUI.DisabledScope(!ready))
                if (GUILayout.Button("提交修复候选"))
                    RunRepairAction(() => PcgCommands.SubmitRepair(new RepairRunSubmitRequest {
                        runId = repairRunId, expectedAttempt = repairRun.attemptsUsed + 1,
                        candidateJson = request.candidateJson, changeSummary = changeSummary
                    }));
        }

        void RunRepairAction(Func<RepairRunSummary> action, bool isStart = false)
        {
            try
            {
                var result = action();
                if (result == null) throw new InvalidOperationException("未返回运行记录。");
                repairRun = result;
                if (isStart) repairRunId = result.runId;
                repairRunFeedback = "已读取保存的记录；未自动复制任务，剪贴板原内容未改变。";
            }
            catch (Exception e)
            {
                repairRun = null;
                repairRunFeedback = "操作失败：" + e.Message + "。请重新读取记录；未复制任务，剪贴板原内容未改变。";
            }
        }

        void GenerateContextAndIntent()
        {
            ClearOutput();
            contextFeedback = "";
            try
            {
                var context = PcgCommands.GetGenerationContext(contextRequest);
                string contextJson = JsonUtility.ToJson(context, true);
                bool fillIntent = string.IsNullOrWhiteSpace(request.intentJson);
                bool unchanged = request.contextJson == contextJson && !fillIntent;
                request.contextJson = contextJson;
                if (fillIntent) request.intentJson = JsonConvert.SerializeObject(CandidateValidationService.CreateIntent(context), Formatting.Indented);
                contextFeedback = $"已获取 {context.monsters.Length} 种怪物的上下文。" +
                    (fillIntent ? "已填入 Intent 模板。" : "保留已有 Intent，请检查它是否仍符合最新上下文。") +
                    (unchanged ? "内容与上次相同。" : "请查看下方两个 JSON 输入框。");
                ShowNotification(new GUIContent("上下文与 Intent 模板已获取"));
            }
            catch (Exception e)
            {
                // 移除失效上下文，但不丢失用户已经整理的需求。
                request.contextJson = "";
                error = "获取失败：" + e.Message;
                ShowNotification(new GUIContent("获取失败，请查看按钮下方提示"));
            }
            Repaint();
        }

        void PrepareGeneration()
        {
            ClearOutput();
            var task = PcgCommands.PrepareGeneration(new GenerationTaskRequest {
                userRequest = userRequest, intentJson = request.intentJson, contextJson = request.contextJson
            });
            reportJson = CandidateValidationService.ReportJson(task.inputReport);
            if (task.status == "ready")
            {
                EditorGUIUtility.systemCopyBuffer = task.generationPrompt;
                generationFeedback = "生成任务已复制。仅检查了 Intent 与 Context，尚未生成或检查候选关卡。";
                ShowNotification(new GUIContent("AI 生成任务已复制"));
            }
            else
            {
                error = "生成输入未通过检查，未复制任务。请查看报告；剪贴板原内容未改变。";
                ShowNotification(new GUIContent("请先解决输入问题"));
            }
        }

        void PrepareRepair()
        {
            ClearOutput();
            var task = PcgCommands.PrepareRepair(new RepairTaskRequest {
                userRequest = userRequest, candidateJson = request.candidateJson,
                intentJson = request.intentJson, contextJson = request.contextJson
            });
            reportJson = CandidateValidationService.ReportJson(task.validationReport);
            if (task.status == "ready")
            {
                EditorGUIUtility.systemCopyBuffer = task.repairPrompt;
                generationFeedback = "修复任务已复制。候选尚未通过；AI 修改后仍须重新校验。此次准备不保存快照。";
                ShowNotification(new GUIContent("AI 单次修复任务已复制"));
            }
            else if (task.status == "passed")
            {
                generationFeedback = "候选已通过静态校验，无需修复。未复制任务，剪贴板原内容未改变。";
                ShowNotification(new GUIContent("无需修复"));
            }
            else
            {
                error = "无法准备修复任务，请先处理报告中的输入或工具问题。未复制任务，剪贴板原内容未改变。";
                ShowNotification(new GUIContent("修复准备已停止"));
            }
        }

        void DrawInput(string label, ref string value, int index)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            if (GUILayout.Button("读取 JSON 文件", GUILayout.Width(120)))
            {
                string path = EditorUtility.OpenFilePanel(label, "", "json");
                if (!string.IsNullOrEmpty(path))
                {
                    ClearOutput();
                    try { value = File.ReadAllText(path); }
                    catch (Exception e) { error = "读取文件失败：" + e.Message; }
                }
            }
            EditorGUILayout.EndHorizontal();
            inputScroll[index] = EditorGUILayout.BeginScrollView(inputScroll[index], GUILayout.Height(95));
            EditorGUI.BeginChangeCheck();
            GUI.SetNextControlName("pcg-input-" + index);
            value = EditorGUILayout.TextArea(value ?? "", GUILayout.ExpandHeight(true));
            if (EditorGUI.EndChangeCheck()) ClearOutput();
            EditorGUILayout.EndScrollView();
        }
    }
}
