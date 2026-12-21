using Unity.Entities;

namespace ArenaDemo
{
    public enum SummonPhase : byte { Normal, Moving, Attacking, Casting, Stunned }

    // 技能参数在创建召唤师时复制给实体，行为树只读。普通怪的属性仍来自怪物表。
    public struct SummonSkillConfig : IComponentData
    {
        public const int SummonerId = 1003;
        public float FirstCastDelay, Cooldown, CastDuration, InterruptCoverage, StunDuration;
        public int SummonedMonsterId, SummonCount;
        public float SpawnSpacing;

        public static SummonSkillConfig Graybox => new SummonSkillConfig
        {
            FirstCastDelay = 3f,
            Cooldown = 10f,
            CastDuration = 2.5f,
            InterruptCoverage = 0.3f,
            StunDuration = 4f,
            SummonedMonsterId = 1001,
            SummonCount = 2,
            SpawnSpacing = 3f // 两只时分列左右，各距召唤师 1.5 米。
        };
    }

    // 每只召唤师独立计时。SpawnPending 由读条完成时置位，由死亡清理后的召唤系统消费。
    public struct SummonState : IComponentData
    {
        public SummonPhase Phase;
        public float CooldownRemaining, CastElapsed, CoveredElapsed, StunRemaining;
        public bool SpawnPending;
    }

    public struct Summoned : IComponentData { }
}
