using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace ArenaDemo
{
    [UpdateInGroup(typeof(ArenaSimulationGroup))]
    [UpdateAfter(typeof(EnemyDeathSystem))]
    public partial class BaseAttackSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<GameState>();
        protected override void OnUpdate()
        {
            if (SystemAPI.GetSingleton<GameState>().Phase != MatchPhase.Playing) return;
            float totalDamage = 0;
            var summoners = SystemAPI.GetComponentLookup<SummonState>(true);
            foreach (var (transform, stats, entity) in SystemAPI.Query<RefRO<LocalTransform>, RefRO<EnemyStats>>().WithAll<Enemy>().WithEntityAccess())
            {
                if (summoners.TryGetComponent(entity, out var state) && state.Phase != SummonPhase.Attacking)
                    continue;
                if (stats.ValueRO.IsInBaseAttackRange(transform.ValueRO.Position.xz))
                    totalDamage += stats.ValueRO.DamagePerSecond * SystemAPI.Time.DeltaTime;
            }
            var home = SystemAPI.GetSingletonEntity<PlayerBase>();
            var health = EntityManager.GetComponentData<Health>(home);
            health.Current = math.max(0, health.Current - totalDamage);
            EntityManager.SetComponentData(home, health);
        }
    }
}
