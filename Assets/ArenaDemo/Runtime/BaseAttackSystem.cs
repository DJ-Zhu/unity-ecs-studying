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
            foreach (var (transform, stats) in SystemAPI.Query<RefRO<LocalTransform>, RefRO<EnemyStats>>().WithAll<Enemy>())
                if (math.lengthsq(transform.ValueRO.Position.xz) <= math.square(stats.ValueRO.AttackRange + 0.001f))
                    totalDamage += stats.ValueRO.DamagePerSecond * SystemAPI.Time.DeltaTime;
            var home = SystemAPI.GetSingletonEntity<PlayerBase>();
            var health = EntityManager.GetComponentData<Health>(home);
            health.Current = math.max(0, health.Current - totalDamage);
            EntityManager.SetComponentData(home, health);
        }
    }
}
