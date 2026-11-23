using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine.SocialPlatforms;

namespace ArenaDemo
{
    [UpdateInGroup(typeof(ArenaSimulationGroup))]
    [UpdateAfter(typeof(EnemyMoveSystem))]
    public partial class CircleDamageSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<GameState>();
        protected override void OnUpdate()
        {
            if (SystemAPI.GetSingleton<GameState>().Phase != MatchPhase.Playing) return;
            /* var circle = SystemAPI.GetSingleton<PlayerCircle>();
            if (!circle.Active) return;
            float damage = circle.DamagePerSecond * SystemAPI.Time.DeltaTime;
            foreach (var (transform, health) in SystemAPI.Query<RefRO<LocalTransform>, RefRW<Health>>().WithAll<Enemy>())
                if (math.distancesq(transform.ValueRO.Position.xz, circle.Center) <= circle.Radius * circle.Radius)
                    health.ValueRW.Current = math.max(0, health.ValueRO.Current - damage); */

            var circle = SystemAPI.GetSingleton<PlayerCircle>();
            if (!circle.Active)
            {
                return;
            }
            //遍历怪物，获取怪物的RefRO<LocalTransform>和RefRW<EnemyStats>

            var deltaTime = SystemAPI.Time.DeltaTime;
            foreach (var (transform, health) in SystemAPI.Query<RefRO<LocalTransform>, RefRW<Health>>().WithAll<Enemy>())
            {
                float distancesq = math.distancesq(transform.ValueRO.Position.xz, circle.Center);
                if (distancesq <= circle.Radius * circle.Radius)
                {
                    health.ValueRW.Current = math.max(0f, health.ValueRW.Current - circle.DamagePerSecond * deltaTime);
                }
            }
        }

        // 保留原练习实现，供对照距离和距离平方两种写法。
        private void PracticeCircleDamage()
        {
            //圆圈激活，进行怪物受伤检测处理
            var circle = SystemAPI.GetSingleton<PlayerCircle>();
            if (!circle.Active)
            {
                return;
            }
            //遍历怪物，获取怪物的RefRO<LocalTransform>和RefRW<EnemyStats>

            var deltaTime = SystemAPI.Time.DeltaTime;
            foreach (var (transform, health) in SystemAPI.Query<RefRO<LocalTransform>, RefRW<Health>>().WithAll<Enemy>())
            {
                float distance = math.distance(transform.ValueRO.Position.xz, circle.Center);
                if (distance <= circle.Radius)
                {
                    health.ValueRW.Current = math.max(0f, health.ValueRW.Current - circle.DamagePerSecond * deltaTime);
                }
            }

            //检测怪物位置和圆圈中心的距离，小于等于则进行扣血处理

            //怪物死亡这个系统不处理
        }
    }
}
