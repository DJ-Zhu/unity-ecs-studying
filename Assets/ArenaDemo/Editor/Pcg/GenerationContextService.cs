using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    public static class GenerationContextService
    {
        public static GenerationContext Build(GenerationContextRequest request = null)
        {
            request ??= new GenerationContextRequest();
            // 复制并规范化输入，返回结果不引用窗口里仍可能被编辑的参数对象。
            var input = new GenerationContextRequest {
                levelConfigPath = (request.levelConfigPath ?? "").Trim().Replace('\\', '/'),
                monsterNameContains = (request.monsterNameContains ?? "").Trim()
            };
            if (!input.levelConfigPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                input.levelConfigPath.Split('/').Any(part => part == ".."))
                throw new ArgumentException("关卡配置路径必须位于项目的 Assets 目录内。");
            var level = AssetDatabase.LoadAssetAtPath<LevelConfig>(input.levelConfigPath);
            if (level == null) throw new ArgumentException("找不到 LevelConfig：" + input.levelConfigPath);
            level.Validate();

            var tables = ArenaContent.LoadTables();
            LevelValidation.ThrowIfInvalid(ArenaContentValidation.ValidateCatalog(tables));
            var monsters = tables.TbMonster.DataList
                .Where(m => m.Name.IndexOf(input.monsterNameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.Id)
                .Select(m => new MonsterContext {
                    id = m.Id, name = m.Name, maxHealth = m.MaxHealth, speed = m.Speed,
                    damagePerSecond = m.DamagePerSecond, attackRange = m.AttackRange
                }).ToArray();
            var rules = new WaveGenerationRules();
            var result = new GenerationContext {
                request = input,
                gameplay = new GameplayContext {
                    levelId = level.levelId, arenaSize = level.arenaSize, seed = level.seed,
                    baseHealth = level.baseHealth, circleRadius = level.circleRadius,
                    circleDamagePerSecond = level.circleDamagePerSecond
                },
                monsters = monsters, rules = rules,
                waveCountBounds = Enumerable.Range(1, rules.maxWaves).Select(rules.GetCountBounds).ToArray(),
                warnings = monsters.Length == 0 ? new[] { "没有匹配的怪物，请调整筛选后再生成关卡。" } : Array.Empty<string>()
            };
            // 指纹只标识这份返回内容；它不替代以后运行记录中的 Git 版本和输入快照。
            result.contentHash = ComputeHash(result);
            return result;
        }

        public static string ComputeHash(GenerationContext context)
        {
            // 副本置空，保持原有 JsonUtility 指纹口径且不修改调用者输入。
            var copy = JsonUtility.FromJson<GenerationContext>(JsonUtility.ToJson(context));
            copy.contentHash = null;
            return PcgFingerprint.Hash(JsonUtility.ToJson(copy));
        }
    }
}
