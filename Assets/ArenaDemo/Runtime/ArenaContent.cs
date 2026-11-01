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
            return FromLevel(LoadTables(), LevelJson.Load(level.levelId), level.levelId, level.arenaSize * 0.5f);
        }

        // 开局和编辑器工具共用已导出的配置，避免各自读取不同的数据源。
        public static ConfigData.Tables LoadTables()
        {
            return new ConfigData.Tables(file => {
                var asset = Resources.Load<TextAsset>("ArenaTables/" + file);
                if (asset == null) throw new InvalidOperationException($"缺少配置 {file}，请运行 DataTables/Generate.cmd。");
                return Luban.SimpleJSON.JSON.Parse(asset.text);
            });
        }

        // 与文件读取分开，未来 PCG 候选数据可以走同一套校验和转换。
        public static ArenaContent FromLevel(ConfigData.Tables tables, LevelData level, int expectedLevelId, float halfSize)
        {
            if (tables == null) throw new ArgumentNullException(nameof(tables));
            LevelJson.Validate(level, expectedLevelId);
            LevelValidation.ThrowIfInvalid(ArenaContentValidation.ValidateCatalog(tables));
            LevelValidation.ThrowIfInvalid(ArenaContentValidation.ValidateReferences(tables, level, halfSize));
            var definitions = new List<EnemyDefinition>();
            var indices = new Dictionary<int, int>();
            foreach (var monster in tables.TbMonster.DataList.OrderBy(m => m.Id))
            {
                ColorUtility.TryParseHtmlString(monster.Color, out var color);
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
            foreach (var row in level.waves)
            {
                var wave = new Wave { Delay = row.delaySeconds, FirstSpawn = spawns.Count };
                foreach (var group in row.groups)
                {
                    int index = indices[group.monsterId];
                    spawns.Add(new WaveSpawn { DefinitionIndex = index, Count = group.count });
                    wave.Count = checked(wave.Count + group.count);
                    wave.SpawnCount++;
                }
                waves.Add(wave);
                total = checked(total + wave.Count);
            }
            return new ArenaContent(definitions.ToArray(), waves.ToArray(), spawns.ToArray(), total);
        }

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
