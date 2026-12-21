using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace ArenaDemo
{
    public static class ArenaSimulation
    {
        // 普通配置资源只在开局读取一次，运行时系统读取 ECS 组件和波次缓冲区。
        public static Entity CreateMatch(EntityManager manager, LevelConfig config, uint seed, ArenaContent content = null)
        {
            config.Validate();
            content ??= ArenaContent.Load(config);
            var match = manager.CreateEntity(typeof(ArenaOwned), typeof(GameState), typeof(ArenaRules), typeof(PlayerCircle));
            content.WriteTo(manager, match);
            seed = seed == 0 ? 1u : seed;
            manager.SetComponentData(match, new GameState {
                Phase = MatchPhase.Playing, NextSpawnTime = content.Waves[0].Delay,
                RandomState = new Unity.Mathematics.Random(seed).state, Seed = seed,
                TotalEnemies = content.TotalEnemies, TotalWaves = content.Waves.Length
            });
            manager.SetComponentData(match, new ArenaRules {
                HalfSize = config.arenaSize * 0.5f
            });
            manager.SetComponentData(match, new PlayerCircle {
                Center = float2.zero, Radius = config.circleRadius,
                DamagePerSecond = config.circleDamagePerSecond, Active = false
            });
            var home = manager.CreateEntity(typeof(ArenaOwned), typeof(PlayerBase), typeof(Health), typeof(LocalTransform));
            manager.SetComponentData(home, new Health { Current = config.baseHealth, Maximum = config.baseHealth });
            manager.SetComponentData(home, LocalTransform.FromPosition(new float3(0, 1.5f, 0)));
            return match;
        }

        // 小型 PCG：四条等长边等概率采样，随后沿选中的边均匀采样。
        // 随机状态保存在 GameState 中；相同配置和种子得到相同出生序列。
        public static float2 SampleEdge(ref Unity.Mathematics.Random random, float halfSize)
        {
            int edge = random.NextInt(4);
            float along = random.NextFloat(-halfSize, halfSize);
            switch (edge)
            {
                case 0: return new float2(-halfSize, along);
                case 1: return new float2(halfSize, along);
                case 2: return new float2(along, -halfSize);
                default: return new float2(along, halfSize);
            }
        }

        public static void Clear(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(ArenaOwned));
            manager.DestroyEntity(query);
        }

        internal static Entity CreateEnemyEntity(EntityManager manager, float2 point, EnemyDefinition definition)
        {
            var enemy = manager.CreateEntity(typeof(Enemy), typeof(EnemyType), typeof(EnemyAppearance), typeof(EnemyStats), typeof(ArenaOwned), typeof(Health), typeof(LocalTransform));
            manager.SetComponentData(enemy, LocalTransform.FromPosition(new float3(point.x, 0.6f * definition.Appearance.Scale, point.y)));
            manager.SetComponentData(enemy, new Health { Current = definition.MaxHealth, Maximum = definition.MaxHealth });
            manager.SetComponentData(enemy, definition.Stats);
            manager.SetComponentData(enemy, new EnemyType { Id = definition.Id });
            manager.SetComponentData(enemy, definition.Appearance);
            return enemy;
        }

        // 默认 World 会自动发现这些系统；隔离验证使用同一组真实系统。
        public static ArenaSimulationGroup AddSystemsToTestWorld(World world)
        {
            var group = world.GetOrCreateSystemManaged<ArenaSimulationGroup>();
            group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<WaveSpawnSystem>());
            group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<BehaviorTreeSystem>());
            group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<EnemyMoveSystem>());
            group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<CircleDamageSystem>());
            group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<EnemyDeathSystem>());
            group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<SummonSpawnSystem>());
            group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<BaseAttackSystem>());
            group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<MatchOutcomeSystem>());
            group.SortSystems();
            return group;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class ArenaSimulationGroup : ComponentSystemGroup { }
}
