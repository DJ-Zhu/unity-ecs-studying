using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArenaDemo
{
    // 运行时转换与编辑器校验共用目录及引用规则，不依赖编辑器或 PCG 限制。
    public static class ArenaContentValidation
    {
        public static List<ValidationIssue> ValidateCatalog(ConfigData.Tables tables)
        {
            var issues = new List<ValidationIssue>();
            if (tables == null) { issues.Add(LevelValidation.Issue("CATALOG_REQUIRED", "catalog", "", "缺少怪物目录。")); return issues; }
            var seen = new HashSet<int>();
            foreach (var m in tables.TbMonster.DataList)
            {
                string path = "/monsters/" + m.Id;
                if (m.Id <= 0 || !seen.Add(m.Id)) issues.Add(LevelValidation.Issue("CATALOG_ID", "catalog", path, "怪物 ID 必须为唯一正整数。", m.Id));
                if (string.IsNullOrWhiteSpace(m.Name)) issues.Add(LevelValidation.Issue("CATALOG_NAME", "catalog", path + "/name", "怪物名称不能为空。"));
                if (!Positive(m.MaxHealth) || !Positive(m.Speed) || !Positive(m.AttackRange) || !Positive(m.VisualScale) ||
                    !float.IsFinite(m.DamagePerSecond) || m.DamagePerSecond < 0)
                    issues.Add(LevelValidation.Issue("CATALOG_STATS", "catalog", path, "怪物生命、速度、攻击距离、显示比例必须有限且为正；伤害有限且非负。"));
                if (!ColorUtility.TryParseHtmlString(m.Color, out _)) issues.Add(LevelValidation.Issue("CATALOG_COLOR", "catalog", path + "/color", "怪物颜色无效。", m.Color, "HTML color"));
            }
            return issues;
        }

        // 调用者先完成 LevelValidation；该函数不基于结构损坏的默认值推导引用错误。
        public static List<ValidationIssue> ValidateReferences(ConfigData.Tables tables, LevelData level, float halfSize)
        {
            var issues = new List<ValidationIssue>();
            if (!Positive(halfSize)) { issues.Add(LevelValidation.Issue("ARENA_SIZE", "candidate.runtime", "", "场地半径必须有效。", halfSize.ToString(), ">0 finite")); return issues; }
            var catalog = tables.TbMonster.DataList.ToDictionary(m => m.Id);
            for (int i = 0; i < level.waves.Length; i++)
                for (int j = 0; j < level.waves[i].groups.Length; j++)
                {
                    int id = level.waves[i].groups[j].monsterId;
                    string path = $"/waves/{i}/groups/{j}/monsterId";
                    if (!catalog.TryGetValue(id, out var m)) issues.Add(LevelValidation.Issue("MONSTER_UNKNOWN", "candidate.runtime", path, "怪物 ID 不存在于当前已导出目录。", id, catalog.Keys.OrderBy(k => k).ToArray()));
                    else if (m.AttackRange >= halfSize) issues.Add(LevelValidation.Issue("MONSTER_ARENA_RANGE", "candidate.runtime", path, "怪物攻击距离必须小于半个场地。", m.AttackRange, new { lessThan = halfSize }));
                }
            return issues;
        }

        static bool Positive(float value) => float.IsFinite(value) && value > 0;
    }
}
