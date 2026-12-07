using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class WaveDefinitionTests
    {
        [Test]
        public void SpawnEntry_AcceptsZeroTimesAndAllEntrances()
        {
            var entry = new WaveSpawnEntry("dummy", WaveSpawnEntry.AllEntrances, 1, 0f, 0f);

            Assert.AreEqual("dummy", entry.EnemyId);
            Assert.AreEqual(-1, entry.Entrance);
            Assert.AreEqual(1, entry.Count);
            Assert.AreEqual(0f, entry.Interval);
            Assert.AreEqual(0f, entry.StartDelay);
        }

        [Test]
        public void SpawnEntry_RejectsMissingIdsAndOutOfRangeCountsAndEntrances()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveSpawnEntry(null, 0, 1, 0f, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveSpawnEntry("", 0, 1, 0f, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveSpawnEntry(" ", 0, 1, 0f, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveSpawnEntry("dummy", -2, 1, 0f, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveSpawnEntry("dummy", 0, 0, 0f, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveSpawnEntry("dummy", 0, -1, 0f, 0f));
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.NegativeInfinity)]
        [TestCase(float.PositiveInfinity)]
        public void Definitions_RejectInvalidTimes(float time)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveSpawnEntry("dummy", 0, 1, time, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveSpawnEntry("dummy", 0, 1, 0f, time));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveDefinition(time, Array.Empty<WaveSpawnEntry>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundWaveDefinition(time, 1, Array.Empty<WaveDefinition>()));
        }

        [Test]
        public void RoundDefinition_RequiresPositiveDurationAndAtLeastOneEntrance()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundWaveDefinition(0f, 1, Array.Empty<WaveDefinition>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundWaveDefinition(1f, 0, Array.Empty<WaveDefinition>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundWaveDefinition(1f, -1, Array.Empty<WaveDefinition>()));
            Assert.DoesNotThrow(() => new RoundWaveDefinition(float.Epsilon, 1, Array.Empty<WaveDefinition>()));
        }

        [Test]
        public void Definitions_RejectNullCollectionsAndElements()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveDefinition(0f, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveDefinition(0f, new WaveSpawnEntry[] { null }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundWaveDefinition(1f, 1, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundWaveDefinition(1f, 1, new WaveDefinition[] { null }));
        }

        [Test]
        public void Definitions_CopyListsAndSortWavesStably()
        {
            var entry = new WaveSpawnEntry("dummy", 0, 1, 0f, 0f);
            var entries = new[] { entry };
            var late = new WaveDefinition(3f, entries);
            var first = new WaveDefinition(0f, entries);
            var second = new WaveDefinition(0f, entries);
            var waves = new List<WaveDefinition> { late, first, second };
            var round = new RoundWaveDefinition(5f, 2, waves);

            entries[0] = null;
            waves.Clear();

            Assert.AreEqual(5f, round.Duration);
            Assert.AreEqual(2, round.EntranceCount);
            Assert.AreSame(entry, first.Entries[0]);
            CollectionAssert.AreEqual(new[] { first, second, late }, round.Waves);
            Assert.Throws<NotSupportedException>(() => ((IList<WaveSpawnEntry>)first.Entries)[0] = null);
            Assert.Throws<NotSupportedException>(() => ((IList<WaveDefinition>)round.Waves)[0] = null);
        }
    }
}
