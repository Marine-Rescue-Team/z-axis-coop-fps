using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>한 판의 라운드 진행(#196): 일반 구간 → 보스 구간 → 2초 전환 → 다음 라운드, 최종전 처치 → 승리.</summary>
    public class RoundFlowTests
    {
        private const int BaseDurability = 5000;

        // 웨이브 1개, 1초 간격으로 spawnCount마리. 마지막 적은 (spawnCount - 1)초에 나온다.
        private static RoundWaveDefinition Waves(int spawnCount = 1, float interval = 1f)
        {
            return new RoundWaveDefinition(60f, 3, new[]
            {
                new WaveDefinition(0f, new[] { new WaveSpawnEntry("mob", 0, spawnCount, interval, 0f) }),
            });
        }

        private static RoundPlan Round(int bossCount, int spawnCount = 1)
        {
            var bosses = Enumerable.Range(0, bossCount).Select(index => new BossSpawn($"boss{index}", index)).ToArray();
            return new RoundPlan(Waves(spawnCount), bosses);
        }

        /// <summary>기획서의 세 라운드: 보스 1, 보스 1, 최종전 보스 3.</summary>
        private static RoundFlow ThreeRounds(int spawnCount = 1)
        {
            return new RoundFlow(new[] { Round(1, spawnCount), Round(1, spawnCount), Round(3, spawnCount) });
        }

        /// <summary>보스 요청마다 유닛을 만들어 추적시키는 내보내는 쪽 대역.</summary>
        private sealed class FakeSpawner
        {
            public readonly List<Unit> Bosses = new List<Unit>();
            public readonly List<string> Events = new List<string>();
            private readonly UnitRegistry registry;

            public FakeSpawner(RoundFlow flow, UnitRegistry registry)
            {
                this.registry = registry;
                flow.SectionChanged += source => Events.Add($"{source.Round} {source.Section}");
                flow.BossSpawnRequested += (source, boss) =>
                {
                    Events.Add($"boss {boss.EnemyId}@{boss.Entrance}");
                    var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
                    Bosses.Add(unit);
                    Assert.That(source.TrackBoss(unit), Is.True);
                };
                Subscribe(flow.Waves);
                // 새 라운드, 또는 보스 구간 구성이 있는 보스 구간(#254)이 시작되면 Waves가 바뀐다.
                flow.SectionChanged += source =>
                {
                    if (!ReferenceEquals(source.Waves, subscribed))
                    {
                        Subscribe(source.Waves);
                    }
                };
            }

            private WaveRunner subscribed;

            public int MobCount { get; private set; }

            public int CountSpawns(string enemyId)
            {
                return Events.Count(item => item == $"spawn {enemyId}");
            }

            private void Subscribe(WaveRunner runner)
            {
                subscribed = runner;
                runner.SpawnRequested += (_, spawn) =>
                {
                    MobCount++;
                    Events.Add($"spawn {spawn.EnemyId}");
                    registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
                };
            }

            public void KillAliveBosses()
            {
                foreach (var boss in Bosses.Where(boss => boss.State == UnitLifeState.Alive))
                {
                    boss.TakeDamage(Damage(boss.MaxHealth));
                }
            }
        }

        private static DamageInfo Damage(int amount)
        {
            return new DamageInfo(amount, DamageKind.NormalAttack);
        }

        /// <summary>지금 라운드의 일반 구간과 보스 구간을 끝내고 전환까지 보낸다(일반 적 1마리 기준).</summary>
        private static void ClearRound(RoundFlow flow, FakeSpawner spawner)
        {
            flow.Tick(0.5f);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            spawner.KillAliveBosses();
            flow.Tick(0.5f);
        }

        [Test]
        public void Constructor_StartsAtRoundOneNormal()
        {
            var flow = ThreeRounds();

            Assert.That(flow.Round, Is.EqualTo(1));
            Assert.That(flow.RoundCount, Is.EqualTo(3));
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Normal));
            Assert.That(flow.IsFinalRound, Is.False);
            Assert.That(flow.IsCleared, Is.False);
            Assert.That(flow.Waves, Is.Not.Null);
            Assert.That(flow.TransitionRemaining, Is.Zero);
        }

        [Test]
        public void Constructor_RejectsEmptyOrNullRounds()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundFlow(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundFlow(Array.Empty<RoundPlan>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundFlow(new[] { Round(1), null }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BossSpawn(" ", 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BossSpawn("boss", -1));
        }

        [Test]
        public void SectionsFollowDesignOrderAcrossThreeRounds()
        {
            var flow = ThreeRounds();
            var spawner = new FakeSpawner(flow, new UnitRegistry());

            for (var round = 1; round <= 2; round++)
            {
                ClearRound(flow, spawner);
                Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
                flow.Tick(RoundFlow.TransitionDuration);
                Assert.That(flow.Round, Is.EqualTo(round + 1));
            }

            Assert.That(flow.IsFinalRound, Is.True);
            ClearRound(flow, spawner);

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Cleared));
            Assert.That(flow.IsCleared, Is.True);
            CollectionAssert.AreEqual(new[]
            {
                "spawn mob", "1 Boss", "boss boss0@0", "1 Transition",
                "2 Normal", "spawn mob", "2 Boss", "boss boss0@0", "2 Transition",
                "3 Normal", "spawn mob", "3 Boss", "boss boss0@0", "boss boss1@1", "boss boss2@2", "3 Cleared",
            }, spawner.Events);
        }

        [Test]
        public void Boss_AppearsOnlyAfterAllNormalSpawnsAreOut()
        {
            var flow = new RoundFlow(new[] { Round(1, spawnCount: 3), Round(1) });
            var spawner = new FakeSpawner(flow, new UnitRegistry());

            flow.Tick(0.5f);
            flow.Tick(1f);

            Assert.That(spawner.MobCount, Is.EqualTo(2));
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Normal));
            Assert.That(spawner.Bosses, Is.Empty);

            // 마지막 일반 적이 나온 그 Tick에 보스 구간이 되고, 보스는 마지막 일반 적 뒤에 나온다.
            flow.Tick(1f);

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(spawner.Bosses, Has.Count.EqualTo(1));
            CollectionAssert.AreEqual(new[] { "spawn mob", "spawn mob", "spawn mob", "1 Boss", "boss boss0@0" }, spawner.Events);
        }

        [Test]
        public void BossSection_EndsOnlyWhenEveryTrackedBossIsDownOrRemoved()
        {
            var flow = new RoundFlow(new[] { Round(3) });
            var spawner = new FakeSpawner(flow, new UnitRegistry());
            flow.Tick(0.5f);
            Assert.That(flow.BossCount, Is.EqualTo(3));

            spawner.Bosses[0].TakeDamage(Damage(spawner.Bosses[0].MaxHealth));
            spawner.Bosses[1].Remove();
            flow.Tick(1f);

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(flow.AliveBossCount, Is.EqualTo(1));

            spawner.Bosses[2].TakeDamage(Damage(spawner.Bosses[2].MaxHealth));
            flow.Tick(1f);

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Cleared));
        }

        [Test]
        public void BossSection_WithNoTrackedBoss_EndsOnNextTick()
        {
            var flow = new RoundFlow(new[] { Round(0), Round(1) });

            flow.Tick(0.5f);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));

            flow.Tick(0.5f);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
        }

        [Test]
        public void TrackBoss_OutsideBossSectionOrTwice_IsIgnored()
        {
            var registry = new UnitRegistry();
            var flow = new RoundFlow(new[] { Round(0), Round(1) });
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);

            Assert.That(flow.TrackBoss(unit), Is.False);
            flow.Tick(0.5f);
            Assert.That(flow.TrackBoss(null), Is.False);
            Assert.That(flow.TrackBoss(unit), Is.True);
            Assert.That(flow.TrackBoss(unit), Is.False);
            Assert.That(flow.BossCount, Is.EqualTo(1));
        }

        [Test]
        public void Transition_LastsTwoSecondsThenStartsNextRoundWithNewWavesAndLeavesEnemiesAlone()
        {
            var registry = new UnitRegistry();
            var flow = ThreeRounds();
            var spawner = new FakeSpawner(flow, registry);
            var roundOneWaves = flow.Waves;
            ClearRound(flow, spawner);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(flow.TransitionRemaining, Is.EqualTo(2f));

            flow.Tick(1.5f);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(flow.TransitionRemaining, Is.EqualTo(0.5f));

            flow.Tick(0.25f);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(flow.Round, Is.EqualTo(1));
            Assert.That(flow.Waves, Is.SameAs(roundOneWaves));

            flow.Tick(0.25f);

            Assert.That(flow.Round, Is.EqualTo(2));
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Normal));
            Assert.That(flow.TransitionRemaining, Is.Zero);
            Assert.That(flow.Waves, Is.Not.SameAs(roundOneWaves));
            Assert.That(flow.Waves.SpawnedCount, Is.Zero);
            // 1라운드의 일반 적은 전환 동안에도 다음 라운드가 시작된 뒤에도 그대로 살아 있다.
            Assert.That(registry.CountAlive(Team.Enemy), Is.EqualTo(1));
        }

        [Test]
        public void Tick_IgnoresNonPositiveNaNAndInfinity()
        {
            var flow = ThreeRounds();

            flow.Tick(0f);
            flow.Tick(-1f);
            flow.Tick(float.NaN);
            flow.Tick(float.PositiveInfinity);

            Assert.That(flow.Waves.TotalElapsed, Is.Zero);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Normal));
        }

        [Test]
        public void Victory_AfterFinalSectionCleared_OnNextMatchTick()
        {
            var flow = new RoundFlow(new[] { Round(1), Round(3) });
            var match = new Match(BaseDurability, flow);
            var spawner = new FakeSpawner(flow, match.Registry);
            match.Start();

            ClearRound(flow, spawner);
            flow.Tick(RoundFlow.TransitionDuration);
            flow.Tick(0.5f);
            spawner.KillAliveBosses();
            match.Tick(0.1f);
            Assert.That(match.State, Is.EqualTo(MatchState.InProgress), "보스를 처치해도 라운드 진행이 확인하기 전에는 승리하지 않는다.");

            flow.Tick(0.1f);
            Assert.That(flow.IsCleared, Is.True);
            Assert.That(match.State, Is.EqualTo(MatchState.InProgress));

            match.Tick(0.1f);

            Assert.That(match.State, Is.EqualTo(MatchState.Won));
            Assert.That(match.EndReason, Is.EqualTo(MatchEndReason.Victory));
        }

        [Test]
        public void Victory_IsNotReachedByClearingEarlierRounds()
        {
            var flow = ThreeRounds();
            var match = new Match(BaseDurability, flow);
            var spawner = new FakeSpawner(flow, match.Registry);
            match.Start();

            ClearRound(flow, spawner);
            match.Tick(0.1f);

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(match.State, Is.EqualTo(MatchState.InProgress));
        }

        [Test]
        public void SimultaneousVictoryAndBaseDestroyed_IsDefeat()
        {
            var flow = new RoundFlow(new[] { Round(1) });
            var match = new Match(BaseDurability, flow);
            var spawner = new FakeSpawner(flow, match.Registry);
            match.Start();
            flow.Tick(0.5f);

            // 같은 프레임: 최종전 보스를 처치하고 라운드 진행이 확인한 뒤, Match.Tick 전에 거점이 무너진다.
            spawner.KillAliveBosses();
            flow.Tick(0.1f);
            Assert.That(flow.IsCleared, Is.True);
            match.Base.TakeDamage(Damage(BaseDurability));
            match.Tick(0.1f);

            Assert.That(match.State, Is.EqualTo(MatchState.Lost));
            Assert.That(match.EndReason, Is.EqualTo(MatchEndReason.BaseDestroyed));
        }

        // ---------- 처치하면 승리하는 보스(#296) ----------

        // 보스 셋(0초에 일반 적 1마리 뒤). victoryIndexes의 보스가 처치하면 승리하는 보스다.
        private static RoundPlan VictoryBossRound(RoundWaveDefinition bossWaves, params int[] victoryIndexes)
        {
            var bosses = Enumerable.Range(0, 3)
                .Select(index => new BossSpawn($"boss{index}", index, victoryIndexes.Contains(index))).ToArray();
            return new RoundPlan(Waves(), bosses, bossWaves);
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(Damage(unit.MaxHealth));
        }

        [Test]
        public void VictoryBossDown_InFinalRound_WinsWithOtherBossesAndEnemiesAlive()
        {
            var flow = new RoundFlow(new[] { VictoryBossRound(BossWaves(5), 1) });
            var match = new Match(BaseDurability, flow);
            var spawner = new FakeSpawner(flow, match.Registry);
            match.Start();
            flow.Tick(0.5f);
            flow.Tick(0.5f);
            Assume.That(spawner.CountSpawns("guard"), Is.EqualTo(1));

            Kill(spawner.Bosses[1]);
            flow.Tick(10f);
            match.Tick(0.1f);

            Assert.That(match.State, Is.EqualTo(MatchState.Won));
            Assert.That(match.EndReason, Is.EqualTo(MatchEndReason.Victory));
            // 남은 보스 둘과 일반 적 둘은 그대로이고, 보스 구간의 일반 적은 더 나오지 않는다.
            Assert.That(match.Registry.CountAlive(Team.Enemy), Is.EqualTo(4));
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(1));
        }

        [Test]
        public void OtherBossesDown_InFinalRound_DoNotWinUntilVictoryBossIsDown()
        {
            var flow = new RoundFlow(new[] { VictoryBossRound(null, 1) });
            var match = new Match(BaseDurability, flow);
            var spawner = new FakeSpawner(flow, match.Registry);
            match.Start();
            flow.Tick(0.5f);

            Kill(spawner.Bosses[0]);
            Kill(spawner.Bosses[2]);
            flow.Tick(0.1f);
            match.Tick(0.1f);

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(match.State, Is.EqualTo(MatchState.InProgress));

            Kill(spawner.Bosses[1]);
            flow.Tick(0.1f);
            match.Tick(0.1f);

            Assert.That(match.State, Is.EqualTo(MatchState.Won));
        }

        // 최종전이 아닌 라운드에서는 그 보스를 처치해도 나머지를 모두 처치해야 전환으로 간다.
        [Test]
        public void VictoryBossDown_InEarlierRound_StillNeedsEveryBossDown()
        {
            var flow = new RoundFlow(new[] { VictoryBossRound(null, 1), Round(1) });
            var spawner = new FakeSpawner(flow, new UnitRegistry());
            flow.Tick(0.5f);

            Kill(spawner.Bosses[1]);
            flow.Tick(0.1f);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));

            spawner.KillAliveBosses();
            flow.Tick(0.1f);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
        }

        // 내보내지 못한 보스는 추적되지 않는다. 처치하면 승리하는 보스가 나오지 못했으면 나온 보스를 모두 처치할 때 끝난다(판이 멈추지 않게).
        [Test]
        public void VictoryBossNotSpawned_ClearsWhenSpawnedBossesAreDown()
        {
            var registry = new UnitRegistry();
            var flow = new RoundFlow(new[] { VictoryBossRound(null, 1) });
            var tracked = new List<Unit>();
            flow.BossSpawnRequested += (source, boss) =>
            {
                if (!boss.WinsMatchOnDefeat)
                {
                    var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
                    tracked.Add(unit);
                    source.TrackBoss(unit);
                }
            };
            flow.Tick(0.5f);

            Kill(tracked[0]);
            flow.Tick(0.1f);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));

            Kill(tracked[1]);
            flow.Tick(0.1f);
            Assert.That(flow.IsCleared, Is.True);
        }

        // 같은 순간이면 패배: 처치 전, 처치와 라운드 진행 확인 사이, 확인과 Match.Tick 사이의 어느 때 패배 조건이 차도 패배다.
        [TestCase(0, MatchEndReason.BaseDestroyed)]
        [TestCase(1, MatchEndReason.BaseDestroyed)]
        [TestCase(2, MatchEndReason.BaseDestroyed)]
        [TestCase(0, MatchEndReason.AllPlayersDowned)]
        [TestCase(1, MatchEndReason.AllPlayersDowned)]
        [TestCase(2, MatchEndReason.AllPlayersDowned)]
        public void VictoryBossDown_AtSameMomentAsDefeat_IsDefeat(int defeatStep, MatchEndReason reason)
        {
            var flow = new RoundFlow(new[] { VictoryBossRound(null, 1) });
            var match = new Match(BaseDurability, flow);
            var spawner = new FakeSpawner(flow, match.Registry);
            var players = Enumerable.Range(0, 3)
                .Select(_ => match.AddPlayer(TestDefinitions.Boss(), Vector3.Zero)).ToArray();
            match.Start();
            flow.Tick(0.5f);

            void DefeatAt(int step)
            {
                if (step != defeatStep)
                {
                    return;
                }

                if (reason == MatchEndReason.BaseDestroyed)
                {
                    match.Base.TakeDamage(Damage(BaseDurability));
                }
                else
                {
                    Array.ForEach(players, Kill);
                }
            }

            DefeatAt(0);
            Kill(spawner.Bosses[1]);
            DefeatAt(1);
            flow.Tick(0.1f);
            Assert.That(flow.IsCleared, Is.True);
            DefeatAt(2);
            match.Tick(0.1f);

            Assert.That(match.State, Is.EqualTo(MatchState.Lost));
            Assert.That(match.EndReason, Is.EqualTo(reason));
        }

        [Test]
        public void SkipSection_InFinalBossSectionWithVictoryBoss_DownsAllBossesAndWins()
        {
            var flow = new RoundFlow(new[] { VictoryBossRound(null, 1) });
            var match = new Match(BaseDurability, flow);
            var spawner = new FakeSpawner(flow, match.Registry);
            match.Start();
            flow.SkipSection();

            Assert.That(flow.SkipSection(), Is.True);
            match.Tick(0.1f);

            Assert.That(spawner.Bosses.All(boss => boss.State == UnitLifeState.Downed), Is.True);
            Assert.That(match.State, Is.EqualTo(MatchState.Won));
        }

        [Test]
        public void SkipSection_AdvancesOneSectionEachTimeUpToVictory()
        {
            var flow = new RoundFlow(new[] { Round(1, spawnCount: 5), Round(3, spawnCount: 5) });
            var match = new Match(BaseDurability, flow);
            var spawner = new FakeSpawner(flow, match.Registry);
            match.Start();
            flow.Tick(0.5f);
            Assume.That(spawner.MobCount, Is.EqualTo(1));

            // 일반 구간 → 보스 구간: 남은 일반 적은 내보내지 않고 보스만 나온다.
            Assert.That(flow.SkipSection(), Is.True);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(spawner.Bosses, Has.Count.EqualTo(1));
            flow.Tick(10f);
            Assert.That(spawner.MobCount, Is.EqualTo(1));

            // 보스 구간 → 보스를 쓰러뜨리고 전환.
            Assert.That(flow.SkipSection(), Is.True);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(spawner.Bosses[0].State, Is.EqualTo(UnitLifeState.Downed));

            // 전환 → 다음 라운드(마지막).
            Assert.That(flow.SkipSection(), Is.True);
            Assert.That(flow.Round, Is.EqualTo(2));
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Normal));

            Assert.That(flow.SkipSection(), Is.True);
            Assert.That(spawner.Bosses, Has.Count.EqualTo(4));

            // 최종전 보스 구간 → Cleared. 승리는 다음 Match.Tick에서 난다.
            Assert.That(flow.SkipSection(), Is.True);
            Assert.That(flow.IsCleared, Is.True);
            Assert.That(spawner.Bosses.All(boss => boss.State == UnitLifeState.Downed), Is.True);
            match.Tick(0.1f);
            Assert.That(match.State, Is.EqualTo(MatchState.Won));

            Assert.That(flow.SkipSection(), Is.False);
        }

        [Test]
        public void SkipSection_InsideNotification_IsIgnored()
        {
            var flow = ThreeRounds();
            var results = new List<bool>();
            flow.SectionChanged += source => results.Add(source.SkipSection());

            flow.Tick(0.5f);

            Assert.That(results, Is.EqualTo(new[] { false }));
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
        }

        [Test]
        public void NewFlow_StartsAgainFromRoundOne()
        {
            var plans = new[] { Round(1), Round(1), Round(3) };
            var first = new RoundFlow(plans);
            first.SkipSection();
            first.SkipSection();
            first.SkipSection();
            Assume.That(first.Round, Is.EqualTo(2));

            var second = new RoundFlow(plans);

            Assert.That(second.Round, Is.EqualTo(1));
            Assert.That(second.Section, Is.EqualTo(RoundSection.Normal));
            Assert.That(second.Waves.SpawnedCount, Is.Zero);
        }

        // ---------- 보스 구간의 일반 적(#254) ----------

        // 보스 구간 구성: 웨이브 1개, 0초부터 interval초 간격으로 "guard" count마리.
        private static RoundWaveDefinition BossWaves(int count, float interval = 1f)
        {
            return new RoundWaveDefinition(120f, 3, new[]
            {
                new WaveDefinition(0f, new[] { new WaveSpawnEntry("guard", 0, count, interval, 0f) }),
            });
        }

        // 일반 구간은 0초에 일반 적 1마리라 첫 Tick에 보스 구간이 된다.
        private static RoundPlan BossWavesRound(int bossCount, RoundWaveDefinition bossWaves)
        {
            var bosses = Enumerable.Range(0, bossCount).Select(index => new BossSpawn($"boss{index}", index)).ToArray();
            return new RoundPlan(Waves(), bosses, bossWaves);
        }

        [Test]
        public void BossWaves_SpawnDuringBossSection_TimedFromItsStart()
        {
            var flow = new RoundFlow(new[] { BossWavesRound(1, BossWaves(3)), Round(1) });
            var spawner = new FakeSpawner(flow, new UnitRegistry());
            var normalWaves = flow.Waves;

            flow.Tick(0.5f);

            // 보스 구간에 들어갈 때 Waves가 보스 구간 구성의 새 진행으로 바뀌고(SectionChanged 전에), 보스가 나온다.
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(flow.Waves, Is.Not.SameAs(normalWaves));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(3));
            Assert.That(flow.Waves.TotalElapsed, Is.Zero);
            CollectionAssert.AreEqual(new[] { "spawn mob", "1 Boss", "boss boss0@0" }, spawner.Events);

            // 시각은 보스 구간 시작부터 잰다: 0초, 1초, 2초.
            flow.Tick(0.5f);
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(1));
            flow.Tick(1f);
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(2));
            flow.Tick(1f);
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(3));
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
        }

        [Test]
        public void BossWaves_StopWhenAllBossesAreDown_AndLeaveSpawnedEnemiesAlone()
        {
            var registry = new UnitRegistry();
            var flow = new RoundFlow(new[] { BossWavesRound(1, BossWaves(5)), Round(1) });
            var spawner = new FakeSpawner(flow, registry);
            flow.Tick(0.5f);
            flow.Tick(0.5f);
            flow.Tick(1f);
            Assume.That(spawner.CountSpawns("guard"), Is.EqualTo(2));

            // 보스를 처치한 뒤의 Tick: 구간이 끝나고, 2초에 나올 적은 나오지 않는다.
            spawner.KillAliveBosses();
            flow.Tick(1f);

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(2));

            flow.Tick(1f);
            flow.Tick(1f);

            Assert.That(flow.Round, Is.EqualTo(2));
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Normal));
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(2));
            // 1라운드 일반 구간의 적 1마리와 보스 구간의 일반 적 2마리는 다음 라운드가 시작돼도 그대로 살아 있다.
            Assert.That(registry.CountAlive(Team.Enemy), Is.EqualTo(3));
        }

        [Test]
        public void BossWaves_AllOutWhileBossAlive_DoNotRepeat()
        {
            var flow = new RoundFlow(new[] { BossWavesRound(1, BossWaves(2)), Round(1) });
            var spawner = new FakeSpawner(flow, new UnitRegistry());
            flow.Tick(0.5f);
            flow.Tick(0.5f);
            flow.Tick(1f);
            Assume.That(spawner.CountSpawns("guard"), Is.EqualTo(2));

            for (var step = 0; step < 10; step++)
            {
                flow.Tick(100f);
            }

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(2));
            Assert.That(flow.Waves.Repeat, Is.False);
            Assert.That(flow.Waves.Cycle, Is.Zero);
        }

        // 인원별 보정은 일반 구간과 같다(3명 1.0, 2명 0.75, 싱글 0.5).
        [TestCase(1, 2)]
        [TestCase(2, 3)]
        [TestCase(3, 4)]
        public void BossWaves_CountIsScaledByPlayerCountLikeNormalSection(int playerCount, int expected)
        {
            var flow = new RoundFlow(new[] { BossWavesRound(1, BossWaves(4)), Round(1) }, playerCount);
            var spawner = new FakeSpawner(flow, new UnitRegistry());

            flow.Tick(0.5f);
            flow.Tick(100f);

            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(expected));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(expected));
        }

        // 보스 구간 구성이 없거나(null) 웨이브가 없으면 지금과 같다: Waves는 일반 구간의 것 그대로이고 보스 구간 동안 흐르지 않는다.
        [Test]
        public void NoOrEmptyBossWaves_KeepNormalRunnerAndSpawnOnlyBosses()
        {
            var empty = new RoundWaveDefinition(60f, 3, Array.Empty<WaveDefinition>());
            foreach (var plan in new[] { BossWavesRound(1, null), BossWavesRound(1, empty) })
            {
                Assert.That(plan.HasBossWaves, Is.False);
                var flow = new RoundFlow(new[] { plan, Round(1) });
                var spawner = new FakeSpawner(flow, new UnitRegistry());
                var normalWaves = flow.Waves;

                flow.Tick(0.5f);
                flow.Tick(10f);

                Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
                Assert.That(flow.Waves, Is.SameAs(normalWaves));
                Assert.That(flow.Waves.TotalElapsed, Is.EqualTo(0.5f));
                CollectionAssert.AreEqual(new[] { "spawn mob", "1 Boss", "boss boss0@0" }, spawner.Events);
            }
        }

        [Test]
        public void SkipSection_WithBossWaves_StartsThemOnBossAndStopsThemOnSkippingBoss()
        {
            var flow = new RoundFlow(new[]
            {
                new RoundPlan(Waves(spawnCount: 5), new[] { new BossSpawn("boss0", 0) }, BossWaves(5)),
                Round(1),
            });
            var spawner = new FakeSpawner(flow, new UnitRegistry());

            // 일반 구간을 건너뛰어도 보스 구간 구성은 보스 구간 시작부터 나온다.
            Assert.That(flow.SkipSection(), Is.True);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            flow.Tick(1.5f);
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(2));
            Assert.That(spawner.CountSpawns("mob"), Is.Zero);

            // 보스 구간을 건너뛰면 남은 적은 나오지 않는다.
            Assert.That(flow.SkipSection(), Is.True);
            Assert.That(flow.Section, Is.EqualTo(RoundSection.Transition));
            flow.Tick(1f);
            flow.Tick(10f);
            Assert.That(spawner.CountSpawns("guard"), Is.EqualTo(2));
        }
    }
}
