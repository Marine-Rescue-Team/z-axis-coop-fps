using System;
using System.Linq;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class WaveScheduleTests
    {
        [Test]
        public void Build_OrdersByTimeThenWaveThenEntryThenSpawnIndex()
        {
            var early = new WaveDefinition(1f, new[] { new WaveSpawnEntry("early", 2, 2, 1f, 0f) });
            var firstAtTwo = new WaveDefinition(2f, new[]
            {
                new WaveSpawnEntry("cycle", WaveSpawnEntry.AllEntrances, 4, 0f, 0f),
                new WaveSpawnEntry("fixed", 1, 1, 0f, 0f),
            });
            var secondAtTwo = new WaveDefinition(2f, new[] { new WaveSpawnEntry("last", 2, 1, 0f, 0f) });
            var round = new RoundWaveDefinition(5f, 3, new[] { firstAtTwo, early, secondAtTwo });

            var spawns = WaveSchedule.Build(round);

            CollectionAssert.AreEqual(new[] { 1f, 2f, 2f, 2f, 2f, 2f, 2f, 2f }, spawns.Select(spawn => spawn.Time));
            CollectionAssert.AreEqual(new[] { 0, 0, 1, 1, 1, 1, 1, 2 }, spawns.Select(spawn => spawn.WaveIndex));
            CollectionAssert.AreEqual(new[] { "early", "early", "cycle", "cycle", "cycle", "cycle", "fixed", "last" },
                spawns.Select(spawn => spawn.EnemyId));
            CollectionAssert.AreEqual(new[] { 2, 2, 0, 1, 2, 0, 1, 2 }, spawns.Select(spawn => spawn.Entrance));
        }

        [Test]
        public void Build_CyclesEntrancesFromZeroForEachEntryAndAppliesStartDelay()
        {
            var wave = new WaveDefinition(1f, new[]
            {
                new WaveSpawnEntry("first", WaveSpawnEntry.AllEntrances, 3, 0.5f, 0.5f),
                new WaveSpawnEntry("second", WaveSpawnEntry.AllEntrances, 2, 0f, 2f),
            });

            var spawns = WaveSchedule.Build(new RoundWaveDefinition(3f, 2, new[] { wave }));

            CollectionAssert.AreEqual(new[] { 0, 1, 0, 0, 1 }, spawns.Select(spawn => spawn.Entrance));
            CollectionAssert.AreEqual(new[] { 1.5f, 2f, 2.5f, 3f, 3f }, spawns.Select(spawn => spawn.Time));
        }

        [Test]
        public void Validate_AcceptsLastEntranceAndExactlyTheRoundEnd()
        {
            var wave = new WaveDefinition(1f, new[] { new WaveSpawnEntry("dummy", 2, 2, 0.5f, 0.5f) });

            Assert.IsEmpty(WaveSchedule.Validate(new RoundWaveDefinition(2f, 3, new[] { wave })));
        }

        [Test]
        public void Validate_FindsEmptyWavesAndEntriesWithInvalidEntranceOrLateSpawn()
        {
            var populated = new WaveDefinition(0f, new[]
            {
                new WaveSpawnEntry("valid", 1, 1, 0f, 0f),
                new WaveSpawnEntry("wrong-entrance", 2, 1, 0f, 0f),
                new WaveSpawnEntry("late", WaveSpawnEntry.AllEntrances, 3, 1f, 0f),
            });
            var empty = new WaveDefinition(1f, Array.Empty<WaveSpawnEntry>());
            var round = new RoundWaveDefinition(1.5f, 2, new[] { empty, populated });

            var problems = WaveSchedule.Validate(round);

            CollectionAssert.AreEqual(new[] { 0, 0, 1 }, problems.Select(problem => problem.WaveIndex));
            CollectionAssert.AreEqual(new[] { 1, 2, -1 }, problems.Select(problem => problem.EntryIndex));
            Assert.IsTrue(problems.All(problem => !string.IsNullOrWhiteSpace(problem.Message)));
            Assert.AreEqual(5, WaveSchedule.Build(round).Count);
        }

        [Test]
        public void Validate_ReportsRoundWithoutWaves()
        {
            var round = new RoundWaveDefinition(1f, 1, Array.Empty<WaveDefinition>());

            var problems = WaveSchedule.Validate(round);

            Assert.IsEmpty(WaveSchedule.Build(round));
            Assert.AreEqual(1, problems.Count);
            Assert.AreEqual(-1, problems[0].WaveIndex);
            Assert.AreEqual(-1, problems[0].EntryIndex);
        }

        [Test]
        public void BuildAndValidate_RejectNullRound()
        {
            Assert.Throws<ArgumentNullException>(() => WaveSchedule.Build(null));
            Assert.Throws<ArgumentNullException>(() => WaveSchedule.Validate(null));
        }
    }
}
