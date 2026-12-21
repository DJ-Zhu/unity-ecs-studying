using Unity.Entities;
using Unity.Mathematics;

namespace ArenaDemo
{
    [UpdateInGroup(typeof(ArenaSimulationGroup))]
    [UpdateBefore(typeof(EnemyMoveSystem))]
    public partial class WaveSpawnSystem : SystemBase
    {
#if UNITY_EDITOR
        // 一帧内可以连续生成多波。验证工具在每波结束、移动和伤害执行前读取实际出生的实体。
        public static event System.Action<EntityManager, int, double, float> WaveSpawned;
#endif

        protected override void OnCreate() => RequireForUpdate<GameState>();
        protected override void OnUpdate()
        {
            var match = SystemAPI.GetSingletonEntity<GameState>();
            var game = SystemAPI.GetSingleton<GameState>();
            if (game.Phase != MatchPhase.Playing) return;
            game.Elapsed += SystemAPI.Time.DeltaTime;
            var rules = SystemAPI.GetSingleton<ArenaRules>();
            // 恢复状态而非每帧调用构造函数（构造函数会推进状态）。
            // 只有实际采样才推进，出生序列不依赖等待期间的帧数。
            var random = new Unity.Mathematics.Random { state = game.RandomState };
            // 先取得配置元素的值副本，再创建实体；不长期持有 buffer 元素引用。
            int waveCount = EntityManager.GetBuffer<Wave>(match).Length;
            while (game.NextWave < waveCount && game.Elapsed + 0.000001 >= game.NextSpawnTime)
            {
                var wave = EntityManager.GetBuffer<Wave>(match)[game.NextWave];
                for (int g = 0; g < wave.SpawnCount; g++)
                {
                    var spawn = EntityManager.GetBuffer<WaveSpawn>(match)[wave.FirstSpawn + g];
                    var definition = EntityManager.GetBuffer<EnemyDefinition>(match)[spawn.DefinitionIndex];
                    for (int i = 0; i < spawn.Count; i++)
                    {
                        float2 point = ArenaSimulation.SampleEdge(ref random, rules.HalfSize);
                        var enemy = ArenaSimulation.CreateEnemyEntity(EntityManager, point, definition);
                        if (definition.Id == SummonSkillConfig.SummonerId)
                        {
                            var config = SummonSkillConfig.Graybox;
                            EntityManager.AddComponentData(enemy, config);
                            EntityManager.AddComponentData(enemy, new SummonState { CooldownRemaining = config.FirstCastDelay });
                        }
                    }
                }
#if UNITY_EDITOR
                WaveSpawned?.Invoke(EntityManager, game.NextWave, game.Elapsed, SystemAPI.Time.DeltaTime);
#endif
                game.Spawned += wave.Count;
                game.NextWave++;
                if (game.NextWave < waveCount)
                    game.NextSpawnTime += EntityManager.GetBuffer<Wave>(match)[game.NextWave].Delay;
            }
            game.RandomState = random.state;
            EntityManager.SetComponentData(match, game);
        }
    }
}
