using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    // 单会话顺序调用：保存锁定输入，由外层 AI 提交每次修改，程序负责停止决策。
    public sealed class RepairRunService
    {
        readonly string root;
        readonly Func<GenerationContextRequest, GenerationContext> buildContext;
        readonly Func<ConfigData.Tables> loadTables;

        public RepairRunService(string root = null,
            Func<GenerationContextRequest, GenerationContext> buildContext = null,
            Func<ConfigData.Tables> loadTables = null)
        {
            this.root = root ?? Path.Combine(Application.dataPath, "..", "Pcg", "RepairRuns");
            this.buildContext = buildContext;
            this.loadTables = loadTables;
        }

        public RepairRunSummary Start(RepairTaskRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            string id = Guid.NewGuid().ToString("N");
            string directory = RunDirectory(id);
            Directory.CreateDirectory(directory);
            // 持有文件句柄，其他写入者只会收到 IO 错误，不会消耗预算。
            using (Lock(directory))
            {
                WriteNew(Path.Combine(directory, "request.json"), Json(request));
                WriteNew(Path.Combine(directory, "intent.json"), request.intentJson);
                WriteNew(Path.Combine(directory, "context.json"), request.contextJson);
                var state = new RepairRunSummary { runId = id };
                Evaluate(state, request, false);
                SaveAttempt(directory, 0, request.candidateJson, "初稿", state);
                SaveSummary(directory, state);
                return state;
            }
        }

        public RepairRunSummary Get(string runId)
        {
            string directory = RunDirectory(runId);
            var state = JsonConvert.DeserializeObject<RepairRunSummary>(File.ReadAllText(Path.Combine(directory, "summary.json")));
            if (state == null || state.runId != runId || state.runSchemaVersion != 1 ||
                state.workflowVersion != "pcg-repair-loop-1" || state.maxAttempts != 2 ||
                state.attemptsUsed < 0 || state.attemptsUsed > 2 || state.currentReport == null ||
                state.candidateComparisonHashes == null ||
                state.candidateComparisonHashes.Count != state.attemptsUsed + 1 ||
                !(new[] { "ready", "passed", "blocked", "error", "stopped" }).Contains(state.status))
                throw new InvalidDataException("运行摘要无效或版本不受支持。");
            if (Directory.Exists(Path.Combine(directory, "attempt-" + (state.attemptsUsed + 1).ToString("00"))))
                throw new IOException("已有后续修复归档但摘要未完成更新；请检查存档，不能从旧摘要继续。");
            return state;
        }

        public RepairRunSummary Submit(RepairRunSubmitRequest submission)
        {
            if (submission == null) throw new ArgumentNullException(nameof(submission));
            string directory = RunDirectory(submission.runId);
            using (Lock(directory))
            {
                var state = Get(submission.runId);
                if (state.status != "ready") throw new InvalidOperationException("运行已结束，不能继续提交。");
                if (submission.expectedAttempt != state.attemptsUsed + 1)
                    throw new InvalidOperationException("修复序号已过期；请先读取当前运行。");
                var request = JsonConvert.DeserializeObject<RepairTaskRequest>(File.ReadAllText(Path.Combine(directory, "request.json")));
                request.candidateJson = submission.candidateJson;
                state.attemptsUsed++;
                Evaluate(state, request, true);
                SaveAttempt(directory, state.attemptsUsed, submission.candidateJson, submission.changeSummary, state);
                SaveSummary(directory, state);
                return state;
            }
        }

        void Evaluate(RepairRunSummary state, RepairTaskRequest request, bool repair)
        {
            var report = CandidateValidationService.Validate(new CandidateValidationRequest {
                candidateJson = request.candidateJson, intentJson = request.intentJson, contextJson = request.contextJson
            }, buildContext, loadTables);
            state.currentReport = report;
            state.nextTask = null;
            state.stopReason = null;
            state.status = report.status;
            string hash = ComparisonHash(request.candidateJson);
            if (report.status == "rejected")
            {
                if (repair && state.candidateComparisonHashes.Contains(hash))
                { state.status = "stopped"; state.stopReason = "repeated_candidate"; }
                else if (state.attemptsUsed >= state.maxAttempts)
                { state.status = "stopped"; state.stopReason = "attempt_limit"; }
                else
                {
                    state.status = "ready";
                    state.nextTask = RepairTaskService.FromReport(request, report, true);
                    state.nextTask.repairPrompt += "\n\n本任务属于有限修复运行 " + state.runId +
                        "。修改后调用 pcg_submit_repair，runId=" + state.runId +
                        "，expectedAttempt=" + (state.attemptsUsed + 1) +
                        "，提交 candidateJson 和 changeSummary；由该工具校验并决定是否继续。";
                    state.nextTask.promptHash = PcgFingerprint.Hash(state.nextTask.repairPrompt);
                }
            }
            state.candidateComparisonHashes.Add(hash);
        }

        string RunDirectory(string id)
        {
            if (id == null || !Regex.IsMatch(id, "\\A[0-9a-f]{32}\\z"))
                throw new ArgumentException("runId 必须为32位小写 GUID。", nameof(id));
            return Path.Combine(root, id);
        }

        static FileStream Lock(string directory) => new FileStream(Path.Combine(directory, ".write.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        static string Json(object value) => JsonConvert.SerializeObject(value, Formatting.Indented);

        static void SaveAttempt(string directory, int attempt, string candidate, string changes, RepairRunSummary state)
        {
            string path = Path.Combine(directory, "attempt-" + attempt.ToString("00"));
            if (Directory.Exists(path)) throw new IOException("该次修复已有归档；未覆盖，请检查存档。");
            Directory.CreateDirectory(path);
            WriteNew(Path.Combine(path, "candidate.json"), candidate);
            WriteNew(Path.Combine(path, "report.json"), CandidateValidationService.ReportJson(state.currentReport));
            WriteNew(Path.Combine(path, "changes.txt"), changes);
            if (state.nextTask != null) WriteNew(Path.Combine(path, "next-task.json"), Json(state.nextTask));
        }

        static void WriteNew(string path, string contents)
        {
            using (var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write)))
                writer.Write(contents ?? "");
        }

        static void SaveSummary(string directory, RepairRunSummary state)
        {
            string target = Path.Combine(directory, "summary.json");
            string temporary = Path.Combine(directory, "summary-" + Guid.NewGuid().ToString("N") + ".tmp");
            WriteNew(temporary, Json(state));
            try
            {
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        static string ComparisonHash(string json)
        {
            try { return "json:" + PcgFingerprint.Hash(Canonical(JToken.Parse(json ?? "")).ToString(Formatting.None)); }
            catch (JsonException) { return "raw:" + PcgFingerprint.Hash(json); }
        }

        static JToken Canonical(JToken token)
        {
            if (token is JObject obj)
                return new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
                    .Select(p => new JProperty(p.Name, Canonical(p.Value))));
            if (token is JArray array) return new JArray(array.Select(Canonical));
            return token.DeepClone();
        }
    }
}
