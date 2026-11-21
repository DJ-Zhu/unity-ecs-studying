using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;

namespace ArenaDemo.Editor.Pcg
{
    [Serializable]
    public sealed class RepairRunSubmitRequest : IStructuredCommandInput
    {
        [CliArg("runId", "运行标识，32位小写 GUID。")]
        public string runId;
        [CliArg("expectedAttempt", "本次修复序号，首次为1；拒绝旧请求。")]
        public int expectedAttempt;
        [CliArg("candidateJson", "修改后的完整候选 JSON 文本。")]
        public string candidateJson;
        [CliArg("changeSummary", "本次修改说明。")]
        public string changeSummary;
    }

    [Serializable]
    public sealed class RepairRunGetRequest : IStructuredCommandInput
    {
        [CliArg("runId", "运行标识，32位小写 GUID。")]
        public string runId;
    }

    [Serializable]
    public sealed class RepairRunSummary
    {
        public int runSchemaVersion = 1;
        public string workflowVersion = "pcg-repair-loop-1";
        public string runId;
        public string status;
        public string stopReason;
        public int attemptsUsed;
        public int maxAttempts = 2;
        public CandidateValidationReport currentReport;
        public RepairTask nextTask;
        public List<string> candidateComparisonHashes = new List<string>();
    }
}
