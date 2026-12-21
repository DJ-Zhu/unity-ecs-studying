using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace ArenaDemo.Tests
{
    public sealed class ArenaSimulationTests
    {
        World world;
        EntityManager manager;
        ArenaSimulationGroup group;
        LevelConfig config;
        Entity match;
        double elapsed;
        GameState State => manager.GetComponentData<GameState>(match);
        int Count { get { using var q = manager.CreateEntityQuery(typeof(Enemy)); return q.CalculateEntityCount(); } }
        Entity Home { get { using var q = manager.CreateEntityQuery(typeof(PlayerBase)); return q.GetSingletonEntity(); } }

        [SetUp]
        public void SetUp()
        {
            world = new World("Arena isolated rules test");
            manager = world.EntityManager;
            group = ArenaSimulation.AddSystemsToTestWorld(world);
            config = ScriptableObject.CreateInstance<LevelConfig>();
            match = ArenaSimulation.CreateMatch(manager, config, config.seed);
        }

        [TearDown]
        public void TearDown() { world.Dispose(); Object.DestroyImmediate(config); }

        void Step(float dt)
        {
            elapsed += dt;
            world.SetTime(new TimeData(elapsed, dt));
            group.Update();
        }

        Entity EnemyAt(float x, float z, float hp = 24, float damage = 3)
        {
            var e = manager.CreateEntity(typeof(ArenaOwned), typeof(Enemy), typeof(Health), typeof(EnemyStats), typeof(LocalTransform));
            manager.SetComponentData(e, new Health { Current = hp, Maximum = hp });
            manager.SetComponentData(e, new EnemyStats { Speed = 0, DamagePerSecond = damage, AttackRange = 2.2f });
            manager.SetComponentData(e, LocalTransform.FromPosition(new float3(x, 0.6f, z)));
            return e;
        }

        void Circle(bool active, float x = 0, float z = 0)
        {
            var circle = manager.GetComponentData<PlayerCircle>(match);
            circle.Active = active;
            circle.Center = new float2(x, z);
            manager.SetComponentData(match, circle);
        }

        Entity SpawnSummoner(float x)
        {
            var level = new LevelData
            {
                schemaVersion = 1,
                levelId = config.levelId,
                waves = new[]
                {
                    new LevelWaveData
                    {
                        delaySeconds = 1,
                        groups = new[] { new LevelGroupData { monsterId = 1003, count = 1 } }
                    }
                }
            };
            var content = ArenaContent.FromLevel(ArenaContent.LoadTables(), level, config.levelId, config.arenaSize * 0.5f);
            ArenaSimulation.Clear(manager);
            match = ArenaSimulation.CreateMatch(manager, config, config.seed, content);
            elapsed = 1;
            world.SetTime(new TimeData(elapsed, 1));
            world.GetExistingSystemManaged<WaveSpawnSystem>().Update();
            using var enemies = manager.CreateEntityQuery(typeof(Enemy));
            var summoner = enemies.GetSingletonEntity();
            Assert.That(manager.GetComponentData<EnemyType>(summoner).Id, Is.EqualTo(1003));
            var transform = manager.GetComponentData<LocalTransform>(summoner);
            transform.Position = new float3(x, transform.Position.y, 0);
            manager.SetComponentData(summoner, transform);
            return summoner;
        }

        [Test]
        public void SummonerStopsMovingWhileCastingAndSpawnsTwoNormalEnemies()
        {
            var summoner = SpawnSummoner(8);
            using var summons = manager.CreateEntityQuery(typeof(Summoned));
            Assert.That(manager.GetComponentData<SummonState>(summoner).CooldownRemaining, Is.EqualTo(3).Within(0.0001));
            Step(2.75f);
            Assert.That(manager.GetComponentData<SummonState>(summoner).Phase, Is.EqualTo(SummonPhase.Moving));
            Assert.That(manager.GetComponentData<LocalTransform>(summoner).Position.x, Is.LessThan(8));
            Step(0.25f);
            Assert.That(manager.GetComponentData<SummonState>(summoner).Phase, Is.EqualTo(SummonPhase.Casting));
            var castingPosition = manager.GetComponentData<LocalTransform>(summoner).Position;

            var castElapsed = manager.GetComponentData<SummonState>(summoner).CastElapsed;
            Step(1.25f - castElapsed);
            Assert.That(manager.GetComponentData<SummonState>(summoner).Phase, Is.EqualTo(SummonPhase.Casting));
            Assert.That(manager.GetComponentData<LocalTransform>(summoner).Position, Is.EqualTo(castingPosition));
            Assert.That(summons.CalculateEntityCount(), Is.Zero);

            Step(0.25f);
            using var summonedEnemies = summons.ToEntityArray(Allocator.Temp);
            Assert.That(summonedEnemies.Length, Is.EqualTo(2));
            foreach (var summoned in summonedEnemies)
            {
                Assert.That(manager.GetComponentData<EnemyType>(summoned).Id, Is.EqualTo(1001));
                Assert.That(manager.HasComponent<SummonState>(summoned), Is.False);
            }
            Assert.That(manager.GetComponentData<SummonState>(summoner).CooldownRemaining, Is.EqualTo(10).Within(0.0001));
            Assert.That(State.NextWave, Is.EqualTo(1));
            Assert.That(State.Spawned, Is.EqualTo(1)); // 技能额外生成的两只不计入计划波次。
            Step(0.25f);
            Assert.That(summons.CalculateEntityCount(), Is.EqualTo(2));
        }

        [Test]
        public void ContinuousCoverageInterruptsSummonAndFreezesCooldownDuringStun()
        {
            var summoner = SpawnSummoner(2);
            Step(2.75f);
            Assert.That(manager.GetComponentData<SummonState>(summoner).Phase, Is.EqualTo(SummonPhase.Attacking));
            var baseHealth = manager.GetComponentData<Health>(Home).Current;
            Assert.That(baseHealth, Is.LessThan(config.baseHealth));
            Step(0.25f);
            Assert.That(manager.GetComponentData<SummonState>(summoner).Phase, Is.EqualTo(SummonPhase.Casting));

            Circle(true, 2);
            Step(0.25f);
            Assert.That(manager.GetComponentData<SummonState>(summoner).CoveredElapsed, Is.EqualTo(0.25f).Within(0.0001));
            Circle(false);
            Step(0.9375f); // 留到读条最后一帧同时满足打断阈值，验证打断优先。
            Assert.That(manager.GetComponentData<SummonState>(summoner).CoveredElapsed, Is.Zero);
            Circle(true, 2);
            Step(0.25f);
            Assert.That(manager.GetComponentData<SummonState>(summoner).Phase, Is.EqualTo(SummonPhase.Casting));
            Step(0.0625f);
            Circle(false);

            var stun = manager.GetComponentData<SummonState>(summoner);
            Assert.That(stun.Phase, Is.EqualTo(SummonPhase.Stunned));
            Assert.That(stun.StunRemaining, Is.EqualTo(4).Within(0.0001));
            Assert.That(stun.CooldownRemaining, Is.EqualTo(10).Within(0.0001));
            Assert.That(stun.SpawnPending, Is.False);
            Step(3.75f);
            var stillStunned = manager.GetComponentData<SummonState>(summoner);
            Assert.That(stillStunned.Phase, Is.EqualTo(SummonPhase.Stunned));
            Assert.That(stillStunned.CooldownRemaining, Is.EqualTo(10).Within(0.0001));
            Assert.That(manager.GetComponentData<Health>(Home).Current, Is.EqualTo(baseHealth));
            Step(0.25f);
            Assert.That(manager.GetComponentData<SummonState>(summoner).Phase, Is.Not.EqualTo(SummonPhase.Stunned));
            Assert.That(manager.GetComponentData<SummonState>(summoner).CooldownRemaining, Is.EqualTo(10));
            Step(0.25f);
            Assert.That(manager.GetComponentData<SummonState>(summoner).Phase, Is.EqualTo(SummonPhase.Attacking));
            Assert.That(manager.GetComponentData<SummonState>(summoner).CooldownRemaining, Is.EqualTo(9.75f));
            using var summons = manager.CreateEntityQuery(typeof(Summoned));
            Assert.That(summons.CalculateEntityCount(), Is.Zero);
        }

        [Test]
        public void WavesSpawnAtFiveAndTwentyEvenWithFirstWaveAlive()
        {
            Step(4.99f); Assert.That(Count, Is.Zero);
            Step(0.01f); Assert.That(Count, Is.EqualTo(10));
            Assert.That(State.NextWave, Is.EqualTo(1));
            Assert.That(State.NextSpawnTime, Is.EqualTo(20));
            for (int i = 0; i < 149; i++) Step(0.1f);
            Step(0.09f); Assert.That(Count, Is.EqualTo(10));
            Step(0.01f); Assert.That(Count, Is.EqualTo(50));
            Assert.That(State.Spawned, Is.EqualTo(50));
        }

        [Test]
        public void SpawnedPositionsAreOnEdgesAndRepeatWithSeed()
        {
            world.SetTime(new TimeData(5, 5));
            world.GetExistingSystemManaged<WaveSpawnSystem>().Update();
            world.SetTime(new TimeData(20, 15));
            world.GetExistingSystemManaged<WaveSpawnSystem>().Update();
            using var q = manager.CreateEntityQuery(typeof(Enemy), typeof(LocalTransform));
            using var first = q.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            Assert.That(first.Length, Is.EqualTo(50));
            foreach (var t in first)
            {
                Assert.That(math.cmax(math.abs(t.Position.xz)), Is.EqualTo(25).Within(0.0001));
            }
            ArenaSimulation.Clear(manager);
            match = ArenaSimulation.CreateMatch(manager, config, config.seed);
            world.SetTime(new TimeData(5, 5));
            world.GetExistingSystemManaged<WaveSpawnSystem>().Update();
            world.SetTime(new TimeData(20, 15));
            world.GetExistingSystemManaged<WaveSpawnSystem>().Update();
            using var second = q.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            for (int i = 0; i < first.Length; i++) Assert.That(second[i].Position, Is.EqualTo(first[i].Position));
            var random = new Unity.Mathematics.Random(config.seed);
            var bins = new int[4];
            for (int i = 0; i < 10000; i++)
            {
                var p = ArenaSimulation.SampleEdge(ref random, 25);
                bins[p.x == -25 ? 0 : p.x == 25 ? 1 : p.y == -25 ? 2 : 3]++;
            }
            foreach (int n in bins) Assert.That(n, Is.InRange(2200, 2800));
        }

        [Test]
        public void CircleUsesCenterInclusiveRadiusAndDamageTimesDelta()
        {
            var inside = EnemyAt(4.99f, 0);
            var boundary = EnemyAt(3, 4);
            var outside = EnemyAt(5.01f, 0);
            Circle(true); Step(0.25f);
            Assert.That(manager.GetComponentData<Health>(inside).Current, Is.EqualTo(21).Within(0.0001));
            Assert.That(manager.GetComponentData<Health>(boundary).Current, Is.EqualTo(21).Within(0.0001));
            Assert.That(manager.GetComponentData<Health>(outside).Current, Is.EqualTo(24));
            Circle(false); Step(0.5f);
            Assert.That(manager.GetComponentData<Health>(inside).Current, Is.EqualTo(21).Within(0.0001));
            Circle(true); Step(0.75f);
            Assert.That(manager.GetComponentData<Health>(inside).Current, Is.EqualTo(12).Within(0.0001));
        }

        [Test]
        public void MovementStopsAtAttackRangeAndAttackUsesDelta()
        {
            var enemy = EnemyAt(6, 0);
            manager.SetComponentData(enemy, new EnemyStats { Speed = 2, AttackRange = 2.2f, DamagePerSecond = 3 });
            Step(1);
            Assert.That(manager.GetComponentData<LocalTransform>(enemy).Position.x, Is.EqualTo(4).Within(0.0001));
            Assert.That(manager.GetComponentData<Health>(Home).Current, Is.EqualTo(200));
            Step(1);
            Assert.That(manager.GetComponentData<LocalTransform>(enemy).Position.x, Is.EqualTo(2.2).Within(0.0001));
            Assert.That(manager.GetComponentData<Health>(Home).Current, Is.EqualTo(197).Within(0.0001));
            Step(0.5f);
            Assert.That(manager.GetComponentData<Health>(Home).Current, Is.EqualTo(195.5).Within(0.0001));
        }

        [Test]
        public void DeadEnemiesCannotAttackAndFirstWaveClearIsNotVictory()
        {
            var enemy = EnemyAt(2.2f, 0, 3, 100);
            Circle(true); Step(0.25f);
            Assert.That(manager.Exists(enemy), Is.False);
            Assert.That(manager.GetComponentData<Health>(Home).Current, Is.EqualTo(200));
            Assert.That(State.Killed, Is.EqualTo(1));
            Assert.That(State.Phase, Is.EqualTo(MatchPhase.Playing));
            var game = State; game.NextWave = 1; manager.SetComponentData(match, game);
            Step(0); Assert.That(State.Phase, Is.EqualTo(MatchPhase.Playing));
            game.NextWave = 2; manager.SetComponentData(match, game);
            Step(0); Assert.That(State.Phase, Is.EqualTo(MatchPhase.Won));
        }

        [Test]
        public void BaseZeroLosesAndTerminalStateFreezesSimulation()
        {
            EnemyAt(2.2f, 0, 24, 1000);
            Step(0.25f);
            Assert.That(manager.GetComponentData<Health>(Home).Current, Is.Zero);
            Assert.That(State.Phase, Is.EqualTo(MatchPhase.Lost));
            var before = State; Step(30);
            Assert.That(State.Elapsed, Is.EqualTo(before.Elapsed));
            Assert.That(State.Spawned, Is.Zero);
        }

        [Test]
        public void RestartResetsMatchAndPreservesUnrelatedEntities()
        {
            var unrelated = manager.CreateEntity();
            Step(5);
            ArenaSimulation.Clear(manager);
            match = ArenaSimulation.CreateMatch(manager, config, config.seed);
            Assert.That(Count, Is.Zero);
            Assert.That(State.Elapsed, Is.Zero);
            Assert.That(State.Killed, Is.Zero);
            Assert.That(State.NextSpawnTime, Is.EqualTo(5));
            Assert.That(State.RandomState, Is.EqualTo(new Unity.Mathematics.Random(config.seed).state));
            Assert.That(manager.GetComponentData<Health>(Home).Current, Is.EqualTo(200));
            Assert.That(manager.Exists(unrelated), Is.True);
        }

        [Test]
        public void CameraContainsAllCornersAt1080AndPointerProjectsToGround()
        {
            var go = new GameObject("Projection test");
            var camera = go.AddComponent<Camera>();
            var target = new RenderTexture(1920, 1080, 16);
            try
            {
                camera.targetTexture = target;
                camera.orthographic = true; camera.orthographicSize = 26.5f;
                camera.transform.rotation = Quaternion.Euler(75, 0, 0);
                camera.transform.position = -camera.transform.forward * 65;
                foreach (float x in new[] { -25f, 25f }) foreach (float z in new[] { -25f, 25f })
                {
                    var p = camera.WorldToViewportPoint(new Vector3(x, 0, z));
                    Assert.That(p.x, Is.InRange(0f, 1f)); Assert.That(p.y, Is.InRange(0f, 1f)); Assert.That(p.z, Is.GreaterThan(0));
                }
                var screen = camera.WorldToScreenPoint(new Vector3(12, 0, -8));
                Assert.That(ArenaPointer.TryProject(camera, screen, 25, out var point), Is.True);
                Assert.That(math.distance(point, new float2(12, -8)), Is.LessThan(0.001));
                Assert.That(ArenaPointer.TryProject(camera, new Vector2(-1, -1), 25, out _), Is.False);
                Assert.That(ArenaPointer.TryProject(camera, camera.WorldToScreenPoint(new Vector3(30, 0, 0)), 25, out _), Is.False);
            }
            finally { camera.targetTexture = null; Object.DestroyImmediate(target); Object.DestroyImmediate(go); }
        }
    }
}
