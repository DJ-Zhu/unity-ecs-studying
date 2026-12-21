using Unity.Entities;
using Unity.Mathematics;

namespace ArenaDemo
{
    // 组件只存数据。所有试玩实体都有 ArenaOwned，重开只清理本试玩的数据。
    public struct ArenaOwned : IComponentData { }
    public struct Enemy : IComponentData { }
    public struct EnemyType : IComponentData { public int Id; }
    // 只供表现层读取，缩放不改变攻击距离或伤害判定。
    public struct EnemyAppearance : IComponentData { public float3 Color; public float Scale; }
    public struct PlayerBase : IComponentData { }
    public struct Health : IComponentData { public float Current, Maximum; }
    public struct EnemyStats : IComponentData
    {
        public float Speed, DamagePerSecond, AttackRange;

        public bool IsInBaseAttackRange(float2 position) =>
            math.lengthsq(position) <= math.square(AttackRange + 0.001f);
    }
    public struct PlayerCircle : IComponentData
    {
        public float2 Center;
        public float Radius, DamagePerSecond;
        public bool Active;

        public bool Contains(float2 position) =>
            Active && math.distancesq(position, Center) <= Radius * Radius;
    }
    public enum MatchPhase : byte { Playing, Won, Lost }
    public struct GameState : IComponentData
    {
        public MatchPhase Phase;
        public double Elapsed, NextSpawnTime;
        public int NextWave, Spawned, Killed, TotalEnemies, TotalWaves;
        public uint RandomState, Seed;
    }
    public struct ArenaRules : IComponentData
    {
        public float HalfSize;
    }
    public struct Wave : IBufferElementData
    {
        public float Delay;
        public int Count;
        public int FirstSpawn, SpawnCount;
    }
    public struct EnemyDefinition : IBufferElementData
    {
        public int Id;
        public float MaxHealth;
        public EnemyStats Stats;
        public EnemyAppearance Appearance;
    }
    public struct WaveSpawn : IBufferElementData
    {
        public int DefinitionIndex, Count;
    }
}
