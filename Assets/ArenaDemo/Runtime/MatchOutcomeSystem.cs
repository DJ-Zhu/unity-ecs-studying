using Unity.Entities;

namespace ArenaDemo
{
    [UpdateInGroup(typeof(ArenaSimulationGroup))]
    [UpdateAfter(typeof(BaseAttackSystem))]
    public partial class MatchOutcomeSystem : SystemBase
    {
        EntityQuery enemies;
        protected override void OnCreate()
        {
            RequireForUpdate<GameState>();
            enemies = GetEntityQuery(typeof(Enemy));
        }
        protected override void OnUpdate()
        {
            var game = SystemAPI.GetSingleton<GameState>();
            if (game.Phase != MatchPhase.Playing) return;
            var home = SystemAPI.GetSingletonEntity<PlayerBase>();
            if (EntityManager.GetComponentData<Health>(home).Current <= 0)
                game.Phase = MatchPhase.Lost;
            else if (game.NextWave == SystemAPI.GetSingletonBuffer<Wave>().Length && enemies.IsEmptyIgnoreFilter)
                game.Phase = MatchPhase.Won;
            SystemAPI.SetSingleton(game);
        }
    }
}
