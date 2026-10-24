using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArenaDemo
{
    // 场景入口只负责生命周期和桥接；胜负、移动与伤害仍由 ECS 系统决定。
    [RequireComponent(typeof(ArenaView), typeof(ArenaHud))]
    public sealed class ArenaBootstrap : MonoBehaviour
    {
        public LevelConfig config;
        public Camera arenaCamera;
        [Tooltip("勾选后使用练习区域的开局实现；运行前切换即可。")]
        [SerializeField] bool usePracticeLifecycle = true;
        public EntityManager Manager { get; private set; }
        public Entity Match { get; private set; }
        public bool Ready => world != null && world.IsCreated && Manager.Exists(Match);
        public GameState State => Manager.GetComponentData<GameState>(Match);
        public PlayerCircle Circle => Manager.GetComponentData<PlayerCircle>(Match);
        public Health BaseHealth => homeQuery.GetSingleton<Health>();
        public int EnemyCount => enemyQuery.CalculateEntityCount();
        public EntityQuery Enemies => enemyQuery;
        World world;
        EntityQuery enemyQuery, homeQuery;
        ArenaView view;

        void Start()
        {
            if (config == null || arenaCamera == null)
                throw new System.InvalidOperationException("ArenaBootstrap 需要关卡配置和摄像机。");
            world = World.DefaultGameObjectInjectionWorld;
            Manager = world.EntityManager;
            enemyQuery = Manager.CreateEntityQuery(typeof(Enemy), typeof(LocalTransform), typeof(Health));
            homeQuery = Manager.CreateEntityQuery(typeof(PlayerBase), typeof(Health));
            view = GetComponent<ArenaView>();
            view.Initialize(this);
            RestartMatch();
        }

        public void RestartMatch()
        {
            if (world == null || !world.IsCreated) return;
            if (usePracticeLifecycle)
            {
                if (Ready) RestartMatchNew();
                else StartMatch(config, config.seed);
            }
            else
            {
                uint seed = Ready ? State.Seed : config.seed;
                StartMatchOriginal(config, seed);
            }
        }

        void StartMatchOriginal(LevelConfig level, uint seed)
        {
            if (level == null) throw new System.ArgumentNullException(nameof(level));
            level.Validate();
            var content = ArenaContent.Load(level);
            ExitMatch();
            config = level;
            try
            {
                Match = ArenaSimulation.CreateMatch(Manager, level, seed, content);
            }
            catch
            {
                ClearMatchResources();
                throw;
            }
        }

        void Update()
        {
            if (!Ready) return;
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) RestartMatch();
            // 输入系统给出屏幕像素；投射到 y=0 平面后写入 PlayerCircle。
            bool hasMouse = Mouse.current != null;
            SetPointer(hasMouse ? Mouse.current.position.ReadValue() : Vector2.zero, hasMouse);
        }

        public void SetPointer(Vector2 screenPosition, bool available)
        {
            if (!Ready) return;
            var circle = Circle;
            bool onGround = ArenaPointer.TryProject(arenaCamera, screenPosition, config.arenaSize * 0.5f, out var center);
            circle.Active = available && State.Phase == MatchPhase.Playing && onGround;
            if (circle.Active) circle.Center = center;
            Manager.SetComponentData(Match, circle);
        }

        void LateUpdate()
        {
            if (!Ready) return;
            view.Synchronize();
        }

        void OnDestroy()
        {
            ExitMatch();
            if (world == null || !world.IsCreated) return;
            enemyQuery.Dispose();
            homeQuery.Dispose();
        }

        // 只释放资源，不做结算或发送退出事件。即使没有 Match，也清理 ArenaOwned 残留。
        void ClearMatchResources()
        {
            Match = Entity.Null;
            if (view != null) view.ClearEnemies();
            if (world == null || !world.IsCreated) return;

            using var query = Manager.CreateEntityQuery(typeof(ArenaOwned));
            if (!query.IsEmptyIgnoreFilter) Manager.DestroyEntity(query);
        }

        #region 练习

        public void StartMatch(LevelConfig level, uint seed)
        {
            if (world == null || world.IsCreated == false)
            {
                return;
            }

            if (level == null) throw new System.ArgumentNullException(nameof(level));
            level.Validate();
            var content = ArenaContent.Load(level); // 先校验新配置，失败时保留当前对局。
            ExitMatch();

            try
            {
                //创建并初始化新对局
                var match = world.EntityManager.CreateEntity(typeof(ArenaOwned), typeof(GameState), typeof(PlayerCircle), typeof(ArenaRules));

                //保存新的 Match、本次配置和种子，供输入、状态读取及重开使用
                Match = match;
                config = level;

                GameState gameState = new GameState();
                content.WriteTo(world.EntityManager, match);

                gameState.Phase = MatchPhase.Playing;
                gameState.Elapsed = 0;
                gameState.NextSpawnTime = content.Waves[0].Delay;
                gameState.TotalEnemies = content.TotalEnemies;
                gameState.TotalWaves = content.Waves.Length;
            
                seed = seed == 0 ? 1u : seed;
                gameState.RandomState = new Unity.Mathematics.Random(seed).state; // 只在开局用种子初始化一次。
                gameState.Seed = seed;
                world.EntityManager.SetComponentData(match, gameState);

                PlayerCircle playerCircle = new PlayerCircle()
                {
                    Center = float2.zero,
                    Radius = config.circleRadius,
                    DamagePerSecond = config.circleDamagePerSecond,
                    Active = false
                };
                world.EntityManager.SetComponentData(match, playerCircle);

                ArenaRules arenaRules = new ArenaRules()
                {
                    HalfSize = level.arenaSize * 0.5f,
                };
                world.EntityManager.SetComponentData(match, arenaRules);

                var playerBase = world.EntityManager.CreateEntity(typeof(ArenaOwned), typeof(PlayerBase), typeof(Health), typeof(LocalTransform));
                Health baseHealth = new Health()
                {
                    Current = level.baseHealth,
                    Maximum = level.baseHealth
                };
                world.EntityManager.SetComponentData(playerBase, LocalTransform.FromPosition(new float3(0f, 1.5f, 0f)));
                world.EntityManager.SetComponentData(playerBase, baseHealth);
            }
            catch
            {
                ClearMatchResources();
                throw;
            }
        }

        public void ExitMatch()
        {
            ClearMatchResources();
        }

        public void RestartMatchNew()
        {
            // 这个练习方法只重开已有对局；统一入口 RestartMatch 另外处理首次开始。
            if (!Ready) return;
            var gameState = world.EntityManager.GetComponentData<GameState>(Match);
            uint oldSeed = gameState.Seed;
            StartMatch(config, oldSeed);
        }

        #endregion
    }
}
