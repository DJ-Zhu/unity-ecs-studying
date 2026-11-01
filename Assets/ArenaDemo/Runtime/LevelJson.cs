using System;
using UnityEngine;

namespace ArenaDemo
{
    [Serializable] public sealed class LevelData { public int schemaVersion; public int levelId; public LevelWaveData[] waves; }
    [Serializable] public sealed class LevelWaveData { public float delaySeconds; public LevelGroupData[] groups; }
    [Serializable] public sealed class LevelGroupData { public int monsterId; public int count; }

    public static class LevelJson
    {
        public static LevelData Load(int levelId)
        {
            if (levelId <= 0) throw new ArgumentException("关卡 ID 必须为正整数。");
            string path = $"ArenaLevels/level_{levelId}";
            var asset = Resources.Load<TextAsset>(path);
            if (asset == null) throw new InvalidOperationException($"缺少关卡 JSON：{path}。");
            return Parse(asset.text, levelId);
        }

        public static LevelData Parse(string json, int expectedLevelId)
        {
            var issues = LevelValidation.Parse(json, expectedLevelId, out var result);
            LevelValidation.ThrowIfInvalid(issues);
            return result;
        }

        public static void Validate(LevelData level, int expectedLevelId)
        {
            if (level == null) throw new ArgumentNullException(nameof(level));
            LevelValidation.ThrowIfInvalid(LevelValidation.Validate(level, expectedLevelId));
        }
    }
}
