using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace ArenaDemo
{
    // 普通 C# 配置 -> 本局 ECS 数据的边界，只在开局调用。
    public sealed class ArenaContent
    {
        public readonly EnemyDefinition[] Enemies;
        public readonly Wave[] Waves;
        public readonly WaveSpawn[] Spawns;
        public readonly int TotalEnemies;

        ArenaContent(EnemyDefinition[] enemies, Wave[] waves, WaveSpawn[] spawns, int total)
        {
            Enemies = enemies; Waves = waves; Spawns = spawns; TotalEnemies = total;
        }

        public static ArenaContent Load(LevelConfig level)
        {
            level.Validate();
            var tables = new ConfigData.Tables(file => {
                var asset = Resources.Load<TextAsset>("ArenaTables/" + file);
                if (asset == null) throw new InvalidOperationException($"缺少配置 {file}，请运行 DataTables/Generate.cmd。");
                return Luban.SimpleJSON.JSON.Parse(asset.text);
            });
            return FromTables(tables, level.levelId, level.arenaSize * 0.5f);
        }

        // 与文件读取分开，未来 PCG 候选数据可以走同一套校验和转换。
        public static ArenaContent FromTables(ConfigData.Tables tables, int levelId, float halfSize)
        {
            if (tables == null) throw new ArgumentNullException(nameof(tables));
            if (levelId <= 0 || !Positive(halfSize)) throw new ArgumentException("关卡 ID 和场地半径必须有效。");
            // 运行时也检查引用，避免未来直接输入 JSON 时绕过导表校验。
            foreach (var group in tables.TbWaveGroup.DataList)
                if (group.Id <= 0 || group.WaveId_Ref == null || group.MonsterId_Ref == null || group.Count <= 0)
                    throw new ArgumentException($"组合 {group.Id} 的 ID、数量或波次/怪物引用无效。");
                    
            var definitions = new List<EnemyDefinition>();
            var indices = new Dictionary<int, int>();
            foreach (var monster in tables.TbMonster.DataList.OrderBy(m => m.Id))
            {
                if (monster.Id <= 0 || string.IsNullOrWhiteSpace(monster.Name) ||
                    !Positive(monster.MaxHealth) || !Positive(monster.Speed) ||
                    !Positive(monster.AttackRange) || !Positive(monster.VisualScale) ||
                    !float.IsFinite(monster.DamagePerSecond) || monster.DamagePerSecond < 0 ||
                    !ColorUtility.TryParseHtmlString(monster.Color, out var color))
                    throw new ArgumentException($"怪物 {monster.Id} 的名称、属性或颜色无效。");
                indices.Add(monster.Id, definitions.Count);
                definitions.Add(new EnemyDefinition {
                    Id = monster.Id, MaxHealth = monster.MaxHealth,
                    Stats = new EnemyStats { Speed = monster.Speed, DamagePerSecond = monster.DamagePerSecond, AttackRange = monster.AttackRange },
                    Appearance = new EnemyAppearance { Color = new float3(color.r, color.g, color.b), Scale = monster.VisualScale }
                });
            }
            var waves = new List<Wave>();
            var spawns = new List<WaveSpawn>();
            int total = 0;
            foreach (var row in tables.TbWave.DataList.Where(w => w.LevelId == levelId).OrderBy(w => w.Order))
            {
                if (row.Id <= 0 || row.Order != waves.Count + 1 || !float.IsFinite(row.Delay) || row.Delay < 0)
                    throw new ArgumentException($"波次 {row.Id}：顺序必须从 1 连续递增，等待时间必须有限且非负。");
                var wave = new Wave { Delay = row.Delay, FirstSpawn = spawns.Count };
                foreach (var group in tables.TbWaveGroup.DataList.Where(g => g.WaveId == row.Id).OrderBy(g => g.Id))
                {
                    if (group.Count <= 0 || !indices.TryGetValue(group.MonsterId, out int index))
                        throw new ArgumentException($"组合 {group.Id}：数量必须为正，怪物 ID 必须存在。");
                    if (definitions[index].Stats.AttackRange >= halfSize)
                        throw new ArgumentException($"怪物 {group.MonsterId} 攻击距离必须小于半个场地。");
                    spawns.Add(new WaveSpawn { DefinitionIndex = index, Count = group.Count });
                    wave.Count = checked(wave.Count + group.Count);
                    wave.SpawnCount++;
                }
                if (wave.SpawnCount == 0) throw new ArgumentException($"波次 {row.Id} 没有怪物组合。");
                waves.Add(wave);
                total = checked(total + wave.Count);
            }
            if (waves.Count == 0) throw new ArgumentException($"关卡 {levelId} 没有波次。");
            return new ArenaContent(definitions.ToArray(), waves.ToArray(), spawns.ToArray(), total);
        }

        static bool Positive(float value) => float.IsFinite(value) && value > 0;

        public void WriteTo(EntityManager manager, Entity match)
        {
            // Buffer 随对局实体一起创建、销毁，不需要另设全局配置实体。
            var enemies = manager.AddBuffer<EnemyDefinition>(match);
            foreach (var enemy in Enemies) enemies.Add(enemy);
            var waves = manager.AddBuffer<Wave>(match);
            foreach (var wave in Waves) waves.Add(wave);
            var spawns = manager.AddBuffer<WaveSpawn>(match);
            foreach (var spawn in Spawns) spawns.Add(spawn);
        }
    }
}
