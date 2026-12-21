using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace ArenaDemo
{
    [UpdateInGroup(typeof(ArenaSimulationGroup))]
    [UpdateAfter(typeof(EnemyDeathSystem))]
    [UpdateBefore(typeof(BaseAttackSystem))]
    public partial class SummonSpawnSystem : SystemBase
    {
        private struct SpawnRequest
        {
            public float2 Point;
            public EnemyDefinition Definition;
        }

        protected override void OnCreate()
        {
            RequireForUpdate<GameState>();
            RequireForUpdate<PlayerBase>();
            RequireForUpdate<SummonState>();
        }

        protected override void OnUpdate()
        {
            if (SystemAPI.GetSingleton<GameState>().Phase != MatchPhase.Playing) return;

            var home = SystemAPI.GetSingletonEntity<PlayerBase>();
            var homePosition = EntityManager.GetComponentData<LocalTransform>(home).Position.xz;
            float halfSize = SystemAPI.GetSingleton<ArenaRules>().HalfSize;
            var definitions = SystemAPI.GetSingletonBuffer<EnemyDefinition>(true);
            using var requests = new NativeList<SpawnRequest>(Allocator.Temp);
            foreach (var (state, skill, transform, health) in
                SystemAPI.Query<RefRW<SummonState>, RefRO<SummonSkillConfig>, RefRO<LocalTransform>, RefRO<Health>>()
                    .WithAll<Enemy>())
            {
                if (!state.ValueRO.SpawnPending || health.ValueRO.Current <= 0) continue;

                state.ValueRW.SpawnPending = false;
                var config = skill.ValueRO;
                if (!TryFindDefinition(definitions, config.SummonedMonsterId, out var definition)) continue;

                float2 center = transform.ValueRO.Position.xz;
                float2 forward = math.normalizesafe(homePosition - center, new float2(0f, 1f));
                float2 right = new float2(forward.y, -forward.x);
                float2 bounds = new float2(halfSize);
                for (int i = 0; i < config.SummonCount; i++)
                {
                    float offset = (i - (config.SummonCount - 1) * 0.5f) * config.SpawnSpacing;
                    float2 point = math.clamp(center + right * offset, -bounds, bounds);
                    requests.Add(new SpawnRequest { Point = point, Definition = definition });
                }
            }

            // 完成查询和缓冲区读取后，再做实体创建和组件添加。
            foreach (var request in requests)
            {
                var enemy = ArenaSimulation.CreateEnemyEntity(EntityManager, request.Point, request.Definition);
                EntityManager.AddComponent<Summoned>(enemy);
            }
        }

        private static bool TryFindDefinition(DynamicBuffer<EnemyDefinition> definitions, int monsterId,
            out EnemyDefinition definition)
        {
            foreach (var candidate in definitions)
            {
                if (candidate.Id != monsterId) continue;
                definition = candidate;
                return true;
            }

            definition = default;
            return false;
        }
    }
}
