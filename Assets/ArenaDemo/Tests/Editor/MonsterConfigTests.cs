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
        static Dictionary<string, JSONNode> ReadJson() => new[] { "tbmonster" }
            .ToDictionary(n => n, n => JSON.Parse(Resources.Load<TextAsset>("ArenaTables/" + n).text));
        static ArenaContent Content(Dictionary<string, JSONNode> json, LevelData level = null) => ArenaContent.FromLevel(new Tables(n => json[n]), level ?? LevelJson.Load(1), 1, 25);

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
                        Assert.That(manager.GetComponentData<EnemyStats>(enemy).Speed, Is.EqualTo(fast ? 4.5f : 2));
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
        public void AdditionalTypeNeedsOnlyDataAndSharesSpawnSystem()
        {
            var json = ReadJson();
            const int testMonsterId = 1999;
            var additional = JSON.Parse(json["tbmonster"][0].ToString());
            additional["id"] = testMonsterId; additional["name"] = "测试重型怪"; additional["max_health"] = 60; additional["speed"] = 1;
            json["tbmonster"].AsArray.Add(additional);
            var levelData = LevelJson.Load(1);
            levelData.waves[0].groups[1].monsterId = testMonsterId;
            var content = Content(json, levelData);
            using var world = new World("Additional monster test");
            var level = ScriptableObject.CreateInstance<LevelConfig>();
            try
            {
                var manager = world.EntityManager;
                ArenaSimulation.CreateMatch(manager, level, 1, content);
                world.SetTime(new TimeData(5, 5)); world.GetOrCreateSystemManaged<WaveSpawnSystem>().Update();
                using var query = manager.CreateEntityQuery(typeof(Enemy), typeof(EnemyType));
                using var entities = query.ToEntityArray(Allocator.Temp);
                var additionalEnemies = entities.Where(e => manager.GetComponentData<EnemyType>(e).Id == testMonsterId).ToArray();
                Assert.That(additionalEnemies.Length, Is.EqualTo(2));
                Assert.That(manager.GetComponentData<Health>(additionalEnemies[0]).Maximum, Is.EqualTo(60));
                Assert.That(manager.GetComponentData<EnemyStats>(additionalEnemies[0]).Speed, Is.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(level); }
        }

        [TestCase("monster_ref")]
        [TestCase("level_id")]
        [TestCase("count")]
        [TestCase("speed")]
        [TestCase("delay")]
        [TestCase("version")]
        [TestCase("empty_wave")]
        [TestCase("color")]
        public void InvalidConfigurationIsRejectedBeforeEntitiesAreCreated(string fault)
        {
            var json = ReadJson();
            var level = LevelJson.Load(1);
            switch (fault)
            {
                case "monster_ref": level.waves[0].groups[0].monsterId = 9999; break;
                case "level_id": level.levelId = 2; break;
                case "count": level.waves[0].groups[0].count = 0; break;
                case "speed": json["tbmonster"][0]["speed"] = -1; break;
                case "delay": level.waves[0].delaySeconds = -1; break;
                case "version": level.schemaVersion = 2; break;
                case "empty_wave": level.waves[0].groups = System.Array.Empty<LevelGroupData>(); break;
                case "color": json["tbmonster"][0]["color"] = "invalid"; break;
            }
            Assert.Throws<ArgumentException>(() => Content(json, level));
        }

        [Test]
        public void SpawnSequenceIsIndependentOfWaitingFramesAndMonsterRowOrder()
        {
            var json = ReadJson();
            var baseline = Content(json);
            var reordered = new JSONArray();
            foreach (var row in json["tbmonster"].Children.Reverse()) reordered.Add(row);
            json["tbmonster"] = reordered;
            var other = Content(json);
            var once = SpawnPositions(baseline, new[] { 20f });
            var frames = SpawnPositions(other, Enumerable.Repeat(0.125f, 160).ToArray());
            Assert.That(frames, Is.EqualTo(once));
            Assert.That(frames.Length, Is.EqualTo(50));
            foreach (var point in frames) Assert.That(math.cmax(math.abs(point.xz)), Is.EqualTo(25));
        }

        [TestCase("8.5")]
        [TestCase("\"8\"")]
        [TestCase("2147483648")]
        [TestCase("null")]
        public void JsonRejectsInvalidIntegerCount(string value)
        {
            string json = Resources.Load<TextAsset>("ArenaLevels/level_1").text;
            Assert.Throws<ArgumentException>(() => LevelJson.Parse(json.Replace("\"count\": 8", "\"count\": " + value), 1));
        }

        [TestCase("null")]
        [TestCase("true")]
        [TestCase("-1")]
        [TestCase("1e100")]
        public void JsonRejectsInvalidDelay(string value)
        {
            string json = Resources.Load<TextAsset>("ArenaLevels/level_1").text;
            Assert.Throws<ArgumentException>(() => LevelJson.Parse(json.Replace("\"delaySeconds\": 5", "\"delaySeconds\": " + value), 1));
        }

        [Test]
        public void JsonRejectsMissingRequiredField()
        {
            string json = Resources.Load<TextAsset>("ArenaLevels/level_1").text;
            Assert.Throws<ArgumentException>(() => LevelJson.Parse(json.Replace("delaySeconds", "missingDelay"), 1));
            Assert.Throws<InvalidOperationException>(() => LevelJson.Load(int.MaxValue));
        }

        [Test]
        public void MemoryCandidateRejectsOverflowAndNonFiniteDelay()
        {
            var candidate = LevelJson.Load(1);
            candidate.waves[0].groups[0].count = int.MaxValue;
            Assert.Throws<ArgumentException>(() => Content(ReadJson(), candidate));
            candidate = LevelJson.Load(1);
            candidate.waves[0].delaySeconds = float.NaN;
            Assert.Throws<ArgumentException>(() => Content(ReadJson(), candidate));
        }

        [Test]
        public void GroupArrayOrderIsPreservedAndRuntimeDoesNotImposePcgWaveBounds()
        {
            var candidate = LevelJson.Load(1);
            candidate.waves = new[] { candidate.waves[0] };
            System.Array.Reverse(candidate.waves[0].groups);
            var content = Content(ReadJson(), candidate);
            Assert.That(content.Waves.Length, Is.EqualTo(1));
            Assert.That(content.Enemies[content.Spawns[0].DefinitionIndex].Id, Is.EqualTo(1002));
            Assert.That(content.Spawns[0].Count, Is.EqualTo(2));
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
