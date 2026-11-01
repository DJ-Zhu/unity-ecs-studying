using System;
using Unity.Pipeline.Commands;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    // 菜单窗口与 MCP 共用这个参数类型。新增参数用 Unity 可序列化的 public 字段，
    // 同时补 InspectorName/Tooltip、CliArg 说明及业务处理；不要另造一套窗口参数。
    [Serializable]
    public sealed class GenerationContextRequest : IStructuredCommandInput
    {
        [InspectorName("参考基础配置路径"), Tooltip("项目内 LevelConfig 基础配置资源路径，提供场地等生成参考，不读取现有关卡波次。")]
        [CliArg("levelConfigPath", "项目内 LevelConfig 资源路径；省略时使用默认试玩配置。")]
        public string levelConfigPath = ArenaSceneSetup.ConfigPath;

        [InspectorName("怪物名称包含"), Tooltip("留空读取全部怪物；按名称包含匹配，不区分大小写。")]
        [CliArg("monsterNameContains", "按怪物名称包含筛选，不区分大小写；留空读取全部。")]
        public string monsterNameContains = "";
    }

    [Serializable]
    public sealed class GenerationContext
    {
        public int schemaVersion = 1;
        public string contentHash;
        public GenerationContextRequest request;
        public GameplayContext gameplay;
        public MonsterContext[] monsters;
        public WaveGenerationRules rules;
        public WaveCountBounds[] waveCountBounds;
        public string[] warnings;
    }

    [Serializable]
    public sealed class GameplayContext
    {
        public int levelId;
        public float arenaSize;
        public uint seed;
        public float baseHealth;
        public float circleRadius;
        public float circleDamagePerSecond;
    }

    [Serializable]
    public sealed class MonsterContext
    {
        public int id;
        public string name;
        public float maxHealth;
        public float speed;
        public float damagePerSecond;
        public float attackRange;
    }

    [Serializable]
    public struct WaveCountBounds
    {
        public int waveIndex;
        public int minCount;
        public int maxCount;
    }

    [Serializable]
    public sealed class WaveGenerationRules
    {
        public string rulesetId = "wave-count-delay-2026-10-31-r2";
        public float firstWaveDelaySeconds = 5;
        public float subsequentWaveDelaySeconds = 15;
        public string delayScope = "相对于上一波计划时间；不等待清场。";
        public int minWaves = 2;
        public int maxWaves = 5;
        public int countCoefficient = 10;
        public int absoluteMaxPerWave = 120;
        public string countScope = "每波所有怪物类型的数量合计；不是全关卡总量或同时存活量。";

        // 后续 Validator 也调用这里。序号从 1 开始，绝对上限同时约束上下界。
        public WaveCountBounds GetCountBounds(int waveIndex)
        {
            if (waveIndex < 1) throw new ArgumentOutOfRangeException(nameof(waveIndex), "波次序号从 1 开始。");
            if (countCoefficient <= 0 || absoluteMaxPerWave <= 0)
                throw new InvalidOperationException("数量系数与绝对上限必须大于零。");
            int min = (int)Math.Min((long)countCoefficient * waveIndex, absoluteMaxPerWave);
            // 下界已触顶时直接返回，也避免未来极大序号的平方溢出。
            int max = min == absoluteMaxPerWave ? absoluteMaxPerWave :
                (int)Math.Min((long)countCoefficient * waveIndex * waveIndex, absoluteMaxPerWave);
            return new WaveCountBounds { waveIndex = waveIndex, minCount = min, maxCount = max };
        }
    }
}
