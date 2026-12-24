using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    public sealed class CandidateValidationWindow : EditorWindow
    {
        [SerializeField] CandidateValidationRequest request = new CandidateValidationRequest();
        [SerializeField] GenerationContextRequest contextRequest = new GenerationContextRequest();
        [SerializeField] string reportJson = "";
        [SerializeField] string inputReportJson = "";
        [SerializeField] string error = "";
        [SerializeField] string contextFeedback = "";
        [SerializeField] string userRequest = "";
        [SerializeField] string generationFeedback = "";
        [SerializeField] bool showContextDetails;
        [SerializeField] bool showContextJson;
        [SerializeField] bool showIntent = true;
        [SerializeField] bool showInputReport;
        [SerializeField] bool showReport;
        [SerializeField] bool showRepairRun;
        [SerializeField] bool showRepairHistory;
        [SerializeField] string repairRunId = "";
        [SerializeField] string repairRunStatus = "";
        [SerializeField] int repairAttempt = -1;
        [SerializeField] string repairLookupId = "";
        [SerializeField] string repairCandidateJson = "";
        [SerializeField] string changeSummary = "";
        [SerializeField] string repairRunFeedback = "";
        RepairRunSummary repairRun;
        Vector2 scroll;
        readonly Vector2[] inputScroll = new Vector2[5];
        SerializedObject serialized;

        bool RepairLocked => repairRunStatus == "ready";
        bool EditorBusy => EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling;
        static string PcgFolder => Path.Combine(Directory.GetCurrentDirectory(), "Pcg");

        [MenuItem("Arena Demo/PCG/关卡生成与静态校验", false, 100)]
        public static void Open()
        {
            var window = GetWindow<CandidateValidationWindow>("关卡生成与静态校验");
            window.minSize = new Vector2(620, 520);
            window.Show();
        }

        void OnEnable()
        {
            request ??= new CandidateValidationRequest();
            contextRequest ??= new GenerationContextRequest();
            serialized = new SerializedObject(this);
            var previousReport = ReadReport(reportJson);
            if (previousReport?.scope == "inputs")
            {
                inputReportJson = reportJson;
                reportJson = "";
            }
            if (previousReport?.scope == "static" && previousReport.status == "rejected")
                showRepairRun = true;
            CancelInitialization();
            EditorApplication.update += InitializeWhenIdle;
        }

        void CancelInitialization()
        {
            EditorApplication.update -= InitializeWhenIdle;
        }

        void InitializeWhenIdle()
        {
            if (this && EditorBusy) return;
            CancelInitialization();
            if (!this || serialized == null) return;
            if (!string.IsNullOrEmpty(repairRunId))
            {
                ReadRepairRun(repairRunId, RepairLocked || string.IsNullOrEmpty(repairRunStatus));
                Repaint();
                return;
            }
            if (!RepairLocked && string.IsNullOrWhiteSpace(request.contextJson))
            {
                GenerateContextAndIntent(isAutomatic: true);
                Repaint();
            }
        }

        void OnDisable()
        {
            CancelInitialization();
            serialized?.Dispose();
            serialized = null;
        }

        void ClearStatic()
        {
            CancelInitialization();
            reportJson = "";
            error = "";
            if (string.IsNullOrEmpty(repairRunId)) repairRunFeedback = "";
        }

        void ClearInputs()
        {
            ClearStatic();
            inputReportJson = "";
            generationFeedback = "";
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("确认上下文 → 复制生成 Prompt 给 AI → 粘贴候选并静态校验", MessageType.Info);
            if (RepairLocked)
                EditorGUILayout.HelpBox("原始输入已锁定，请在步骤④提交修复或退出当前返修。", MessageType.Info);
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            using (new EditorGUI.DisabledScope(RepairLocked || EditorBusy))
            {
                DrawContext();
                DrawIntent();
                DrawCandidateInput();
            }
            DrawStaticReport();
            DrawRepairRun();
            EditorGUILayout.EndScrollView();
        }

        void DrawContext()
        {
            EditorGUILayout.LabelField("① 上下文 Context", EditorStyles.boldLabel);
            var context = ReadContext();
            EditorGUILayout.BeginHorizontal();
            if (context != null)
                EditorGUILayout.LabelField($"关卡 {context.gameplay.levelId} | 场地 {context.gameplay.arenaSize:g} | 怪物 {context.monsters.Length} 种 | 波数 {context.rules.minWaves}～{context.rules.maxWaves} | 种子 {context.gameplay.seed}", EditorStyles.wordWrappedLabel);
            else
                EditorGUILayout.LabelField(string.IsNullOrWhiteSpace(request.contextJson) ? "尚未获取上下文" : "上下文 JSON 无效或不完整");
            if (GUILayout.Button("重新获取上下文", EditorStyles.miniButton, GUILayout.Width(110)))
            {
                CancelInitialization();
                GenerateContextAndIntent();
                context = ReadContext();
            }
            EditorGUILayout.EndHorizontal();

            if (context?.warnings != null)
                foreach (string warning in context.warnings)
                    EditorGUILayout.HelpBox(warning, MessageType.Warning);
            if (!string.IsNullOrEmpty(contextFeedback)) EditorGUILayout.HelpBox(contextFeedback, MessageType.Info);

            showContextDetails = EditorGUILayout.Foldout(showContextDetails, "上下文参数与原始 JSON", true);
            if (showContextDetails)
            {
                serialized.Update();
                DrawRequestFields(serialized.FindProperty(nameof(contextRequest)));
                if (serialized.ApplyModifiedProperties())
                {
                    CancelInitialization();
                    request.contextJson = "";
                    contextFeedback = "";
                    ClearInputs();
                }

                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(request.contextJson)))
                    if (GUILayout.Button("复制 Context JSON")) EditorGUIUtility.systemCopyBuffer = request.contextJson;
                showContextJson = EditorGUILayout.Foldout(showContextJson, "原始 Context JSON", true);
                if (showContextJson) DrawJson(request.contextJson, 0, 120);
            }
            EditorGUILayout.Space();
        }

        internal static void DrawRequestFields(SerializedProperty requestProperty)
        {
            var property = requestProperty.Copy();
            var end = property.GetEndProperty();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren) && !SerializedProperty.EqualContents(property, end))
            {
                enterChildren = false;
                var field = typeof(GenerationContextRequest).GetField(property.name);
                string label = field?.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? property.displayName;
                EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), true);
            }
        }

        GenerationContext ReadContext()
        {
            try
            {
                var context = JsonConvert.DeserializeObject<GenerationContext>(request.contextJson ?? "");
                return context?.request != null && context.gameplay != null && context.monsters != null &&
                    context.rules != null && !string.IsNullOrEmpty(context.contentHash) ? context : null;
            }
            catch (JsonException) { return null; }
        }

        void GenerateContextAndIntent(bool isAutomatic = false)
        {
            ClearInputs();
            contextFeedback = "";
            try
            {
                var context = PcgCommands.GetGenerationContext(contextRequest);
                request.contextJson = JsonUtility.ToJson(context, true);
                contextRequest = context.request;
                bool fillIntent = string.IsNullOrWhiteSpace(request.intentJson);
                if (fillIntent) FillIntent(context);
                if (!isAutomatic)
                    contextFeedback = fillIntent ? "已获取当前 Context 并填入 Intent 模板。" : "已获取当前 Context，请确认已有 Intent 仍符合要求。";
            }
            catch (Exception e)
            {
                request.contextJson = "";
                error = "获取上下文失败：" + e.Message;
            }
        }

        void FillIntent(GenerationContext context)
        {
            request.intentJson = JsonConvert.SerializeObject(CandidateValidationService.CreateIntent(context), Formatting.Indented);
            ClearInputs();
        }

        void DrawIntent()
        {
            showIntent = EditorGUILayout.Foldout(showIntent, "② 需求与 Intent", true);
            if (showIntent)
            {
                EditorGUILayout.LabelField("用户原始需求（可选）", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                userRequest = EditorGUILayout.TextArea(userRequest ?? "", GUILayout.MinHeight(45));
                if (EditorGUI.EndChangeCheck()) ClearInputs();
                EditorGUILayout.HelpBox("Intent v2：preferences 指导 AI；数量、占比、跨波增量由程序检查。waveCount=0 允许自由选择波数，按波约束需要固定波数。", MessageType.None);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Intent JSON", EditorStyles.boldLabel);
                var context = ReadContext();
                using (new EditorGUI.DisabledScope(context == null))
                    if (GUILayout.Button("填充 Intent 模板") &&
                        (string.IsNullOrWhiteSpace(request.intentJson) || EditorUtility.DisplayDialog("填充模板", "替换当前 Intent？", "替换", "取消")))
                        FillIntent(context);
                if (GUILayout.Button("导入 JSON") && ImportJson(ref request.intentJson)) ClearInputs();
                EditorGUILayout.EndHorizontal();
                EditorGUI.BeginChangeCheck();
                request.intentJson = DrawJson(request.intentJson, 1, 120);
                if (EditorGUI.EndChangeCheck()) ClearInputs();
                if (GUILayout.Button("检查约束并复制「AI 生成 Prompt」到剪贴板")) PrepareGeneration();
                if (!string.IsNullOrEmpty(generationFeedback)) EditorGUILayout.HelpBox(generationFeedback, MessageType.Info);
                DrawReport(inputReportJson, "输入检查", ref showInputReport, 2);
            }
            EditorGUILayout.Space();
        }

        void DrawCandidateInput()
        {
            EditorGUILayout.LabelField("③ 候选关卡与静态校验", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("粘贴候选 JSON"))
            {
                request.candidateJson = EditorGUIUtility.systemCopyBuffer;
                ClearStatic();
            }
            if (GUILayout.Button("导入 JSON") && ImportJson(ref request.candidateJson)) ClearStatic();
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(request.candidateJson)))
                if (GUILayout.Button("另存为 JSON")) SaveCandidate();
            EditorGUILayout.EndHorizontal();
            EditorGUI.BeginChangeCheck();
            request.candidateJson = DrawJson(request.candidateJson, 3, 150);
            if (EditorGUI.EndChangeCheck()) ClearStatic();
            if (GUILayout.Button("校验并保存快照"))
            {
                ClearStatic();
                try { SetStaticReport(PcgCommands.ValidateCandidate(request)); }
                catch (Exception e) { error = "校验失败：" + e.Message; }
            }
        }

        void DrawStaticReport()
        {
            var report = DrawReport(reportJson, "静态校验", ref showReport, 4);
            bool passed = MatchesPassedReport(report);
            if (report?.scope == "static" && report.status == "passed" && !passed)
                EditorGUILayout.HelpBox("报告与当前输入指纹不一致，请重新静态校验。", MessageType.Warning);
            EditorGUILayout.HelpBox("实机运行使用 ArenaDemo 场景绑定配置。", MessageType.Info);
            if (ReadContext()?.gameplay.seed == 0)
                EditorGUILayout.HelpBox("Context 种子为 0：自动观察需填写正整数种子；手动试玩时 Runtime 实际使用种子 1。", MessageType.Warning);
            using (new EditorGUI.DisabledScope(!passed || RepairLocked || EditorBusy))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("送入自动运行观察")) OpenPlay(true);
                if (GUILayout.Button("手动进局试玩")) OpenPlay(false);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.Space();
        }

        bool MatchesPassedReport(CandidateValidationReport report)
        {
            if (report?.scope != "static" || report.status != "passed" ||
                report.candidateHash != CandidateValidationService.Hash(request.candidateJson) ||
                report.intentHash != CandidateValidationService.Hash(request.intentJson))
                return false;
            var context = ReadContext();
            return context != null && report.contextHash == context.contentHash &&
                report.currentContextHash == context.contentHash && report.rulesetId == context.rules.rulesetId &&
                GenerationContextService.ComputeHash(context) == context.contentHash;
        }

        void OpenPlay(bool automatic)
        {
            try
            {
                if (!MatchesPassedReport(ReadReport(reportJson))) return;
                var input = CandidateValidationService.ValidateInputs(request.intentJson, request.contextJson, out var context, out _);
                inputReportJson = CandidateValidationService.ReportJson(input);
                if (input.scope != "inputs" || input.status != "passed")
                {
                    ClearStatic();
                    showIntent = true;
                    error = "实机启动前输入复检未通过，请查看步骤②并重新静态校验。";
                    return;
                }
                if (automatic)
                    CandidateWaveWindow.OpenSnapshot(request.candidateJson, context.gameplay.seed);
                else
                    CandidatePlaySession.StartSnapshot(request.candidateJson, "工作台快照", context.gameplay.seed, "manual");
            }
            catch (Exception e) { error = "无法打开实机入口：" + e.Message; }
        }

        void PrepareGeneration()
        {
            error = "";
            generationFeedback = "";
            try
            {
                var task = PcgCommands.PrepareGeneration(new GenerationTaskRequest {
                    userRequest = userRequest, intentJson = request.intentJson, contextJson = request.contextJson
                });
                inputReportJson = CandidateValidationService.ReportJson(task.inputReport);
                if (task.status == "ready" && task.inputReport?.scope == "inputs" && task.inputReport.status == "passed")
                {
                    EditorGUIUtility.systemCopyBuffer = task.generationPrompt;
                    generationFeedback = "AI 生成 Prompt 已复制，候选仍需在步骤③静态校验。";
                }
                else
                {
                    ClearStatic();
                    error = "生成输入未通过检查，未复制 Prompt。";
                }
            }
            catch (Exception e)
            {
                ClearInputs();
                error = "生成任务准备失败：" + e.Message;
            }
        }

        RepairTaskRequest RepairRequest() => new RepairTaskRequest {
            userRequest = userRequest, candidateJson = request.candidateJson,
            intentJson = request.intentJson, contextJson = request.contextJson
        };

        void ExitRepairRun()
        {
            CancelInitialization();
            if ((!string.IsNullOrWhiteSpace(repairCandidateJson) || !string.IsNullOrWhiteSpace(changeSummary)) &&
                !EditorUtility.DisplayDialog("退出当前返修", $"退出将丢弃未提交的草稿。磁盘归档保留，可按原 ID {repairRunId} 恢复。", "丢弃并退出", "取消"))
                return;

            repairRunId = "";
            repairRunStatus = "";
            repairAttempt = -1;
            repairRun = null;
            repairLookupId = "";
            repairCandidateJson = "";
            changeSummary = "";
            repairRunFeedback = "";
            showRepairHistory = false;
            contextFeedback = "";
            showReport = false;
            showInputReport = false;
            ClearInputs();
        }

        void DrawRepairRun()
        {
            showRepairRun = EditorGUILayout.Foldout(showRepairRun, "④ 返修区（最多 2 轮）", true);
            using (new EditorGUI.DisabledScope(EditorBusy))
            {
                if (!string.IsNullOrEmpty(repairRunId))
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.SelectableLabel("当前运行 ID：" + repairRunId, GUILayout.Height(EditorGUIUtility.singleLineHeight));
                    if (GUILayout.Button("退出当前返修", GUILayout.Width(110))) ExitRepairRun();
                    EditorGUILayout.EndHorizontal();
                    if (string.IsNullOrEmpty(repairRunId)) return;

                    string progress = repairRun == null ? "待读取" : $"{repairRun.attemptsUsed}/{repairRun.maxAttempts} 次";
                    string status = string.IsNullOrEmpty(repairRunStatus) ? "待读取" : repairRunStatus;
                    EditorGUILayout.LabelField($"运行状态：{status} | 已修复：{progress}");
                    if (!string.IsNullOrEmpty(repairRun?.stopReason))
                        EditorGUILayout.LabelField("停止原因：" + repairRun.stopReason);
                }
                if (!string.IsNullOrEmpty(repairRunFeedback)) EditorGUILayout.HelpBox(repairRunFeedback, MessageType.Info);
                if (!showRepairRun) return;
                EditorGUILayout.HelpBox("开始后锁定原始输入。将 AI 修订后的完整候选填入本区，提交后同步步骤③及报告。", MessageType.Info);
                if (!RepairLocked)
                {
                    var report = ReadReport(reportJson);
                    using (new EditorGUI.DisabledScope(!string.IsNullOrEmpty(repairRunId) ||
                        report?.status != "rejected" || report.scope != "static"))
                        if (GUILayout.Button("开始有限修复")) RunRepairAction(() => PcgCommands.StartRepairRun(RepairRequest()));
                }

                showRepairHistory = EditorGUILayout.Foldout(showRepairHistory, "历史返修记录", true);
                if (showRepairHistory)
                {
                    using (new EditorGUI.DisabledScope(RepairLocked))
                    {
                        repairLookupId = EditorGUILayout.TextField("历史运行 ID", repairLookupId);
                        using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(repairLookupId)))
                            if (GUILayout.Button("加载运行记录")) ReadRepairRun(repairLookupId.Trim(), true);
                    }
                    if (!string.IsNullOrEmpty(repairRunId) && GUILayout.Button("刷新当前记录"))
                        ReadRepairRun(repairRunId, true);
                }

                bool ready = RepairLocked && repairRun?.status == "ready" && repairRun.runId == repairRunId;
                if (RepairLocked)
                {
                    using (new EditorGUI.DisabledScope(!ready || string.IsNullOrEmpty(repairRun?.nextTask?.repairPrompt)))
                        if (GUILayout.Button("复制当前返修 Prompt"))
                        {
                            EditorGUIUtility.systemCopyBuffer = repairRun.nextTask.repairPrompt;
                            repairRunFeedback = "返修 Prompt 已复制。";
                        }
                    EditorGUILayout.LabelField("AI 修复后的候选 JSON", EditorStyles.boldLabel);
                    if (GUILayout.Button("粘贴修复候选")) repairCandidateJson = EditorGUIUtility.systemCopyBuffer;
                    repairCandidateJson = EditorGUILayout.TextArea(repairCandidateJson ?? "", GUILayout.MinHeight(110));
                    EditorGUILayout.LabelField("本次修改说明");
                    changeSummary = EditorGUILayout.TextArea(changeSummary ?? "", GUILayout.MinHeight(45));
                    using (new EditorGUI.DisabledScope(!ready || string.IsNullOrWhiteSpace(repairCandidateJson)))
                        if (GUILayout.Button("提交修复候选"))
                            RunRepairAction(() => PcgCommands.SubmitRepair(new RepairRunSubmitRequest {
                                runId = repairRunId, expectedAttempt = repairRun.attemptsUsed + 1,
                                candidateJson = repairCandidateJson, changeSummary = changeSummary
                            }));
                }
            }
        }

        void RunRepairAction(Func<RepairRunSummary> action)
        {
            CancelInitialization();
            try
            {
                ApplyRepairRun(action(), true);
            }
            catch (Exception e)
            {
                repairRun = null;
                repairRunFeedback = "操作失败：" + e.Message + (string.IsNullOrEmpty(repairRunId)
                    ? "。请检查 Pcg/RepairRuns 中是否留下未完成的记录。"
                    : "。请在「历史返修记录」中刷新当前记录，或退出当前返修。");
            }
        }

        void ReadRepairRun(string id, bool synchronize)
        {
            CancelInitialization();
            try { ApplyRepairRun(PcgCommands.GetRepairRun(new RepairRunGetRequest { runId = id }), synchronize); }
            catch (Exception e)
            {
                if (id == repairRunId) repairRun = null;
                repairRunFeedback = "读取记录失败：" + e.Message + (string.IsNullOrEmpty(repairRunId)
                    ? "。请在「历史返修记录」中核对运行 ID。"
                    : "。请在「历史返修记录」中刷新当前记录，或退出当前返修。");
            }
        }

        void ApplyRepairRun(RepairRunSummary result, bool synchronize)
        {
            if (result == null || string.IsNullOrEmpty(result.runId) || result.currentReport == null)
                throw new InvalidDataException("运行记录无效。");
            // 同一轮的未提交草稿可跨域重载保留；切换运行或已推进次数后不复用旧草稿。
            bool newAttempt = repairRunId != result.runId || repairAttempt != result.attemptsUsed;
            if (synchronize || result.status == "ready" || newAttempt)
            {
                string folder = Path.Combine(PcgFolder, "RepairRuns", result.runId);
                var original = JsonConvert.DeserializeObject<RepairTaskRequest>(File.ReadAllText(Path.Combine(folder, "request.json")));
                string candidate = File.ReadAllText(Path.Combine(folder, $"attempt-{result.attemptsUsed:00}", "candidate.json"));
                var context = JsonConvert.DeserializeObject<GenerationContext>(original?.contextJson ?? "");
                if (context?.request == null || context.gameplay == null || context.rules == null || context.monsters == null ||
                    string.IsNullOrEmpty(context.contentHash) || context.contentHash != result.currentReport.contextHash ||
                    GenerationContextService.ComputeHash(context) != context.contentHash ||
                    result.currentReport.candidateHash != CandidateValidationService.Hash(candidate) ||
                    result.currentReport.intentHash != CandidateValidationService.Hash(original.intentJson))
                    throw new InvalidDataException("归档输入与报告指纹不一致。");
                string archivedReport = CandidateValidationService.ReportJson(result.currentReport);

                ClearInputs();
                userRequest = original.userRequest;
                request.candidateJson = candidate;
                request.intentJson = original.intentJson;
                request.contextJson = original.contextJson;
                contextRequest = context.request;
                contextFeedback = "已同步修复运行的原始上下文。";
                reportJson = archivedReport;
            }
            repairRunId = result.runId;
            repairRunStatus = result.status;
            showRepairRun = true;
            if (newAttempt)
            {
                repairCandidateJson = "";
                changeSummary = "";
            }
            repairAttempt = result.attemptsUsed;
            repairRun = result;
            repairRunFeedback = "已读取运行记录。";
        }

        void SetStaticReport(CandidateValidationReport report)
        {
            reportJson = CandidateValidationService.ReportJson(report);
            if (report?.status == "rejected") showRepairRun = true;
        }

        static CandidateValidationReport ReadReport(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var root = JObject.Parse(json);
                if (root["scope"]?.Type != JTokenType.String || root["status"]?.Type != JTokenType.String)
                    return null;
                return root.ToObject<CandidateValidationReport>();
            }
            catch (JsonException) { return null; }
        }

        CandidateValidationReport DrawReport(string json, string label, ref bool expanded, int index)
        {
            var report = ReadReport(json);
            if (report == null)
            {
                EditorGUILayout.HelpBox(string.IsNullOrEmpty(json) ? label + "：待检查" : label + "：报告 JSON 无效", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox($"{label} · {report.scope} / {report.status}",
                    report.status == "passed" ? MessageType.Info : report.status == "rejected" ? MessageType.Warning : MessageType.Error);
                if (report.issues != null)
                    foreach (ValidationIssue issue in report.issues)
                    {
                        if (issue == null) continue;
                        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                        EditorGUILayout.LabelField($"{issue.code} · {issue.stage}", EditorStyles.boldLabel);
                        EditorGUILayout.LabelField(issue.path ?? "", EditorStyles.wordWrappedLabel);
                        EditorGUILayout.LabelField(issue.message ?? "", EditorStyles.wordWrappedLabel);
                        EditorGUILayout.LabelField($"实际：{issue.actual?.ToString(Formatting.None)} | 预期：{issue.expected?.ToString(Formatting.None)}", EditorStyles.wordWrappedLabel);
                        EditorGUILayout.EndVertical();
                    }
            }
            if (!string.IsNullOrEmpty(json))
            {
                expanded = EditorGUILayout.Foldout(expanded, label + "报告 JSON", true);
                if (expanded) DrawJson(json, index, 150);
                if (GUILayout.Button("复制" + label + "报告")) EditorGUIUtility.systemCopyBuffer = json;
            }
            return report;
        }

        bool ImportJson(ref string value)
        {
            string path = EditorUtility.OpenFilePanel("导入 JSON", PcgFolder, "json");
            if (string.IsNullOrEmpty(path)) return false;
            try { value = File.ReadAllText(path); return true; }
            catch (Exception e) { error = "读取失败：" + e.Message; return false; }
        }

        void SaveCandidate()
        {
            string path = EditorUtility.SaveFilePanel("另存候选 JSON", PcgFolder, "candidate", "json");
            if (string.IsNullOrEmpty(path)) return;
            try { File.WriteAllText(path, request.candidateJson); }
            catch (Exception e) { error = "保存失败：" + e.Message; }
        }

        string DrawJson(string value, int index, float height)
        {
            inputScroll[index] = EditorGUILayout.BeginScrollView(inputScroll[index], GUILayout.Height(height));
            string text = EditorGUILayout.TextArea(value ?? "", GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
            return text;
        }
    }
}
