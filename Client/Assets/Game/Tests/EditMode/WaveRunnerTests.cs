using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class WaveRunnerTests
    {
        private static WaveDefinition Wave(float startTime, string enemyId = "dummy", int count = 1,
            float interval = 0f, float startDelay = 0f)
        {
            return new WaveDefinition(startTime, new[] { new WaveSpawnEntry(enemyId, 0, count, interval, startDelay) });
        }

        private static WaveDefinition EmptyWave(float startTime)
        {
            return new WaveDefinition(startTime, Array.Empty<WaveSpawnEntry>());
        }

        [Test]
        public void Tick_OneLargeStepRaisesEventsInOrderAndUpdatesStateFirst()
        {
            var round = new RoundWaveDefinition(3f, 1, new[] { Wave(2f, "second", 2), Wave(1f, "first", 3, 2f) });
            var runner = new WaveRunner(round);
            var events = new List<string>();
            runner.WaveStarted += (sender, index) => events.Add($"wave {index}:{sender.CurrentWave}");
            runner.SpawnRequested += (sender, spawn) => events.Add($"{spawn.EnemyId} {sender.CurrentWave}:{sender.SpawnedCount}");
            runner.Finished += sender => events.Add($"done {sender.IsFinished}");

            runner.Tick(8f);

            CollectionAssert.AreEqual(new[]
            {
                "wave 0:1", "first 1:1", "wave 1:2", "second 2:2", "second 2:3", "first 2:4", "first 2:5", "done True",
            }, events);
            Assert.AreEqual(8f, runner.Elapsed);
            Assert.AreEqual(3f, runner.Duration);
            Assert.AreEqual(2, runner.WaveCount);
            Assert.AreEqual(5, runner.TotalSpawnCount);
            Assert.IsTrue(runner.IsFinished);
        }

        [Test]
        public void Tick_StartsEachWaveBeforeItsOwnSpawnsWhenTimesTie()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(0f), Wave(0f) }));
            var events = new List<string>();
            runner.WaveStarted += (_, index) => events.Add($"start {index}");
            runner.SpawnRequested += (_, spawn) => events.Add($"spawn {spawn.WaveIndex}");

            runner.Tick(0.01f);

            CollectionAssert.AreEqual(new[] { "start 0", "spawn 0", "start 1", "spawn 1" }, events);
        }

        [Test]
        public void Tick_StartsOnlyEmptyWaveBeforeFinishing()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { EmptyWave(0f) }));
            var events = new List<string>();
            runner.WaveStarted += (_, index) => events.Add($"start {index}");
            runner.Finished += sender => events.Add($"done {sender.IsFinished}");

            Assert.IsFalse(runner.IsFinished);
            runner.Tick(1f);
            runner.Tick(1f);

            CollectionAssert.AreEqual(new[] { "start 0", "done True" }, events);
            Assert.AreEqual(0, runner.SpawnedCount);
        }

        [Test]
        public void Tick_WaitsForTrailingEmptyWaveAfterLastSpawn()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(1f), EmptyWave(2f) }));
            var events = new List<string>();
            runner.WaveStarted += (_, index) => events.Add($"start {index}");
            runner.SpawnRequested += (_, spawn) => events.Add($"spawn {spawn.WaveIndex}");
            runner.Finished += sender => events.Add($"done {sender.IsFinished}");

            runner.Tick(1f);

            CollectionAssert.AreEqual(new[] { "start 0", "spawn 0" }, events);
            Assert.IsFalse(runner.IsFinished);

            runner.Tick(1f);

            CollectionAssert.AreEqual(new[] { "start 0", "spawn 0", "start 1", "done True" }, events);
        }

        [Test]
        public void Tick_StartsAnEmptyWaveBetweenWavesWithSpawns()
        {
            var round = new RoundWaveDefinition(3f, 1, new[] { Wave(1f), EmptyWave(2f), Wave(3f) });
            var runner = new WaveRunner(round);
            var events = new List<string>();
            runner.WaveStarted += (_, index) => events.Add($"start {index}");
            runner.SpawnRequested += (_, spawn) => events.Add($"spawn {spawn.WaveIndex}");
            runner.Finished += _ => events.Add("done");

            runner.Tick(3f);

            CollectionAssert.AreEqual(new[] { "start 0", "spawn 0", "start 1", "start 2", "spawn 2", "done" }, events);
        }

        [Test]
        public void Tick_UsesWaveStartTimeEvenWhenFirstSpawnIsDelayed()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(4f, 1, new[] { Wave(1f, startDelay: 2f) }));
            var started = new List<int>();
            runner.WaveStarted += (_, index) => started.Add(index);

            runner.Tick(0.5f);
            Assert.AreEqual(0, runner.CurrentWave);
            Assert.IsEmpty(started);

            runner.Tick(0.5f);
            Assert.AreEqual(1, runner.CurrentWave);
            Assert.AreEqual(0, runner.SpawnedCount);
            CollectionAssert.AreEqual(new[] { 0 }, started);

            runner.Tick(2f);
            Assert.AreEqual(1, runner.SpawnedCount);
            CollectionAssert.AreEqual(new[] { 0 }, started);
        }

        [Test]
        public void Tick_AccumulatesStepsTooSmallToAddToFloatElapsed()
        {
            const float tinyStep = 1f / 134217728f;
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(1f + tinyStep * 128) }));
            runner.Tick(1f);

            for (var index = 0; index < 64; index++)
            {
                runner.Tick(tinyStep);
            }

            Assert.AreEqual(0, runner.SpawnedCount);

            for (var index = 0; index < 64; index++)
            {
                runner.Tick(tinyStep);
            }

            Assert.AreEqual(1f + tinyStep * 128, runner.Elapsed);
            Assert.AreEqual(1, runner.SpawnedCount);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.NegativeInfinity)]
        [TestCase(float.PositiveInfinity)]
        public void Tick_IgnoresInvalidDelta(float deltaTime)
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(0f) }));
            runner.WaveStarted += (_, _) => Assert.Fail("유효한 시간이 흐르기 전에 웨이브가 시작됐다.");
            runner.SpawnRequested += (_, _) => Assert.Fail("유효한 시간이 흐르기 전에 적 생성이 요청됐다.");

            runner.Tick(deltaTime);

            Assert.AreEqual(0f, runner.Elapsed);
            Assert.AreEqual(0, runner.CurrentWave);
            Assert.AreEqual(0, runner.SpawnedCount);
            Assert.IsFalse(runner.IsFinished);
        }

        [Test]
        public void Tick_IgnoresReentryFromAllThreeEvents()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(4f, 1, new[] { Wave(1f), Wave(3f) }));
            runner.WaveStarted += (sender, _) => sender.Tick(99f);
            runner.SpawnRequested += (sender, _) => sender.Tick(99f);
            runner.Finished += sender => sender.Tick(99f);

            runner.Tick(1f);
            Assert.AreEqual(1f, runner.Elapsed);
            Assert.AreEqual(1, runner.SpawnedCount);

            runner.Tick(2f);
            Assert.AreEqual(3f, runner.Elapsed);
            Assert.AreEqual(2, runner.SpawnedCount);
            Assert.IsTrue(runner.IsFinished);
        }

        [Test]
        public void Tick_SpawnListenerExceptionConsumesRequestAndLaterTickResumes()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(1f, count: 3) }));
            var received = new List<int>();
            var failure = new InvalidOperationException();
            runner.SpawnRequested += (sender, _) =>
            {
                received.Add(sender.SpawnedCount);
                if (sender.SpawnedCount == 1)
                {
                    throw failure;
                }
            };

            Assert.AreSame(failure, Assert.Throws<InvalidOperationException>(() => runner.Tick(1f)));
            Assert.AreEqual(1f, runner.Elapsed);
            Assert.AreEqual(1, runner.CurrentWave);
            Assert.AreEqual(1, runner.SpawnedCount);
            Assert.IsFalse(runner.IsFinished);

            runner.Tick(0.01f);

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, received);
            Assert.IsTrue(runner.IsFinished);
        }

        [Test]
        public void Tick_StartListenerExceptionConsumesStartButDoesNotConsumeAnUnsentSpawn()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(1f) }));
            var failure = new InvalidOperationException();
            runner.WaveStarted += (_, _) => throw failure;

            Assert.AreSame(failure, Assert.Throws<InvalidOperationException>(() => runner.Tick(1f)));
            Assert.AreEqual(1, runner.CurrentWave);
            Assert.AreEqual(0, runner.SpawnedCount);

            runner.Tick(0.01f);

            Assert.AreEqual(1, runner.SpawnedCount);
            Assert.IsTrue(runner.IsFinished);
        }

        [Test]
        public void Tick_LastSpawnExceptionStillFinishesAndPreservesFirstException()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(0f) }));
            var failure = new InvalidOperationException();
            var finishes = 0;
            runner.SpawnRequested += (_, _) => throw failure;
            runner.Finished += sender =>
            {
                Assert.IsTrue(sender.IsFinished);
                finishes++;
                throw new ArgumentException();
            };

            Assert.AreSame(failure, Assert.Throws<InvalidOperationException>(() => runner.Tick(1f)));
            Assert.AreEqual(1, runner.SpawnedCount);
            Assert.IsTrue(runner.IsFinished);

            runner.Tick(1f);

            Assert.AreEqual(1, finishes);
            Assert.AreEqual(2f, runner.Elapsed);
        }

        [Test]
        public void Tick_LastEmptyWaveStartExceptionStillFinishesOnce()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(1f), EmptyWave(2f) }));
            var failure = new InvalidOperationException();
            var events = new List<string>();
            runner.WaveStarted += (_, index) =>
            {
                events.Add($"start {index}");
                if (index == 1)
                {
                    throw failure;
                }
            };
            runner.SpawnRequested += (_, spawn) => events.Add($"spawn {spawn.WaveIndex}");
            runner.Finished += sender => events.Add($"done {sender.IsFinished}");

            Assert.AreSame(failure, Assert.Throws<InvalidOperationException>(() => runner.Tick(2f)));
            runner.Tick(1f);

            CollectionAssert.AreEqual(new[] { "start 0", "spawn 0", "start 1", "done True" }, events);
        }

        [Test]
        public void Tick_EmptyScheduleFinishesOnce()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, Array.Empty<WaveDefinition>()));
            var finishes = 0;
            runner.Finished += _ => finishes++;

            Assert.IsTrue(runner.IsFinished);
            runner.Tick(0f);
            Assert.AreEqual(0, finishes);

            runner.Tick(1f);
            runner.Tick(1f);

            Assert.AreEqual(1, finishes);
        }

        [Test]
        public void Tick_FiniteInputsCanReachSpawnTimesBeyondFloatRange()
        {
            var wave = Wave(float.MaxValue, count: 2, interval: float.MaxValue, startDelay: float.MaxValue);
            var round = new RoundWaveDefinition(float.MaxValue, 1, new[] { wave });
            var runner = new WaveRunner(round);

            Assert.AreEqual(1, WaveSchedule.Validate(round).Count);
            runner.Tick(float.MaxValue);
            Assert.AreEqual(0, runner.SpawnedCount);

            runner.Tick(float.MaxValue);
            Assert.AreEqual(1, runner.SpawnedCount);

            runner.Tick(float.MaxValue);
            Assert.AreEqual(2, runner.SpawnedCount);
            Assert.IsTrue(runner.IsFinished);
        }
    }
}
