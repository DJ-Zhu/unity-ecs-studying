using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ArenaDemo.Editor.Pcg
{
    // 两种固定数据行；文字偏好只给生成者阅读，不参与验收。
    public static class IntentValidation
    {
        static void Add(List<ValidationIssue> issues, string code, string path, string message, object actual = null, object expected = null)
            => issues.Add(LevelValidation.Issue(code, "intent", path, message, actual, expected));

        static void Known(JObject obj, string path, List<ValidationIssue> issues, params string[] names)
        {
            foreach (var p in obj.Properties())
                if (!names.Contains(p.Name)) Add(issues, "INTENT_UNKNOWN_FIELD", path + "/" + p.Name.Replace("~", "~0").Replace("/", "~1"), "Intent 包含未知字段。", p.Name);
        }

        public static CandidateIntent Read(string json, GenerationContext context, List<ValidationIssue> issues)
        {
            int start = issues.Count;
            var root = LevelValidation.ReadObject(json, "intent", issues);
            if (root == null) return null;
            var intent = new CandidateIntent();
            LevelValidation.Int(root, "schemaVersion", "", "intent", issues, out intent.schemaVersion);
            LevelValidation.Int(root, "levelId", "", "intent", issues, out intent.levelId);
            LevelValidation.Int(root, "waveCount", "", "intent", issues, out intent.waveCount);
            if (intent.schemaVersion == 2)
            {
                Known(root, "", issues, "schemaVersion", "levelId", "waveCount", "allowedMonsterIds", "preferences", "monsterWaveConstraints", "monsterCountIncreases");
                if (LevelValidation.Field(root, "preferences", JTokenType.String, "", "intent", issues)) intent.preferences = root["preferences"].Value<string>();
                intent.monsterWaveConstraints = ReadRows(root, "monsterWaveConstraints", issues, (row, path) => {
                    var c = new MonsterWaveConstraint();
                    Known(row, path, issues, "waveIndex", "monsterId", "minCount", "maxCount", "maxShare");
                    LevelValidation.Int(row, "waveIndex", path, "intent", issues, out c.waveIndex);
                    LevelValidation.Int(row, "monsterId", path, "intent", issues, out c.monsterId);
                    LevelValidation.Int(row, "minCount", path, "intent", issues, out c.minCount);
                    LevelValidation.Int(row, "maxCount", path, "intent", issues, out c.maxCount);
                    if (LevelValidation.Field(row, "maxShare", JTokenType.Float, path, "intent", issues))
                    {
                        c.maxShare = row["maxShare"].Value<double>();
                        if (double.IsNaN(c.maxShare) || double.IsInfinity(c.maxShare)) Add(issues, "INTENT_SHARE_RANGE", path + "/maxShare", "比例必须为有限的 0～1 数值。");
                    }
                    return c;
                });
                intent.monsterCountIncreases = ReadRows(root, "monsterCountIncreases", issues, (row, path) => {
                    var c = new MonsterCountIncrease();
                    Known(row, path, issues, "monsterId", "fromWave", "toWave");
                    LevelValidation.Int(row, "monsterId", path, "intent", issues, out c.monsterId);
                    LevelValidation.Int(row, "fromWave", path, "intent", issues, out c.fromWave);
                    LevelValidation.Int(row, "toWave", path, "intent", issues, out c.toWave);
                    return c;
                });
            }
            else
            {
                Known(root, "", issues, "schemaVersion", "levelId", "waveCount", "allowedMonsterIds");
                if (intent.schemaVersion != 1) Add(issues, "INTENT_VERSION", "/schemaVersion", "仅支持 Intent schemaVersion=1 或 2。", intent.schemaVersion);
            }
            if (LevelValidation.Field(root, "allowedMonsterIds", JTokenType.Array, "", "intent", issues))
            {
                var ids = new List<int>();
                var allowed = (JArray)root["allowedMonsterIds"];
                for (int index = 0; index < allowed.Count; index++)
                {
                    var token = allowed[index];
                    string path = "/allowedMonsterIds/" + index;
                    if (token.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out int id)) { Add(issues, "INTENT_MONSTER_TYPE", path, "怪物 ID 必须为 Int32 整数。"); continue; }
                    if (!context.monsters.Any(m => m.id == id)) Add(issues, "INTENT_MONSTER_UNKNOWN", path, "允许列表必须是上下文目录的子集。", id);
                    if (ids.Contains(id)) Add(issues, "INTENT_MONSTER_DUPLICATE", path, "允许列表不能重复。", id);
                    ids.Add(id);
                }
                intent.allowedMonsterIds = ids.ToArray();
            }
            // 结构不完整时不再使用默认值推断业务问题。
            if (issues.Count != start) return null;
            if (intent.levelId != context.gameplay.levelId) Add(issues, "INTENT_LEVEL_ID", "/levelId", "Intent 必须使用上下文参考关卡 ID。", intent.levelId, context.gameplay.levelId);
            if (intent.waveCount != 0 && (intent.waveCount < context.rules.minWaves || intent.waveCount > context.rules.maxWaves))
                Add(issues, "INTENT_WAVE_COUNT", "/waveCount", "waveCount 必须为 0 或规则范围内的指定波数。", intent.waveCount);
            bool hasRows = intent.monsterWaveConstraints.Length + intent.monsterCountIncreases.Length > 0;
            if (hasRows && intent.waveCount == 0) Add(issues, "INTENT_WAVE_COUNT_REQUIRED", "/waveCount", "按波约束要求明确指定波数。");
            if (issues.Count != start) return intent;
            bool Wave(int index, string path)
            {
                if (index >= 1 && index <= intent.waveCount) return true;
                Add(issues, "INTENT_WAVE_INDEX", path, "波索引必须在 1～waveCount 内。", index, intent.waveCount); return false;
            }
            void Monster(int id, string path)
            {
                if (!context.monsters.Any(m => m.id == id)) Add(issues, "INTENT_MONSTER_UNKNOWN", path, "怪物必须在当前上下文目录中。", id);
                else if (intent.allowedMonsterIds.Length > 0 && !intent.allowedMonsterIds.Contains(id)) Add(issues, "INTENT_MONSTER_NOT_ALLOWED", path, "约束怪物必须获得允许列表许可。", id);
            }
            var keys = new HashSet<string>();
            for (int i = 0; i < intent.monsterWaveConstraints.Length; i++)
            {
                var c = intent.monsterWaveConstraints[i]; string path = "/monsterWaveConstraints/" + i;
                bool wave = Wave(c.waveIndex, path + "/waveIndex"); Monster(c.monsterId, path + "/monsterId");
                if (!keys.Add(c.waveIndex + ":" + c.monsterId)) Add(issues, "INTENT_CONSTRAINT_DUPLICATE", path, "同一波同一怪物只能有一行约束。");
                if (c.minCount < 0 || c.maxCount < -1 || c.maxCount != -1 && c.maxCount < c.minCount) Add(issues, "INTENT_COUNT_RANGE", path, "minCount 必须非负；maxCount 为 -1 或不小于 minCount。");
                if (c.maxShare < 0 || c.maxShare > 1) Add(issues, "INTENT_SHARE_RANGE", path + "/maxShare", "比例必须为 0～1。");
                if (wave && (c.minCount > context.rules.GetCountBounds(c.waveIndex).maxCount * c.maxShare + 1e-9)) Add(issues, "INTENT_CONSTRAINT_IMPOSSIBLE", path, "最低数量超过该波数量或比例允许的最大值。");
            }
            keys.Clear();
            for (int i = 0; i < intent.monsterCountIncreases.Length; i++)
            {
                var c = intent.monsterCountIncreases[i]; string path = "/monsterCountIncreases/" + i;
                Wave(c.fromWave, path + "/fromWave"); Wave(c.toWave, path + "/toWave"); Monster(c.monsterId, path + "/monsterId");
                if (c.toWave <= c.fromWave) Add(issues, "INTENT_INCREASE_ORDER", path, "toWave 必须大于 fromWave。");
                if (!keys.Add(c.monsterId + ":" + c.fromWave + ":" + c.toWave)) Add(issues, "INTENT_INCREASE_DUPLICATE", path, "数量递增行不能重复。");
            }
            if (issues.Count != start) return intent;
            // 仅检查局部明显矛盾，不做完整约束求解。
            foreach (var group in intent.monsterWaveConstraints.Where(c => c.waveIndex >= 1 && c.waveIndex <= intent.waveCount).GroupBy(c => c.waveIndex))
            {
                var bounds = context.rules.GetCountBounds(group.Key);
                if (group.Sum(c => (long)c.minCount) > bounds.maxCount) Add(issues, "INTENT_CONSTRAINT_IMPOSSIBLE", "/monsterWaveConstraints", "该波最低数量之和超过总量上限。", group.Key);
                var permitted = context.monsters.Where(m => intent.allowedMonsterIds.Length == 0 || intent.allowedMonsterIds.Contains(m.id)).ToArray();
                if (permitted.All(m => group.Any(c => c.monsterId == m.id)) && group.Sum(c => c.maxShare) < 1 - 1e-9)
                    Add(issues, "INTENT_CONSTRAINT_IMPOSSIBLE", "/monsterWaveConstraints", "该波全部允许怪物的比例上限之和不足 100%。", group.Key);
                long capacity = permitted.Sum(m => { var c = group.FirstOrDefault(x => x.monsterId == m.id); return c == null ? bounds.maxCount : (long)Math.Min(c.maxCount < 0 ? bounds.maxCount : c.maxCount, Math.Floor(bounds.maxCount * c.maxShare + 1e-9)); });
                if (capacity < bounds.minCount) Add(issues, "INTENT_CONSTRAINT_IMPOSSIBLE", "/monsterWaveConstraints", "该波所有允许怪物的数量上限不足以满足总量下限。", group.Key);
            }
            foreach (var c in intent.monsterCountIncreases.Where(c => c.fromWave >= 1 && c.toWave <= intent.waveCount && c.toWave > c.fromWave))
            {
                var source = intent.monsterWaveConstraints.FirstOrDefault(x => x.waveIndex == c.fromWave && x.monsterId == c.monsterId);
                var target = intent.monsterWaveConstraints.FirstOrDefault(x => x.waveIndex == c.toWave && x.monsterId == c.monsterId);
                double cap = context.rules.GetCountBounds(c.toWave).maxCount;
                if (target != null) cap = Math.Min(target.maxCount < 0 ? cap : target.maxCount, Math.Floor(cap * target.maxShare + 1e-9));
                if (cap <= (source?.minCount ?? 0)) Add(issues, "INTENT_CONSTRAINT_IMPOSSIBLE", "/monsterCountIncreases", "目标波的数量上限无法严格超过来源波最低数量。");
            }
            return intent;
        }

        static T[] ReadRows<T>(JObject root, string name, List<ValidationIssue> issues, Func<JObject, string, T> read)
        {
            if (!LevelValidation.Field(root, name, JTokenType.Array, "", "intent", issues)) return Array.Empty<T>();
            var rows = new List<T>(); var array = (JArray)root[name];
            for (int i = 0; i < array.Count; i++)
            {
                string path = "/" + name + "/" + i;
                if (!(array[i] is JObject row)) { Add(issues, "INTENT_ROW_TYPE", path, "约束行必须为对象。"); continue; }
                rows.Add(read(row, path));
            }
            return rows.ToArray();
        }

        public static void ValidateCandidate(LevelData level, CandidateIntent intent, List<ValidationIssue> issues)
        {
            long Count(int wave, int id) => wave > level.waves.Length ? 0 : level.waves[wave - 1].groups.Where(g => g.monsterId == id).Sum(g => (long)g.count);
            for (int i = 0; i < intent.monsterWaveConstraints.Length; i++)
            {
                var c = intent.monsterWaveConstraints[i]; long count = Count(c.waveIndex, c.monsterId);
                long total = c.waveIndex > level.waves.Length ? 0 : level.waves[c.waveIndex - 1].groups.Sum(g => (long)g.count);
                string path = "/waves/" + (c.waveIndex - 1) + "/groups";
                if (count < c.minCount || c.maxCount >= 0 && count > c.maxCount) issues.Add(LevelValidation.Issue("INTENT_MONSTER_COUNT", "candidate.pcg", path, "怪物合计数量不符合 Intent。", count, new { c.monsterId, c.minCount, c.maxCount }));
                if (count > total * c.maxShare + 1e-9) issues.Add(LevelValidation.Issue("INTENT_MONSTER_SHARE", "candidate.pcg", path, "怪物占该波总数的比例超过 Intent 上限。", new { count, total }, c.maxShare));
            }
            foreach (var c in intent.monsterCountIncreases)
                if (Count(c.toWave, c.monsterId) <= Count(c.fromWave, c.monsterId)) issues.Add(LevelValidation.Issue("INTENT_MONSTER_INCREASE", "candidate.pcg", "/waves/" + (c.toWave - 1) + "/groups", "目标波怪物合计数量必须严格大于来源波。", Count(c.toWave, c.monsterId), new { greaterThan = Count(c.fromWave, c.monsterId), c.monsterId, c.fromWave }));
        }
    }
}
