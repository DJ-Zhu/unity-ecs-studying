using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    [Serializable]
    public sealed class CandidateValidationRequest : IStructuredCommandInput
    {
        [InspectorName("候选关卡 JSON"), Tooltip("沿用 LevelData 格式；粘贴原始文本。")]
        [CliArg("candidateJson", "候选关卡原始 JSON 文本。")]
        public string candidateJson = "";
        [InspectorName("生成意图 JSON"), Tooltip("支持严格 v1 四字段与 v2 文字偏好、按波数量/比例和数量递增约束。")]
        [CliArg("intentJson", "最小生成意图 JSON 文本。")]
        public string intentJson = "";
        [InspectorName("生成上下文 JSON"), Tooltip("生成上下文工具实际返回的完整快照。")]
        [CliArg("contextJson", "生成上下文工具返回的完整 JSON。")]
        public string contextJson = "";
    }

    [Serializable]
    public sealed class CandidateIntent
    {
        public int schemaVersion = 2;
        public int levelId;
        public int waveCount;
        public int[] allowedMonsterIds = Array.Empty<int>();
        public string preferences = "";
        public MonsterWaveConstraint[] monsterWaveConstraints = Array.Empty<MonsterWaveConstraint>();
        public MonsterCountIncrease[] monsterCountIncreases = Array.Empty<MonsterCountIncrease>();
    }

    [Serializable]
    public sealed class MonsterWaveConstraint
    {
        public int waveIndex, monsterId, minCount;
        public int maxCount = -1;
        public double maxShare = 1;
    }

    [Serializable]
    public sealed class MonsterCountIncrease
    {
        public int monsterId, fromWave, toWave;
    }

    [Serializable]
    public sealed class CandidateValidationReport
    {
        public int reportSchemaVersion = 1;
        public string validatorVersion = "pcg-static-2";
        public string validationId = Guid.NewGuid().ToString("N");
        public string createdAtUtc = DateTime.UtcNow.ToString("O");
        public string candidateHash, intentHash, contextHash, currentContextHash, rulesetId;
        public string scope = "static";
        public string status;
        public List<string> completedStages = new List<string>();
        public List<ValidationIssue> issues = new List<ValidationIssue>();
    }
}
