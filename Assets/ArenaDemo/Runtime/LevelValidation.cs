using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ArenaDemo
{
    [Serializable]
    public sealed class ValidationIssue
    {
        public string code, stage, severity = "error", path, message;

        // 由 Newtonsoft.Json 序列化这两个属性，保留报告中的数值、数组等 JSON 类型。
        public JToken actual { get; set; }
        public JToken expected { get; set; }
    }

    // 可执行的小型数据契约；不实现通用 JSON Schema。
    public static class LevelValidation
    {
        public static ValidationIssue Issue(string code, string stage, string path, string message, object actual = null, object expected = null)
            => new ValidationIssue { code = code, stage = stage, path = path, message = message,
                actual = actual == null ? JValue.CreateNull() : JToken.FromObject(actual),
                expected = expected == null ? JValue.CreateNull() : JToken.FromObject(expected) };

        public static JObject ReadObject(string json, string stage, List<ValidationIssue> issues)
        {
            try
            {
                var token = JToken.Parse(json ?? "", new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (token is JObject obj) return obj;
                issues.Add(Issue("OBJECT_REQUIRED", stage, "", "输入必须为 JSON 对象。", token.Type.ToString(), "object"));
            }
            catch (JsonException e) { issues.Add(Issue("JSON_INVALID", stage, "", "JSON 语法无效：" + e.Message)); }
            return null;
        }

        public static bool Field(JObject obj, string name, JTokenType type, string path, string stage, List<ValidationIssue> issues)
        {
            var value = obj[name];
            if (value != null && (value.Type == type || type == JTokenType.Float && value.Type == JTokenType.Integer)) return true;
            issues.Add(Issue(value == null ? "FIELD_REQUIRED" : "FIELD_TYPE", stage, path + "/" + name,
                "字段缺失或类型不正确。", value == null ? "missing" : value.Type.ToString(), type.ToString()));
            return false;
        }

        public static bool Int(JObject obj, string name, string path, string stage, List<ValidationIssue> issues, out int value)
        {
            value = 0;
            if (!Field(obj, name, JTokenType.Integer, path, stage, issues)) return false;
            if (int.TryParse(obj[name].ToString(), out value)) return true;
            issues.Add(Issue("INTEGER_RANGE", stage, path + "/" + name, "整数超出 Int32 范围。", obj[name], new { min = int.MinValue, max = int.MaxValue }));
            return false;
        }

        static void KnownFields(JObject obj, string path, string stage, List<ValidationIssue> issues, params string[] names)
        {
            foreach (var property in obj.Properties())
                if (!names.Contains(property.Name)) issues.Add(Issue("FIELD_UNKNOWN", stage,
                    path + "/" + property.Name.Replace("~", "~0").Replace("/", "~1"), "字段不受当前契约支持。", property.Name, names));
        }

        public static List<ValidationIssue> Parse(string json, int expectedLevelId, out LevelData level)
        {
            var issues = new List<ValidationIssue>();
            level = null;
            const string stage = "candidate.structure";
            var root = ReadObject(json, stage, issues);
            if (root == null) return issues;
            KnownFields(root, "", stage, issues, "schemaVersion", "levelId", "waves");
            var data = new LevelData();
            Int(root, "schemaVersion", "", stage, issues, out data.schemaVersion);
            Int(root, "levelId", "", stage, issues, out data.levelId);
            if (Field(root, "waves", JTokenType.Array, "", stage, issues))
            {
                var waves = (JArray)root["waves"];
                data.waves = new LevelWaveData[waves.Count];
                for (int i = 0; i < waves.Count; i++)
                {
                    string p = "/waves/" + i;
                    if (!(waves[i] is JObject wave)) { issues.Add(Issue("OBJECT_REQUIRED", stage, p, "波次必须为对象。", waves[i].Type.ToString(), "object")); continue; }
                    KnownFields(wave, p, stage, issues, "delaySeconds", "groups");
                    var row = data.waves[i] = new LevelWaveData();
                    if (Field(wave, "delaySeconds", JTokenType.Float, p, stage, issues))
                    {
                        bool valid;
                        try { row.delaySeconds = (float)wave["delaySeconds"].Value<double>(); valid = float.IsFinite(row.delaySeconds); }
                        catch (Exception e) when (e is OverflowException || e is InvalidCastException || e is FormatException) { valid = false; }
                        if (!valid)
                            issues.Add(Issue("NUMBER_RANGE", stage, p + "/delaySeconds", "时间必须为有限 Single 数值。", wave["delaySeconds"], "finite float"));
                    }
                    if (!Field(wave, "groups", JTokenType.Array, p, stage, issues)) continue;
                    var groups = (JArray)wave["groups"];
                    row.groups = new LevelGroupData[groups.Count];
                    for (int j = 0; j < groups.Count; j++)
                    {
                        string gp = p + "/groups/" + j;
                        if (!(groups[j] is JObject group)) { issues.Add(Issue("OBJECT_REQUIRED", stage, gp, "组合必须为对象。", groups[j].Type.ToString(), "object")); continue; }
                        KnownFields(group, gp, stage, issues, "monsterId", "count");
                        var g = row.groups[j] = new LevelGroupData();
                        Int(group, "monsterId", gp, stage, issues, out g.monsterId);
                        Int(group, "count", gp, stage, issues, out g.count);
                    }
                }
            }
            // 结构不完整时不使用补零值继续推导业务错误。
            if (issues.Count != 0) return issues;
            level = data;
            issues.AddRange(Validate(data, expectedLevelId));
            return issues;
        }

        public static List<ValidationIssue> Validate(LevelData level, int expectedLevelId)
        {
            var issues = new List<ValidationIssue>();
            const string stage = "candidate.runtime";
            void Add(string code, string path, string message, object actual, object expected) => issues.Add(Issue(code, stage, path, message, actual, expected));
            if (level == null) { Add("LEVEL_REQUIRED", "", "关卡不能为空。", null, "level"); return issues; }
            if (level.schemaVersion != 1) Add("SCHEMA_VERSION", "/schemaVersion", "仅支持 schemaVersion=1。", level.schemaVersion, 1);
            if (expectedLevelId <= 0 || level.levelId != expectedLevelId) Add("LEVEL_ID", "/levelId", "关卡 ID 必须与请求的正整数 ID 一致。", level.levelId, expectedLevelId);
            if (level.waves == null || level.waves.Length == 0) { Add("WAVES_EMPTY", "/waves", "关卡必须包含波次。", 0, ">=1"); return issues; }
            long total = 0;
            double time = 0;
            for (int i = 0; i < level.waves.Length; i++)
            {
                var wave = level.waves[i]; string p = "/waves/" + i;
                if (wave == null) { Add("WAVE_REQUIRED", p, "波次不能为空。", null, "wave"); continue; }
                if (!float.IsFinite(wave.delaySeconds) || wave.delaySeconds < 0) Add("DELAY_RANGE", p + "/delaySeconds", "等待时间必须有限且非负。", wave.delaySeconds.ToString(), ">=0 finite");
                else { time += wave.delaySeconds; if (time > float.MaxValue) Add("TIME_OVERFLOW", p + "/delaySeconds", "累计计划时间超出范围。", time, float.MaxValue); }
                if (wave.groups == null || wave.groups.Length == 0) { Add("GROUPS_EMPTY", p + "/groups", "波次必须包含怪物组合。", 0, ">=1"); continue; }
                for (int j = 0; j < wave.groups.Length; j++)
                {
                    var group = wave.groups[j]; string gp = p + "/groups/" + j;
                    if (group == null) { Add("GROUP_REQUIRED", gp, "组合不能为空。", null, "group"); continue; }
                    if (group.monsterId <= 0) Add("MONSTER_ID_RANGE", gp + "/monsterId", "怪物 ID 必须为正整数。", group.monsterId, ">0");
                    if (group.count <= 0) Add("COUNT_RANGE", gp + "/count", "数量必须为正整数。", group.count, ">0");
                    else total += group.count;
                }
            }
            if (total > int.MaxValue) Add("TOTAL_OVERFLOW", "/waves", "关卡怪物总数超出 Int32 范围。", total, int.MaxValue);
            return issues;
        }

        public static void ThrowIfInvalid(List<ValidationIssue> issues)
        {
            if (issues.Count > 0) throw new ArgumentException(string.Join("\n", issues.Select(i => i.path + " " + i.message)));
        }
    }
}
