using System;
using System.Collections.Generic;

namespace ArenaDemo.Editor.Pcg
{
    [Serializable]
    public sealed class CandidateWaveReport
    {
        internal const string WaveCheck = "waveCheck";
        internal const string MatchObservation = "matchObservation";
        internal const string CenterHoldStrategy = "center-hold-v1";

        public string runId, status, message, candidateHash;
        public string runMode, strategyId, waveStatus;
        public uint seed;
        public List<CandidateWaveObservation> waves = new List<CandidateWaveObservation>();
        public CandidateMatchObservation match = new CandidateMatchObservation();

        internal void SetWaveProgress(string progress, string detail)
        {
            waveStatus = progress;
            if (runMode != MatchObservation || progress == "mismatch") status = progress;
            message = detail;
        }
    }

    [Serializable]
    public sealed class CandidateMatchObservation
    {
        public bool observed;
        public string outcome;
        public float baseHealth, baseMaxHealth;
        public double elapsedSeconds;
        public int spawned, killed, remaining;
    }

    [Serializable]
    public sealed class CandidateWaveObservation
    {
        public int waveIndex;
        public double plannedTime, actualTime;
        public bool observed;
        public List<CandidateWaveTypeCount> expected = new List<CandidateWaveTypeCount>();
        public List<CandidateWaveTypeCount> actual = new List<CandidateWaveTypeCount>();
    }

    [Serializable]
    public sealed class CandidateWaveTypeCount
    {
        public int monsterId, count;
    }

    // 预期来自独立解析的候选；实际值必须来自本次新建实体的 EnemyType。
    public sealed class CandidateWaveVerifier
    {
        private const double Epsilon = 0.00001;
        private readonly CandidateWaveReport report;
        private int nextWave;
        private double lastTime;

        public CandidateWaveVerifier(LevelData level, CandidateWaveReport report)
        {
            this.report = report ?? throw new ArgumentNullException(nameof(report));
            if (level?.waves == null || level.waves.Length == 0)
                throw new ArgumentException("候选必须包含波次。", nameof(level));
            report.waves = new List<CandidateWaveObservation>();
            double planned = 0;
            foreach (var wave in level.waves)
            {
                if (wave == null || !float.IsFinite(wave.delaySeconds) || wave.delaySeconds < 0 || wave.groups == null)
                    throw new ArgumentException("候选波次无效。", nameof(level));
                planned += wave.delaySeconds;
                var row = new CandidateWaveObservation { waveIndex = report.waves.Count, plannedTime = planned };
                var counts = new SortedDictionary<int, int>();
                foreach (var group in wave.groups)
                {
                    if (group == null || group.count <= 0)
                        throw new ArgumentException("候选刷怪组无效。", nameof(level));
                    counts.TryGetValue(group.monsterId, out int count);
                    counts[group.monsterId] = checked(count + group.count);
                }
                row.expected = ToCounts(counts);
                report.waves.Add(row);
            }
            report.status = "running";
            report.SetWaveProgress("running", "等待逐波实体观测。");
        }

        public void Observe(int waveIndex, double elapsed, float deltaTime, IReadOnlyList<int> actualTypeIds)
        {
            // 已失败时保留最早故障；成功后若仍有额外波次，必须撤销通过。
            if (report.waveStatus == "mismatch") return;
            if (waveIndex != nextWave || waveIndex < 0 || waveIndex >= report.waves.Count)
            {
                Mismatch($"波次顺序或数量不符：预期索引 {nextWave}，实际 {waveIndex}。");
                return;
            }
            var row = report.waves[waveIndex];
            row.observed = true;
            row.actualTime = elapsed;
            var actual = new SortedDictionary<int, int>();
            if (actualTypeIds != null)
                foreach (int id in actualTypeIds)
                {
                    actual.TryGetValue(id, out int count);
                    actual[id] = count + 1;
                }
            row.actual = ToCounts(actual);
            if (actualTypeIds == null || !SameCounts(row.expected, row.actual))
            {
                Mismatch($"第 {waveIndex + 1} 波实体类型或数量不符。");
                return;
            }
            // 允许一个真实模拟步长的离散化误差，不使用编辑器墙钟。
            if (double.IsNaN(elapsed) || double.IsInfinity(elapsed) || !float.IsFinite(deltaTime) || deltaTime < 0 ||
                elapsed + Epsilon < row.plannedTime || elapsed - row.plannedTime > deltaTime + Epsilon ||
                elapsed + Epsilon < lastTime)
            {
                Mismatch($"第 {waveIndex + 1} 波生成时间不符。");
                return;
            }
            lastTime = elapsed;
            nextWave++;
            if (nextWave < report.waves.Count)
                report.SetWaveProgress("running", "已核对本波，等待后续波次。");
            else
                report.SetWaveProgress("passed", report.runMode == CandidateWaveReport.MatchObservation
                    ? "所有波次已核对，继续等待对局结算。"
                    : "所有波次的实体类型、数量和生成时间均相符。");
        }

        private void Mismatch(string message)
        {
            report.SetWaveProgress("mismatch", message);
        }

        private static List<CandidateWaveTypeCount> ToCounts(SortedDictionary<int, int> counts)
        {
            var result = new List<CandidateWaveTypeCount>();
            foreach (var pair in counts)
                result.Add(new CandidateWaveTypeCount { monsterId = pair.Key, count = pair.Value });
            return result;
        }

        private static bool SameCounts(List<CandidateWaveTypeCount> expected, List<CandidateWaveTypeCount> actual)
        {
            if (expected.Count != actual.Count) return false;
            for (int i = 0; i < expected.Count; i++)
                if (expected[i].monsterId != actual[i].monsterId || expected[i].count != actual[i].count) return false;
            return true;
        }
    }
}
