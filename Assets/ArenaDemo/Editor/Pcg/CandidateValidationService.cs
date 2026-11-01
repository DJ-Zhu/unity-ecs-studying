using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    public static class CandidateValidationService
    {
        public static string Hash(string text) => PcgFingerprint.Hash(text);

        public static CandidateIntent CreateIntent(GenerationContext context) => new CandidateIntent { levelId = context.gameplay.levelId };
        public static string ReportJson(CandidateValidationReport report) => JsonConvert.SerializeObject(report, Formatting.Indented);

        // 纯校验；可注入只读上下文来源来检验目录故障，绝不保存输入或修改资源。
        public static CandidateValidationReport Validate(CandidateValidationRequest request,
            Func<GenerationContextRequest, GenerationContext> buildContext = null,
            Func<ConfigData.Tables> loadTables = null)
        {
            var report = new CandidateValidationReport();
            try
            {
                if (request == null) throw new ArgumentNullException(nameof(request));
                report.candidateHash = Hash(request.candidateJson);
                report.intentHash = Hash(request.intentJson);
                var context = ReadContext(request.contextJson, report);
                if (context == null) { report.status = "blocked"; return report; }
                report.completedStages.Add("context.integrity");
                var current = (buildContext ?? GenerationContextService.Build)(context.request);
                if (current == null) throw new InvalidOperationException("当前上下文来源返回空值。");
                report.currentContextHash = current.contentHash;
                report.rulesetId = current.rules.rulesetId;
                report.completedStages.Add("context.current");
                var tables = (loadTables ?? ArenaContent.LoadTables)();
                var catalogIssues = ArenaContentValidation.ValidateCatalog(tables);
                if (catalogIssues.Count > 0)
                {
                    report.issues.AddRange(catalogIssues);
                    report.status = "error";
                    return report;
                }
                report.completedStages.Add("catalog");
                if (context.contentHash != current.contentHash)
                    report.issues.Add(LevelValidation.Issue("CONTEXT_STALE", "context.current", "/contentHash", "上下文已过期，请重新获取并确认 Intent。", context.contentHash, current.contentHash));
                if (current.monsters.Length == 0)
                    report.issues.Add(LevelValidation.Issue("CONTEXT_EMPTY_CATALOG", "context.current", "/monsters", "上下文没有可生成的怪物。", 0, ">=1"));
                var intent = ReadIntent(request.intentJson, current, report);
                if (report.issues.Count > 0) { report.status = "blocked"; return report; }
                report.completedStages.Add("intent");
                var candidateIssues = LevelValidation.Parse(request.candidateJson, current.gameplay.levelId, out var level);
                report.issues.AddRange(candidateIssues);
                if (!candidateIssues.Any(i => i.stage == "candidate.structure")) report.completedStages.Add("candidate.structure");
                if (candidateIssues.Count > 0) { report.status = "rejected"; return report; }
                report.completedStages.Add("candidate.runtime");
                report.issues.AddRange(ArenaContentValidation.ValidateReferences(tables, level, current.gameplay.arenaSize * .5f));
                ValidateBusiness(level, intent, current, report.issues);
                report.completedStages.Add("candidate.pcg");
                report.status = report.issues.Count == 0 ? "passed" : "rejected";
            }
            catch (Exception e)
            {
                report.status = "error";
                report.issues.Add(LevelValidation.Issue("TOOL_ERROR", "tool", "", "工具或当前目录读取失败：" + e.Message, e.GetType().Name, "successful tool execution"));
            }
            return report;
        }

        static GenerationContext ReadContext(string json, CandidateValidationReport report)
        {
            const string stage = "context.integrity";
            int before = report.issues.Count;
            var root = LevelValidation.ReadObject(json, stage, report.issues);
            if (root == null) return null;
            try
            {
                var context = root.ToObject<GenerationContext>(JsonSerializer.Create(new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error }));
                if (context == null || context.schemaVersion != 1 || context.request == null || context.gameplay == null ||
                    context.rules == null || context.monsters == null || context.waveCountBounds == null || context.warnings == null ||
                    string.IsNullOrEmpty(context.contentHash)) throw new JsonException("上下文必填内容缺失或版本不受支持。");
                report.contextHash = context.contentHash;
                // 与程序完整序列化形状比较，拒绝未知字段、缺字段及被隐式转换的类型。
                if (!SameShape(root, JObject.Parse(JsonUtility.ToJson(context)))) throw new JsonException("上下文字段、空值或类型不符合完整快照契约。");
                string hash = GenerationContextService.ComputeHash(context);
                if (hash != context.contentHash)
                    report.issues.Add(LevelValidation.Issue("CONTEXT_HASH", stage, "/contentHash", "上下文指纹不一致；可能被修改或来自不兼容版本，请重新获取。", context.contentHash, hash));
                return report.issues.Count == before ? context : null;
            }
            catch (Exception e) when (e is JsonException || e is ArgumentException || e is OverflowException)
            {
                report.issues.Add(LevelValidation.Issue("CONTEXT_INVALID", stage, "", "上下文快照无效：" + e.Message));
                return null;
            }
        }

        static bool SameShape(JToken input, JToken canonical)
        {
            if (canonical is JObject obj)
                return input is JObject other && other.Count == obj.Count && obj.Properties().All(p => other[p.Name] != null && SameShape(other[p.Name], p.Value));
            if (canonical is JArray array)
                return input is JArray otherArray && otherArray.Count == array.Count && array.Select((v, i) => SameShape(otherArray[i], v)).All(v => v);
            return input.Type == canonical.Type ||
                (input.Type == JTokenType.Integer && canonical.Type == JTokenType.Float) ||
                (input.Type == JTokenType.Float && canonical.Type == JTokenType.Integer && input.Value<double>() == Math.Truncate(input.Value<double>()));
        }

        static CandidateIntent ReadIntent(string json, GenerationContext context, CandidateValidationReport report)
        {
            const string stage = "intent";
            var issues = report.issues;
            var root = LevelValidation.ReadObject(json, stage, issues);
            if (root == null) return null;
            var intent = new CandidateIntent();
            bool version = LevelValidation.Int(root, "schemaVersion", "", stage, issues, out intent.schemaVersion);
            bool id = LevelValidation.Int(root, "levelId", "", stage, issues, out intent.levelId);
            bool waves = LevelValidation.Int(root, "waveCount", "", stage, issues, out intent.waveCount);
            foreach (var p in root.Properties())
                if (p.Name != "schemaVersion" && p.Name != "levelId" && p.Name != "waveCount" && p.Name != "allowedMonsterIds")
                    issues.Add(LevelValidation.Issue("INTENT_UNKNOWN_FIELD", stage, "/" + p.Name.Replace("~", "~0").Replace("/", "~1"), "Intent 包含未知字段。", p.Name));
            if (version && intent.schemaVersion != 1) issues.Add(LevelValidation.Issue("INTENT_VERSION", stage, "/schemaVersion", "仅支持 Intent schemaVersion=1。", intent.schemaVersion, 1));
            if (id && intent.levelId != context.gameplay.levelId) issues.Add(LevelValidation.Issue("INTENT_LEVEL_ID", stage, "/levelId", "Intent 必须使用上下文参考关卡 ID。", intent.levelId, context.gameplay.levelId));
            if (waves && intent.waveCount != 0 && (intent.waveCount < context.rules.minWaves || intent.waveCount > context.rules.maxWaves))
                issues.Add(LevelValidation.Issue("INTENT_WAVE_COUNT", stage, "/waveCount", "waveCount 必须为 0 或规则范围内的指定波数。", intent.waveCount, new { choose = 0, min = context.rules.minWaves, max = context.rules.maxWaves }));
            if (LevelValidation.Field(root, "allowedMonsterIds", JTokenType.Array, "", stage, issues))
            {
                var array = (JArray)root["allowedMonsterIds"]; var ids = new List<int>();
                for (int i = 0; i < array.Count; i++)
                {
                    string path = "/allowedMonsterIds/" + i;
                    if (array[i].Type != JTokenType.Integer || !int.TryParse(array[i].ToString(), out int monsterId))
                    { issues.Add(LevelValidation.Issue("INTENT_MONSTER_TYPE", stage, path, "怪物 ID 必须为 Int32 整数。", array[i], "Int32")); continue; }
                    if (!context.monsters.Any(m => m.id == monsterId)) issues.Add(LevelValidation.Issue("INTENT_MONSTER_UNKNOWN", stage, path, "允许列表必须是上下文怪物目录的子集。", monsterId, context.monsters.Select(m => m.id).ToArray()));
                    if (ids.Contains(monsterId)) issues.Add(LevelValidation.Issue("INTENT_MONSTER_DUPLICATE", stage, path, "允许列表不能重复。", monsterId, "unique"));
                    ids.Add(monsterId);
                }
                intent.allowedMonsterIds = ids.ToArray();
            }
            return intent;
        }

        static void ValidateBusiness(LevelData level, CandidateIntent intent, GenerationContext context, List<ValidationIssue> issues)
        {
            const string stage = "candidate.pcg";
            void Add(string code, string path, string message, object actual, object expected) => issues.Add(LevelValidation.Issue(code, stage, path, message, actual, expected));
            var rules = context.rules;
            if (level.waves.Length < rules.minWaves || level.waves.Length > rules.maxWaves)
                Add("PCG_WAVE_COUNT", "/waves", "候选必须包含 2～5 波。", level.waves.Length, new { min = rules.minWaves, max = rules.maxWaves });
            if (intent.waveCount != 0 && level.waves.Length != intent.waveCount)
                Add("INTENT_WAVE_MISMATCH", "/waves", "候选波数必须等于 Intent 指定波数。", level.waves.Length, intent.waveCount);
            for (int i = 0; i < level.waves.Length; i++)
            {
                var wave = level.waves[i]; string path = "/waves/" + i;
                long count = wave.groups.Sum(g => (long)g.count);
                var bounds = rules.GetCountBounds(i + 1);
                if (count < bounds.minCount || count > bounds.maxCount)
                    Add("WAVE_TOTAL_OUT_OF_RANGE", path + "/groups", $"第 {i + 1} 波合计数量必须为 {bounds.minCount}～{bounds.maxCount}。", count, new { min = bounds.minCount, max = bounds.maxCount });
                float delay = i == 0 ? rules.firstWaveDelaySeconds : rules.subsequentWaveDelaySeconds;
                if (wave.delaySeconds != delay) Add("PCG_DELAY", path + "/delaySeconds", "波次延迟不符合固定计划时间规则。", wave.delaySeconds, delay);
                for (int j = 0; j < wave.groups.Length; j++)
                {
                    var group = wave.groups[j]; var monster = context.monsters.FirstOrDefault(m => m.id == group.monsterId);
                    string gp = path + "/groups/" + j + "/monsterId";
                    if (monster == null && !issues.Any(issue => issue.code == "MONSTER_UNKNOWN" && issue.path == gp))
                        Add("MONSTER_OUTSIDE_CONTEXT", gp, "怪物不在筛选后的上下文目录中。", group.monsterId, context.monsters.Select(m => m.id).ToArray());
                    else
                    {
                        if (monster == null) continue;
                        if (intent.allowedMonsterIds.Length > 0 && !intent.allowedMonsterIds.Contains(group.monsterId))
                            Add("MONSTER_NOT_ALLOWED", gp, "怪物存在，但未获 Intent 允许。", group.monsterId, intent.allowedMonsterIds);
                    }
                }
            }
        }

        // 命令与菜单唯一的副作用入口；目录仅来自程序生成的 ID。
        public static CandidateValidationReport Execute(CandidateValidationRequest request)
        {
            var report = Validate(request);
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Pcg", "ValidationRuns", report.validationId);
            try
            {
                if (Directory.Exists(folder)) throw new IOException("校验记录目录已存在，拒绝覆盖。");
                Directory.CreateDirectory(folder);
                var utf8 = new UTF8Encoding(false);
                File.WriteAllText(Path.Combine(folder, "candidate.json"), request?.candidateJson ?? "", utf8);
                File.WriteAllText(Path.Combine(folder, "intent.json"), request?.intentJson ?? "", utf8);
                File.WriteAllText(Path.Combine(folder, "context.json"), request?.contextJson ?? "", utf8);
                File.WriteAllText(Path.Combine(folder, "report.json"), ReportJson(report), utf8);
            }
            catch (Exception e)
            {
                report.status = "error";
                report.issues.Add(LevelValidation.Issue("ARCHIVE_ERROR", "archive", "", "校验快照保存失败：" + e.Message));
            }
            return report;
        }
    }
}
