using ArenaDemo.Editor.Pcg;
using NUnit.Framework;

namespace ArenaDemo.Tests
{
    public sealed class CandidateWaveVerifierTests
    {
        private static LevelData Level()
        {
            return new LevelData
            {
                waves = new[]
                {
                    new LevelWaveData { delaySeconds = 0.5f, groups = new[]
                    {
                        new LevelGroupData { monsterId = 17, count = 1 },
                        new LevelGroupData { monsterId = 17, count = 1 },
                        new LevelGroupData { monsterId = 29, count = 1 }
                    } },
                    new LevelWaveData { delaySeconds = 0.25f, groups = new[]
                    {
                        new LevelGroupData { monsterId = 29, count = 1 }
                    } }
                }
            };
        }

        [Test]
        public void AggregatesGroupsAndUsesCumulativePlannedTime()
        {
            var report = new CandidateWaveReport { runMode = "waveCheck" };
            var verifier = new CandidateWaveVerifier(Level(), report);
            verifier.Observe(0, 0.52, 0.02f, new[] { 29, 17, 17 });
            Assert.That(report.status, Is.EqualTo("running"));
            verifier.Observe(1, 0.76, 0.02f, new[] { 29 });
            Assert.That(report.status, Is.EqualTo("passed"));
            Assert.That(report.waveStatus, Is.EqualTo("passed"));
            Assert.That(report.waves[1].plannedTime, Is.EqualTo(0.75));
            Assert.That(report.waves[0].expected[0].count, Is.EqualTo(2));
        }

        [Test]
        public void MatchObservationKeepsRunningAfterLastWaveMatches()
        {
            var report = new CandidateWaveReport { runMode = "matchObservation" };
            var verifier = new CandidateWaveVerifier(Level(), report);
            verifier.Observe(0, 0.5, 0.02f, new[] { 17, 17, 29 });
            verifier.Observe(1, 0.75, 0.02f, new[] { 29 });

            Assert.That(report.waveStatus, Is.EqualTo("passed"));
            Assert.That(report.status, Is.EqualTo("running"));
        }

        [Test]
        public void MatchObservationWithWrongTypeReportsMismatch()
        {
            var report = new CandidateWaveReport { runMode = "matchObservation" };
            new CandidateWaveVerifier(Level(), report).Observe(0, 0.5, 0.02f, new[] { 17, 17, 41 });

            Assert.That(report.waveStatus, Is.EqualTo("mismatch"));
            Assert.That(report.status, Is.EqualTo("mismatch"));
        }

        [TestCase(17, 17, 17)]
        [TestCase(17, 29, 29)]
        [TestCase(17, 29, 41)]
        public void SameTotalWithWrongTypesFails(int a, int b, int c)
        {
            var report = new CandidateWaveReport();
            new CandidateWaveVerifier(Level(), report).Observe(0, 0.5, 0.02f, new[] { a, b, c });
            Assert.That(report.status, Is.EqualTo("mismatch"));
        }

        [TestCase(0.49)]
        [TestCase(0.54)]
        [TestCase(double.NaN)]
        public void InvalidTimingFails(double elapsed)
        {
            var report = new CandidateWaveReport();
            new CandidateWaveVerifier(Level(), report).Observe(0, elapsed, 0.02f, new[] { 17, 17, 29 });
            Assert.That(report.status, Is.EqualTo("mismatch"));
        }

        [Test]
        public void SkippedWaveFailsAndExtraWaveRevokesPass()
        {
            var skipped = new CandidateWaveReport();
            new CandidateWaveVerifier(Level(), skipped).Observe(1, 0.75, 0.02f, new[] { 29 });
            Assert.That(skipped.status, Is.EqualTo("mismatch"));
            var report = new CandidateWaveReport();
            var verifier = new CandidateWaveVerifier(Level(), report);
            verifier.Observe(0, 0.5, 0.02f, new[] { 17, 17, 29 });
            verifier.Observe(1, 0.75, 0.02f, new[] { 29 });
            verifier.Observe(2, 1, 0.02f, new[] { 29 });
            Assert.That(report.status, Is.EqualTo("mismatch"));
        }
    }
}
