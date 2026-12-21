using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace ArenaDemo
{
    [UpdateInGroup(typeof(ArenaSimulationGroup))]
    [UpdateAfter(typeof(WaveSpawnSystem))]
    [UpdateBefore(typeof(EnemyMoveSystem))]
    public partial class BehaviorTreeSystem : SystemBase
    {
        private Node root;

        protected override void OnCreate()
        {
            RequireForUpdate<GameState>();
            RequireForUpdate<SummonState>();

            // 每个 World 建一次树。节点可共享，计时和阶段都保存在各自实体上。
            root = new PrioritySelector(new StunnedNode(), new CastNode(), new AttackNode(), new MoveNode());
        }

        protected override void OnUpdate()
        {
            if (SystemAPI.GetSingleton<GameState>().Phase != MatchPhase.Playing)
                return;

            var circle = SystemAPI.GetSingleton<PlayerCircle>();
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (state, skill, transform, stats) in
                SystemAPI.Query<RefRW<SummonState>, RefRO<SummonSkillConfig>, RefRO<LocalTransform>, RefRO<EnemyStats>>())
            {
                float2 position = transform.ValueRO.Position.xz;
                var context = new TickContext(dt, skill.ValueRO, circle.Contains(position),
                    stats.ValueRO.IsInBaseAttackRange(position));
                root.Tick(in context, ref state.ValueRW);
            }
        }

        private readonly struct TickContext
        {
            public readonly float DeltaTime;
            public readonly SummonSkillConfig Skill;
            public readonly bool Covered, InAttackRange;

            public TickContext(float dt, SummonSkillConfig skill, bool covered, bool inAttackRange)
            {
                DeltaTime = dt;
                Skill = skill;
                Covered = covered;
                InAttackRange = inAttackRange;
            }
        }

        private enum NodeStatus { Failure, Running, Success }

        private abstract class Node
        {
            public abstract NodeStatus Tick(in TickContext context, ref SummonState state);
        }

        private sealed class PrioritySelector : Node
        {
            private readonly Node[] children;

            public PrioritySelector(params Node[] children) => this.children = children;

            public override NodeStatus Tick(in TickContext context, ref SummonState state)
            {
                // 每帧从最高优先级重新评估。Running 和 Success 都占用本帧。
                foreach (var child in children)
                {
                    var result = child.Tick(in context, ref state);
                    if (result != NodeStatus.Failure)
                        return result;
                }
                return NodeStatus.Failure;
            }
        }

        private sealed class StunnedNode : Node
        {
            public override NodeStatus Tick(in TickContext context, ref SummonState state)
            {
                if (state.Phase != SummonPhase.Stunned)
                    return NodeStatus.Failure;

                state.StunRemaining = math.max(0f, state.StunRemaining - context.DeltaTime);
                if (state.StunRemaining > 0f)
                    return NodeStatus.Running;

                state.Phase = SummonPhase.Normal;
                return NodeStatus.Success;
            }
        }

        private sealed class CastNode : Node
        {
            public override NodeStatus Tick(in TickContext context, ref SummonState state)
            {
                float castStep = context.DeltaTime;
                if (state.Phase != SummonPhase.Casting)
                {
                    // 冷却在这一帧中途到期时，仅将剩余的时间计入读条。
                    if (state.CooldownRemaining > castStep)
                    {
                        state.CooldownRemaining -= castStep;
                        return NodeStatus.Failure;
                    }
                    castStep -= state.CooldownRemaining;
                    state.CooldownRemaining = 0f;
                    state.Phase = SummonPhase.Casting;
                }

                state.CoveredElapsed = context.Covered ? state.CoveredElapsed + castStep : 0f;
                if (state.CoveredElapsed >= context.Skill.InterruptCoverage)
                {
                    // 同帧先判打断；立即改变阶段，后续系统本帧就能读到眩晕。
                    FinishCast(ref state, context.Skill.Cooldown);
                    state.Phase = SummonPhase.Stunned;
                    state.StunRemaining = context.Skill.StunDuration;
                    return NodeStatus.Success;
                }

                state.CastElapsed += castStep;
                if (state.CastElapsed < context.Skill.CastDuration)
                    return NodeStatus.Running;

                FinishCast(ref state, context.Skill.Cooldown);
                state.Phase = SummonPhase.Normal;
                state.SpawnPending = true;
                return NodeStatus.Success;
            }

            private static void FinishCast(ref SummonState state, float cooldown)
            {
                state.CastElapsed = 0f;
                state.CoveredElapsed = 0f;
                state.CooldownRemaining = cooldown;
            }
        }

        private sealed class AttackNode : Node
        {
            public override NodeStatus Tick(in TickContext context, ref SummonState state)
            {
                if (!context.InAttackRange)
                    return NodeStatus.Failure;
                state.Phase = SummonPhase.Attacking;
                return NodeStatus.Success;
            }
        }

        private sealed class MoveNode : Node
        {
            public override NodeStatus Tick(in TickContext context, ref SummonState state)
            {
                state.Phase = SummonPhase.Moving;
                return NodeStatus.Success;
            }
        }
    }
}
