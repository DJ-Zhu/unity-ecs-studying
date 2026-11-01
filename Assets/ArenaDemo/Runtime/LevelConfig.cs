using System;
using UnityEngine;

namespace ArenaDemo
{
    [CreateAssetMenu(menuName = "Arena Demo/Level Config")]
    public sealed class LevelConfig : ScriptableObject
    {
        [Header("关卡内容（ArenaLevels/level_{levelId}.json）")]
        [Min(1)] public int levelId = 1;
        [Header("场地与可复现随机")]
        [Min(1)] public float arenaSize = 50;
        public uint seed = 20260918;
        [Header("基地")]
        [Min(1)] public float baseHealth = 200;
        [Header("玩家圆圈")]
        [Min(0.1f)] public float circleRadius = 5;
        [Min(0.1f)] public float circleDamagePerSecond = 12;

        public void Validate()
        {
            if (levelId <= 0 || arenaSize <= 0 || baseHealth <= 0 || circleRadius <= 0 || circleDamagePerSecond <= 0 ||
                !float.IsFinite(arenaSize + baseHealth + circleRadius + circleDamagePerSecond))
                throw new ArgumentException("关卡 ID 必须为正；场地、基地和圆圈数值必须有限且大于零。", name);
        }
    }
}
