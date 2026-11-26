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

        // 保存这局已装载的内容，重开时继续使用同一份波次与怪物数据。
        ArenaContent currentContent;

#if UNITY_EDITOR
        // 候选试玩入口在场景启动时提供内容，文件读取留在编辑器侧。
        public static event System.Func<ArenaBootstrap, ArenaContent> ResolveInitialContent;
        public static event System.Func<ArenaBootstrap, uint, uint> ResolveInitialSeed;
        public static event System.Func<ArenaBootstrap, bool> OverrideEditorInput;
#endif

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

            ArenaContent initialContent = null;
#if UNITY_EDITOR
            initialContent = ResolveInitialContent?.Invoke(this);
#endif
            uint initialSeed = config.seed;
#if UNITY_EDITOR
            if (ResolveInitialSeed != null) initialSeed = ResolveInitialSeed(this, initialSeed);
#endif
            // 普通 Play 时按场景配置加载正式关卡。
            StartPreparedMatch(config, initialSeed, initialContent ?? ArenaContent.Load(config));
#if UNITY_EDITOR
            // 首次模拟步前应用自动观测输入。
            OverrideEditorInput?.Invoke(this);
#endif
        }

        public void RestartMatch()
        {
#if UNITY_EDITOR
            if (OverrideEditorInput?.Invoke(this) == true) return;
#endif
            if (world == null || !world.IsCreated)
                return;

            if (Ready)
                RestartMatchNew();
            else
                StartMatch(config, config.seed);
        }

        public void StartMatch(LevelConfig level, uint seed)
        {
            if (world == null || !world.IsCreated)
                return;

            if (level == null)
                throw new System.ArgumentNullException(nameof(level));

            StartPreparedMatch(level, seed, ArenaContent.Load(level));
        }

        // 正式关卡和候选共用此入口。level 提供场地等参数，content 提供已组装的怪物和波次。
        public void StartPreparedMatch(LevelConfig level, uint seed, ArenaContent content)
        {
            if (world == null || !world.IsCreated)
                return;

            if (level == null)
                throw new System.ArgumentNullException(nameof(level));

            if (content == null)
                throw new System.ArgumentNullException(nameof(content));

            // 先校验本次开局参数，再清理旧对局。
            level.Validate();
            ExitMatch();
            config = level;

            try
            {
                if (usePracticeLifecycle)
                    CreatePracticeMatch(level, seed, content);
                else
                    Match = ArenaSimulation.CreateMatch(Manager, level, seed, content);

                currentContent = content;
            }
            catch
            {
                // 初始化中途失败时，清走已经创建的实体和显示资源。
                ClearMatchResources();
                throw;
            }
        }

        void Update()
        {
            if (!Ready) return;
#if UNITY_EDITOR
            // 自动观测由编辑器提供确定输入，屏蔽鼠标和 R 键。
            if (OverrideEditorInput?.Invoke(this) == true) return;
#endif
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
            currentContent = null;
            Match = Entity.Null;
            if (view != null) view.ClearEnemies();
            if (world == null || !world.IsCreated) return;

            using var query = Manager.CreateEntityQuery(typeof(ArenaOwned));
            if (!query.IsEmptyIgnoreFilter) Manager.DestroyEntity(query);
        }

        #region 练习

        void CreatePracticeMatch(LevelConfig level, uint seed, ArenaContent content)
        {
            // 创建对局实体，随后把怪物定义和波次写入 ECS 缓冲区。
            var match = world.EntityManager.CreateEntity(typeof(ArenaOwned), typeof(GameState), typeof(PlayerCircle), typeof(ArenaRules));

            Match = match;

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

        public void ExitMatch()
        {
            ClearMatchResources();
        }

        public void RestartMatchNew()
        {
#if UNITY_EDITOR
            if (OverrideEditorInput?.Invoke(this) == true) return;
#endif
            // 这个练习方法只重开已有对局；统一入口 RestartMatch 另外处理首次开始。
            if (!Ready)
                return;

            var gameState = world.EntityManager.GetComponentData<GameState>(Match);
            uint oldSeed = gameState.Seed;

            // 清理前把本局内容连同种子传给开局入口，保证候选重开时仍使用刚才的波次。
            StartPreparedMatch(config, oldSeed, currentContent);
        }

        #endregion
    }
}
