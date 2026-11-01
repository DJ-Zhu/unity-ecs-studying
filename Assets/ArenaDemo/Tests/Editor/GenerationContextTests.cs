using System;
using System.Linq;
using ArenaDemo.Editor.Pcg;
using NUnit.Framework;

namespace ArenaDemo.Tests
{
    public sealed class GenerationContextTests
    {
        [TestCase(1, 10, 10)]
        [TestCase(2, 20, 40)]
        [TestCase(3, 30, 90)]
        [TestCase(4, 40, 120)]
        [TestCase(5, 50, 120)]
        [TestCase(13, 120, 120)]
        [TestCase(int.MaxValue, 120, 120)]
        public void CountBoundsRespectAbsoluteCap(int wave, int min, int max)
        {
            var bounds = new WaveGenerationRules().GetCountBounds(wave);
            Assert.That(bounds.minCount, Is.EqualTo(min));
            Assert.That(bounds.maxCount, Is.EqualTo(max));
        }

        [Test]
        public void ZeroWaveIndexIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveGenerationRules().GetCountBounds(0));
        }

        [Test]
        public void DefaultContextReadsPublishedCatalogAndHasStableFingerprint()
        {
            var context = PcgCommands.GetGenerationContext();
            var published = ArenaContent.LoadTables().TbMonster.DataList.OrderBy(m => m.Id).ToArray();
            Assert.That(context.monsters.Select(m => m.id), Is.EqualTo(published.Select(m => m.Id)));
            Assert.That(context.monsters.Select(m => m.speed), Is.EqualTo(published.Select(m => m.Speed)));
            Assert.That(context.rules.minWaves, Is.EqualTo(2));
            Assert.That(context.rules.maxWaves, Is.EqualTo(5));
            Assert.That(context.waveCountBounds.Length, Is.EqualTo(5));
            Assert.That(context.contentHash, Has.Length.EqualTo(64));
            Assert.That(PcgCommands.GetGenerationContext().contentHash, Is.EqualTo(context.contentHash));
        }

        [Test]
        public void NameFilterUsesCopiedRequestAndChangesFingerprint()
        {
            var request = new GenerationContextRequest { monsterNameContains = "  快速  " };
            var filtered = PcgCommands.GetGenerationContext(request);
            Assert.That(filtered.monsters.Select(m => m.id), Is.EqualTo(new[] { 1002 }));
            Assert.That(filtered.contentHash, Is.Not.EqualTo(PcgCommands.GetGenerationContext().contentHash));
            Assert.That(request.monsterNameContains, Is.EqualTo("  快速  "));
            request.monsterNameContains = "普通";
            Assert.That(filtered.request.monsterNameContains, Is.EqualTo("快速"));
        }

        [Test]
        public void UnmatchedFilterReturnsEmptyCatalogWithWarning()
        {
            var context = PcgCommands.GetGenerationContext(new GenerationContextRequest { monsterNameContains = "不存在的怪物类别" });
            Assert.That(context.monsters, Is.Empty);
            Assert.That(context.warnings, Has.Length.EqualTo(1));
        }

        [TestCase("Assets/ArenaDemo/Config/DoesNotExist.asset")]
        [TestCase("../Outside.asset")]
        public void InvalidConfigPathIsRejected(string path)
        {
            Assert.Throws<ArgumentException>(() => PcgCommands.GetGenerationContext(new GenerationContextRequest { levelConfigPath = path }));
        }
    }
}
