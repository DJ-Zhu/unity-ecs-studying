using Unity.Collections;
using Unity.Entities;

namespace ArenaDemo
{
    [UpdateInGroup(typeof(ArenaSimulationGroup))]
    [UpdateAfter(typeof(CircleDamageSystem))]
    public partial class EnemyDeathSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<GameState>();
        protected override void OnUpdate()
        {
            /* var game = SystemAPI.GetSingleton<GameState>();
            if (game.Phase != MatchPhase.Playing) return;
            // 遍历时先记录销毁，遍历结束再执行结构变化。
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (health, entity) in SystemAPI.Query<RefRO<Health>>().WithAll<Enemy>().WithEntityAccess())
            {
                if (health.ValueRO.Current > 0) continue;
                commands.DestroyEntity(entity);
                game.Killed++;
            }
            commands.Playback(EntityManager);
            SystemAPI.SetSingleton(game); */

            var game = SystemAPI.GetSingleton<GameState>();
            if (game.Phase != MatchPhase.Playing) return;

            using var commands = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (health, entity) in
                SystemAPI.Query<RefRO<Health>>()
                    .WithAll<Enemy>()
                    .WithEntityAccess())
            {
                // 你来写：
                // 判断是否死亡
                if (health.ValueRO.Current > 0)
                {
                    continue;
                }

                // 记录销毁命令
                commands.DestroyEntity(entity);
                // 累计死亡数量
                game.Killed++;
            }

            commands.Playback(EntityManager);
            SystemAPI.SetSingleton(game);
        }

        // 保留原练习实现，实际对局由 OnUpdate 驱动。
        private void PracticeEnemyCleanup()
        {
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            var state = SystemAPI.GetSingleton<GameState>();

            foreach (var (health, entity) in
                SystemAPI.Query<RefRO<Health>>()
                    .WithAll<Enemy>()
                    .WithEntityAccess())
            {
                // 你来写：
                // 判断是否死亡
                if (health.ValueRO.Current > 0)
                {
                    continue;
                }

                // 记录销毁命令
                commands.DestroyEntity(entity);
                // 累计死亡数量
                state.Killed++;
            }

            commands.Playback(EntityManager);
            SystemAPI.SetSingleton<GameState>(state);
        }
    }
}
