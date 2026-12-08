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

        // ---- 반복(M1 빌드: 일반 구간이 끝나면 같은 라운드를 처음부터) ----

        private static List<string> Record(WaveRunner runner)
        {
            var events = new List<string>();
            runner.WaveStarted += (sender, index) => events.Add($"start {index} c{sender.Cycle} {sender.Elapsed}");
            runner.SpawnRequested += (sender, spawn) => events.Add($"spawn {spawn.EnemyId} c{sender.Cycle} {sender.Elapsed}");
            runner.Finished += sender => events.Add($"done c{sender.Cycle} {sender.Elapsed}");
            runner.Repeated += (sender, cycle) => events.Add($"repeat {cycle} {sender.Elapsed}");
            return events;
        }

        [Test]
        public void Repeat_IsOffByDefault()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(1f) }));
            var repeats = 0;
            runner.Repeated += (_, _) => repeats++;

            runner.Tick(1f);
            runner.Tick(5f);

            Assert.IsFalse(runner.Repeat);
            Assert.AreEqual(0, runner.Cycle);
            Assert.AreEqual(0, repeats);
            Assert.AreEqual(1, runner.SpawnedCount);
            Assert.AreEqual(6f, runner.Elapsed);
            Assert.AreEqual(6f, runner.TotalElapsed);
        }

        [Test]
        public void Repeat_RestartsWhenLastSpawnIsRequestedAndCarriesLeftoverTime()
        {
            // 회차 길이는 마지막 생성 시각 3초. 웨이브 1은 1초에 시작하므로 다음 회차의 첫 적은 끝난 뒤 1초에 나온다.
            var round = new RoundWaveDefinition(5f, 1, new[] { Wave(1f, "a", 2, 2f) });
            var runner = new WaveRunner(round) { Repeat = true };
            var events = Record(runner);

            runner.Tick(3.5f);

            CollectionAssert.AreEqual(new[]
            {
                "start 0 c0 3.5", "spawn a c0 3.5", "spawn a c0 3.5", "done c0 3.5", "repeat 1 0.5",
            }, events);
            Assert.AreEqual(1, runner.Cycle);
            Assert.AreEqual(0, runner.CurrentWave);
            Assert.AreEqual(0, runner.SpawnedCount);
            Assert.IsFalse(runner.IsFinished);
            Assert.AreEqual(0.5f, runner.Elapsed);
            Assert.AreEqual(3.5f, runner.TotalElapsed);

            events.Clear();
            runner.Tick(0.25f);
            Assert.IsEmpty(events);

            runner.Tick(0.25f);
            CollectionAssert.AreEqual(new[] { "start 0 c1 1", "spawn a c1 1" }, events);

            events.Clear();
            runner.Tick(2f);
            CollectionAssert.AreEqual(new[] { "spawn a c1 3", "done c1 3", "repeat 2 0" }, events);
            Assert.AreEqual(6f, runner.TotalElapsed);
        }

        [Test]
        public void Repeat_LeftoverTimeRunsNewCycleEventsInSameTick()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(0f, "a"), Wave(1f, "b") }))
            {
                Repeat = true,
            };
            var events = Record(runner);

            runner.Tick(1.5f);

            CollectionAssert.AreEqual(new[]
            {
                "start 0 c0 1.5", "spawn a c0 1.5", "start 1 c0 1.5", "spawn b c0 1.5", "done c0 1.5",
                "repeat 1 0.5", "start 0 c1 0.5", "spawn a c1 0.5",
            }, events);
            Assert.AreEqual(1, runner.CurrentWave);
            Assert.AreEqual(1, runner.SpawnedCount);
        }

        [Test]
        public void Repeat_CycleEndsAtTrailingEmptyWaveStart()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(3f, 1, new[] { Wave(1f), EmptyWave(3f) }))
            {
                Repeat = true,
            };
            var repeatedAt = new List<float>();
            runner.Repeated += (sender, _) => repeatedAt.Add(sender.TotalElapsed);

            runner.Tick(2f);
            Assert.IsEmpty(repeatedAt);

            runner.Tick(1f);
            CollectionAssert.AreEqual(new[] { 3f }, repeatedAt);
            Assert.AreEqual(0f, runner.Elapsed);
        }

        [Test]
        public void Repeat_RestartsAtMostOncePerTickAndKeepsUnusedTime()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(1f) })) { Repeat = true };
            var events = Record(runner);

            runner.Tick(3.5f);

            // 두 번째 회차도 이 Tick 안에 끝나지만, 다시 도는 것은 다음 Tick으로 미룬다.
            CollectionAssert.AreEqual(new[]
            {
                "start 0 c0 3.5", "spawn dummy c0 3.5", "done c0 3.5", "repeat 1 2.5",
                "start 0 c1 2.5", "spawn dummy c1 2.5", "done c1 2.5",
            }, events);
            Assert.AreEqual(1, runner.Cycle);
            Assert.IsTrue(runner.IsFinished);

            events.Clear();
            runner.Tick(0.5f);

            CollectionAssert.AreEqual(new[] { "repeat 2 2", "start 0 c2 2", "spawn dummy c2 2", "done c2 2" }, events);
            Assert.AreEqual(4f, runner.TotalElapsed);
        }

        [Test]
        public void Repeat_ZeroLengthRoundRestartsOncePerTick()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(0f, count: 2) })) { Repeat = true };
            var spawns = 0;
            var finishes = 0;
            runner.SpawnRequested += (_, _) => spawns++;
            runner.Finished += _ => finishes++;

            runner.Tick(1f);
            Assert.AreEqual(1, runner.Cycle);
            Assert.AreEqual(4, spawns);
            Assert.AreEqual(2, finishes);

            runner.Tick(1f);
            Assert.AreEqual(2, runner.Cycle);
            Assert.AreEqual(6, spawns);
            Assert.AreEqual(3, finishes);
        }

        [Test]
        public void Repeat_EmptyScheduleRestartsOncePerTick()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, Array.Empty<WaveDefinition>())) { Repeat = true };
            var events = Record(runner);

            runner.Tick(1f);
            runner.Tick(1f);

            CollectionAssert.AreEqual(new[] { "done c0 1", "repeat 1 1", "done c1 1", "repeat 2 2", "done c2 2" }, events);
        }

        [Test]
        public void Repeat_HugeDeltaDoesNotHang()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(0.5f, count: 3, interval: 0.25f) }))
            {
                Repeat = true,
            };
            var spawns = 0;
            runner.SpawnRequested += (_, _) => spawns++;

            runner.Tick(float.MaxValue);

            Assert.AreEqual(1, runner.Cycle);
            Assert.AreEqual(6, spawns);
        }

        [Test]
        public void Repeat_TurnedOffMidCycleFinishesLikeBefore()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(1f, count: 2, interval: 1f) }))
            {
                Repeat = true,
            };
            var finishes = 0;
            runner.Finished += _ => finishes++;

            runner.Tick(1f);
            runner.Repeat = false;
            runner.Tick(5f);
            runner.Tick(5f);

            Assert.AreEqual(0, runner.Cycle);
            Assert.AreEqual(1, finishes);
            Assert.AreEqual(2, runner.SpawnedCount);
            Assert.IsTrue(runner.IsFinished);
        }

        [Test]
        public void Repeat_FinishedListenerCanStopRepetition()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(1f) })) { Repeat = true };
            var repeats = 0;
            runner.Finished += sender => sender.Repeat = false;
            runner.Repeated += (_, _) => repeats++;

            runner.Tick(2f);
            runner.Tick(2f);

            Assert.AreEqual(0, repeats);
            Assert.AreEqual(0, runner.Cycle);
            Assert.IsTrue(runner.IsFinished);
        }

        [Test]
        public void Repeat_TurnedOnAfterFinishRestartsOnNextTick()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(1f) }));
            var events = Record(runner);
            runner.Tick(1.5f);
            runner.Repeat = true;
            runner.Tick(0.5f);

            CollectionAssert.AreEqual(new[]
            {
                "start 0 c0 1.5", "spawn dummy c0 1.5", "done c0 1.5", "repeat 1 1", "start 0 c1 1", "spawn dummy c1 1",
                "done c1 1",
            }, events);
        }

        [Test]
        public void Repeat_IgnoresReentryFromRepeatedEvent()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(2f, 1, new[] { Wave(1f) })) { Repeat = true };
            runner.Repeated += (sender, _) => sender.Tick(99f);

            runner.Tick(1.5f);

            Assert.AreEqual(1, runner.Cycle);
            Assert.AreEqual(0.5f, runner.Elapsed);
            Assert.AreEqual(1.5f, runner.TotalElapsed);
            Assert.AreEqual(0, runner.SpawnedCount);
        }

        [Test]
        public void Repeat_LastSpawnExceptionFinishesCycleAndRestartsOnNextTick()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(1f) })) { Repeat = true };
            var failure = new InvalidOperationException();
            var events = Record(runner);
            runner.SpawnRequested += (sender, _) =>
            {
                if (sender.Cycle == 0)
                {
                    throw failure;
                }
            };

            Assert.AreSame(failure, Assert.Throws<InvalidOperationException>(() => runner.Tick(1.5f)));
            CollectionAssert.AreEqual(new[] { "start 0 c0 1.5", "spawn dummy c0 1.5", "done c0 1.5" }, events);
            Assert.AreEqual(0, runner.Cycle);

            events.Clear();
            runner.Tick(0.5f);

            // 처리하지 못한 시간도 잃지 않고 다음 회차로 넘어간다.
            CollectionAssert.AreEqual(new[] { "repeat 1 1", "start 0 c1 1", "spawn dummy c1 1", "done c1 1" }, events);
        }

        [Test]
        public void Repeat_FinishedExceptionDoesNotRepeatInSameTickOrNotifyTwice()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(1f, 1, new[] { Wave(1f) })) { Repeat = true };
            var failure = new InvalidOperationException();
            var finishes = 0;
            runner.Finished += sender =>
            {
                finishes++;
                if (sender.Cycle == 0)
                {
                    throw failure;
                }
            };

            Assert.AreSame(failure, Assert.Throws<InvalidOperationException>(() => runner.Tick(1f)));
            Assert.AreEqual(1, finishes);
            Assert.AreEqual(0, runner.Cycle);

            runner.Tick(0.5f);

            Assert.AreEqual(1, runner.Cycle);
            Assert.AreEqual(1, finishes);
            Assert.AreEqual(0.5f, runner.Elapsed);
        }

        [Test]
        public void Repeat_RepeatedExceptionKeepsNewCycleStateAndContinues()
        {
            var round = new RoundWaveDefinition(2f, 1, new[] { Wave(1f, count: 2, interval: 1f) });
            var runner = new WaveRunner(round) { Repeat = true };
            var failure = new InvalidOperationException();
            runner.Repeated += (sender, cycle) =>
            {
                Assert.AreEqual(0, sender.CurrentWave);
                Assert.AreEqual(0, sender.SpawnedCount);
                Assert.AreEqual(cycle, sender.Cycle);
                throw failure;
            };

            Assert.AreSame(failure, Assert.Throws<InvalidOperationException>(() => runner.Tick(2.5f)));
            Assert.AreEqual(1, runner.Cycle);
            Assert.AreEqual(0, runner.SpawnedCount);
            Assert.AreEqual(0.5f, runner.Elapsed);

            runner.Tick(0.5f);

            Assert.AreEqual(1, runner.SpawnedCount);
            Assert.AreEqual(1, runner.Cycle);
        }
    }
}
