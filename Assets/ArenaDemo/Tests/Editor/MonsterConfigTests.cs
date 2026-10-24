using System;
using System.Collections.Generic;
using System.Linq;
using ArenaDemo.ConfigData;
using Luban.SimpleJSON;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace ArenaDemo.Tests
{
    public sealed class MonsterConfigTests
    {
        static Dictionary<string, JSONNode> ReadJson() => new[] { "tbmonster", "tbwave", "tbwavegroup" }
            .ToDictionary(n => n, n => JSON.Parse(Resources.Load<TextAsset>("ArenaTables/" + n).text));
        static ArenaContent Content(Dictionary<string, JSONNode> json) => ArenaContent.FromTables(new Tables(n => json[n]), 1, 25);

        [Test]
        public void MixedWavesCopyDifferentStatsAndDoNotModifyDefinitions()
        {
            using var world = new World("Mixed monster config test");
            var level = ScriptableObject.CreateInstance<LevelConfig>();
            try
            {
                var manager = world.EntityManager;
                var match = ArenaSimulation.CreateMatch(manager, level, level.seed);
                var spawn = world.GetOrCreateSystemManaged<WaveSpawnSystem>();
                world.SetTime(new TimeData(5, 5)); spawn.Update();
                using var query = manager.CreateEntityQuery(typeof(Enemy), typeof(EnemyType));
                using (var enemies = query.ToEntityArray(Allocator.Temp))
                {
                    Assert.That(enemies.Count(e => manager.GetComponentData<EnemyType>(e).Id == 1001), Is.EqualTo(8));
                    Assert.That(enemies.Count(e => manager.GetComponentData<EnemyType>(e).Id == 1002), Is.EqualTo(2));
                    foreach (var enemy in enemies)
                    {
                        bool fast = manager.GetComponentData<EnemyType>(enemy).Id == 1002;
                        Assert.That(manager.GetComponentData<Health>(enemy).Current, Is.EqualTo(fast ? 18 : 24));
                        Assert.That(manager.GetComponentData<EnemyStats>(enemy).Speed, Is.EqualTo(fast ? 3.5f : 2));
                        Assert.That(manager.GetComponentData<EnemyAppearance>(enemy).Scale, Is.EqualTo(fast ? 0.8f : 1));
                    }
                    var hurt = manager.GetComponentData<Health>(enemies[0]); hurt.Current = 1;
                    manager.SetComponentData(enemies[0], hurt);
                }
                Assert.That(manager.GetBuffer<EnemyDefinition>(match)[0].MaxHealth, Is.EqualTo(24));
                world.SetTime(new TimeData(20, 15)); spawn.Update();
                using var types = query.ToComponentDataArray<EnemyType>(Allocator.Temp);
                Assert.That(types.Count(t => t.Id == 1001), Is.EqualTo(38));
                Assert.That(types.Count(t => t.Id == 1002), Is.EqualTo(12));
            }
            finally { UnityEngine.Object.DestroyImmediate(level); }
        }

        [Test]
        public void ThirdTypeNeedsOnlyDataAndSharesSpawnSystem()
        {
            var json = ReadJson();
            var third = JSON.Parse(json["tbmonster"][0].ToString());
            third["id"] = 1003; third["name"] = "测试重型怪"; third["max_health"] = 60; third["speed"] = 1;
            json["tbmonster"].AsArray.Add(third);
            json["tbwavegroup"][1]["monster_id"] = 1003;
            var content = Content(json);
            using var world = new World("Third monster test");
            var level = ScriptableObject.CreateInstance<LevelConfig>();
            try
            {
                var manager = world.EntityManager;
                ArenaSimulation.CreateMatch(manager, level, 1, content);
                world.SetTime(new TimeData(5, 5)); world.GetOrCreateSystemManaged<WaveSpawnSystem>().Update();
                using var query = manager.CreateEntityQuery(typeof(Enemy), typeof(EnemyType));
                using var entities = query.ToEntityArray(Allocator.Temp);
                var thirdEntities = entities.Where(e => manager.GetComponentData<EnemyType>(e).Id == 1003).ToArray();
                Assert.That(thirdEntities.Length, Is.EqualTo(2));
                Assert.That(manager.GetComponentData<Health>(thirdEntities[0]).Maximum, Is.EqualTo(60));
                Assert.That(manager.GetComponentData<EnemyStats>(thirdEntities[0]).Speed, Is.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(level); }
        }

        [TestCase("monster_ref")]
        [TestCase("wave_ref")]
        [TestCase("count")]
        [TestCase("speed")]
        [TestCase("delay")]
        [TestCase("order")]
        [TestCase("empty_wave")]
        [TestCase("color")]
        public void InvalidConfigurationIsRejectedBeforeEntitiesAreCreated(string fault)
        {
            var json = ReadJson();
            switch (fault)
            {
                case "monster_ref": json["tbwavegroup"][0]["monster_id"] = 9999; break;
                case "wave_ref": json["tbwavegroup"][0]["wave_id"] = 9999; break;
                case "count": json["tbwavegroup"][0]["count"] = 0; break;
                case "speed": json["tbmonster"][0]["speed"] = -1; break;
                case "delay": json["tbwave"][0]["delay"] = -1; break;
                case "order": json["tbwave"][1]["order"] = 1; break;
                case "empty_wave": foreach (var item in json["tbwavegroup"].Children) item["wave_id"] = 102; break;
                case "color": json["tbmonster"][0]["color"] = "invalid"; break;
            }
            Assert.Throws<ArgumentException>(() => Content(json));
        }

        [Test]
        public void SpawnSequenceIsIndependentOfWaitingFramesAndInputRowOrder()
        {
            var json = ReadJson();
            var baseline = Content(json);
            var reordered = new JSONArray();
            foreach (var row in json["tbwavegroup"].Children.Reverse()) reordered.Add(row);
            json["tbwavegroup"] = reordered;
            var other = Content(json);
            var once = SpawnPositions(baseline, new[] { 20f });
            var frames = SpawnPositions(other, Enumerable.Repeat(0.125f, 160).ToArray());
            Assert.That(frames, Is.EqualTo(once));
            Assert.That(frames.Length, Is.EqualTo(50));
            foreach (var point in frames) Assert.That(math.cmax(math.abs(point.xz)), Is.EqualTo(25));
        }

        static float3[] SpawnPositions(ArenaContent content, float[] steps)
        {
            using var world = new World("Deterministic spawn test");
            var level = ScriptableObject.CreateInstance<LevelConfig>();
            try
            {
                ArenaSimulation.CreateMatch(world.EntityManager, level, 20260918, content);
                var spawn = world.GetOrCreateSystemManaged<WaveSpawnSystem>();
                double time = 0;
                foreach (float dt in steps) { time += dt; world.SetTime(new TimeData(time, dt)); spawn.Update(); }
                using var query = world.EntityManager.CreateEntityQuery(typeof(Enemy), typeof(LocalTransform));
                using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
                return transforms.Select(t => t.Position).ToArray();
            }
            finally { UnityEngine.Object.DestroyImmediate(level); }
        }
    }
}
