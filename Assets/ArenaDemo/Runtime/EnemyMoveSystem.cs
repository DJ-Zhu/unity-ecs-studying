using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace ArenaDemo
{
    [UpdateInGroup(typeof(ArenaSimulationGroup))]
    [UpdateAfter(typeof(WaveSpawnSystem))]
    public partial class EnemyMoveSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<GameState>();
        protected override void OnUpdate()
        {
            if (SystemAPI.GetSingleton<GameState>().Phase != MatchPhase.Playing) return;
            /* float dt = SystemAPI.Time.DeltaTime;
            foreach (var (transform, stats) in SystemAPI.Query<RefRW<LocalTransform>, RefRO<EnemyStats>>().WithAll<Enemy>())
            {
                float3 position = transform.ValueRO.Position;
                float2 towardBase = -position.xz;
                float distance = math.length(towardBase);
                float step = math.min(stats.ValueRO.Speed * dt, math.max(0, distance - stats.ValueRO.AttackRange));
                if (distance > 0.0001f)
                {
                    float2 next = position.xz + towardBase / distance * step;
                    transform.ValueRW.Position = new float3(next.x, position.y, next.y);
                }
            } */

            var summoners = SystemAPI.GetComponentLookup<SummonState>(true);
            foreach (var (transform, stats, entity) in SystemAPI.Query<RefRW<LocalTransform>, RefRO<EnemyStats>>().WithAll<Enemy>().WithEntityAccess())
            {
                if (summoners.TryGetComponent(entity, out var state) && state.Phase != SummonPhase.Moving)
                    continue;

                var position = transform.ValueRO.Position;
                float2 result = CalculateNextPosition(
                    position.xz,
                    float2.zero,
                    stats.ValueRO.Speed,
                    stats.ValueRO.AttackRange,
                    SystemAPI.Time.DeltaTime
                );

                transform.ValueRW.Position = new float3(result.x, position.y, result.y);
            }
        }

        private float2 CalculateNextPosition(float2 current, float2 target, float speed, float minLength, float deltaTime)
        {
            float2 distanceVec = target - current;
            float afterMoveDistance = math.length(distanceVec) - speed * deltaTime;
            if (afterMoveDistance <= minLength)
            {
                return target - (math.normalizesafe(distanceVec) * minLength);
            }

            return target - (math.normalizesafe(distanceVec) * afterMoveDistance);
        }
    }
}
