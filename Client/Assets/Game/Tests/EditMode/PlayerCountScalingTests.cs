using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>
    /// 인원별 보정(#197): 판 시작 인원수로 적 수와 보스 체력을 줄인다(3명 1.0, 싱글 0.5). 판 중간에 인원이 줄어도 다시 보정하지 않는다.
    /// </summary>
    public class PlayerCountScalingTests
    {
        // 같은 구성표: 웨이브 둘, 항목 셋(10마리, 3마리, 1마리).
        private static RoundWaveDefinition SameTable()
        {
            return new RoundWaveDefinition(240f, 3, new[]
            {
                new WaveDefinition(0f, new[]
                {
                    new WaveSpawnEntry("belly", 0, 10, 2f, 1f),
                    new WaveSpawnEntry("tall", WaveSpawnEntry.AllEntrances, 3, 5f, 0f),
                }),
                new WaveDefinition(60f, new[] { new WaveSpawnEntry("belly", 2, 1, 0f, 0f) }),
            });
        }

        private static RoundFlow Flow(int playerCount, int bossCount = 1)
        {
            var bosses = Enumerable.Range(0, bossCount).Select(index => new BossSpawn($"boss{index}", 0)).ToArray();
            var plan = new RoundPlan(SameTable(), bosses);
            return new RoundFlow(new[] { plan, plan }, playerCount);
        }

        // 라운드의 일반 구간을 끝까지 흘려 나온 적을 센다.
        private static List<WaveSpawn> RunNormal(RoundFlow flow)
        {
            var spawns = new List<WaveSpawn>();
            flow.Waves.SpawnRequested += (_, spawn) => spawns.Add(spawn);
            flow.Tick(1000f);
            Assume.That(flow.Section, Is.EqualTo(RoundSection.Boss));
            return spawns;
        }

        [TestCase(1, 0.5f)]
        [TestCase(2, PlayerCountScaling.TwoPlayerScale)]
        [TestCase(3, 1f)]
        public void GetScale_IsPlanningValuePerPlayerCount(int playerCount, float expected)
        {
            Assert.That(PlayerCountScaling.GetScale(playerCount), Is.EqualTo(expected));
        }

        [TestCase(0)]
        [TestCase(4)]
        [TestCase(-1)]
        public void GetScale_OutsideOneToThree_Throws(int playerCount)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PlayerCountScaling.GetScale(playerCount));
        }

        [TestCase(10, 0.5f, 5)]
        [TestCase(3, 0.5f, 2)]
        [TestCase(1, 0.5f, 1)]
        [TestCase(4, 0.75f, 3)]
        [TestCase(7, 1f, 7)]
        public void ScaleCount_RoundsHalfUpAndKeepsAtLeastOne(int count, float scale, int expected)
        {
            Assert.That(PlayerCountScaling.ScaleCount(count, scale), Is.EqualTo(expected));
        }

        [TestCase(6000, 0.5f, 3000)]
        [TestCase(7000, 0.5f, 3500)]
        [TestCase(12000, 0.5f, 6000)]
        [TestCase(6000, 1f, 6000)]
        [TestCase(1, 0.5f, 1)]
        public void ScaleHealth_MatchesPlanningBossTable(int health, float scale, int expected)
        {
            Assert.That(PlayerCountScaling.ScaleHealth(health, scale), Is.EqualTo(expected));
        }

        [Test]
        public void ScaleBoss_HalvesOnlyMaxHealth()
        {
            var boss = new UnitDefinition(6000, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                RevivePointRule.DownedPosition, reviveHealthRatio: 1f, immuneToStun: true, immuneToPush: true);

            var single = PlayerCountScaling.ScaleBoss(boss, 0.5f);

            Assert.That(single.MaxHealth, Is.EqualTo(3000));
            Assert.That(single.ImmuneToStun, Is.True);
            Assert.That(single.ImmuneToPush, Is.True);
            Assert.That(single.Movement, Is.SameAs(boss.Movement));
            Assert.That(PlayerCountScaling.ScaleBoss(boss, 1f), Is.SameAs(boss));
        }

        [Test]
        public void ScaleWaves_KeepsWaveTimesAndFirstAndLastSpawnTime()
        {
            var table = SameTable();

            var scaled = PlayerCountScaling.ScaleWaves(table, 0.5f);

            Assert.That(scaled.Duration, Is.EqualTo(table.Duration));
            Assert.That(scaled.EntranceCount, Is.EqualTo(table.EntranceCount));
            Assert.That(scaled.Waves.Select(wave => wave.StartTime), Is.EqualTo(new[] { 0f, 60f }));
            var belly = scaled.Waves[0].Entries[0];
            Assert.That(belly.EnemyId, Is.EqualTo("belly"));
            Assert.That(belly.Count, Is.EqualTo(5));
            Assert.That(belly.StartDelay, Is.EqualTo(1f));
            Assert.That(belly.Interval, Is.EqualTo(4.5f)); // 마지막 적: 1 + 2 * 9 = 1 + 4.5 * 4 = 19초
            var tall = scaled.Waves[0].Entries[1];
            Assert.That(tall.Entrance, Is.EqualTo(WaveSpawnEntry.AllEntrances));
            Assert.That(tall.Count, Is.EqualTo(2));
            Assert.That(tall.Interval, Is.EqualTo(10f));
            Assert.That(scaled.Waves[1].Entries[0].Count, Is.EqualTo(1));
            Assert.That(WaveSchedule.Validate(scaled), Is.Empty);
            Assert.That(PlayerCountScaling.ScaleWaves(table, 1f), Is.SameAs(table));
        }

        // 완료 조건: 같은 구성표로 1명과 3명일 때 나오는 적 수가 보정 값대로 다르다.
        [Test]
        public void SameTable_SingleSpawnsHalfOfThreePlayers()
        {
            var three = RunNormal(Flow(3));
            var single = RunNormal(Flow(1));

            Assert.That(three.Count, Is.EqualTo(14));
            Assert.That(single.Count, Is.EqualTo(8)); // 10 → 5, 3 → 2, 1 → 1
            Assert.That(single.Count(spawn => spawn.EnemyId == "belly"), Is.EqualTo(6));
            Assert.That(single.Count(spawn => spawn.EnemyId == "tall"), Is.EqualTo(2));
            Assert.That(single.Max(spawn => spawn.Time), Is.EqualTo(three.Max(spawn => spawn.Time)));
        }

        [Test]
        public void Flow_KeepsPlayerCountAndScaleAndScalesEveryRound()
        {
            var flow = Flow(1);

            Assert.That(flow.PlayerCount, Is.EqualTo(1));
            Assert.That(flow.PlayerScale, Is.EqualTo(0.5f));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(8));
            Assert.That(flow.CurrentPlan.Waves.Waves[0].Entries[0].Count, Is.EqualTo(10)); // 계획은 보정 전 그대로

            Assert.That(flow.SkipSection(), Is.True); // 보스 구간(추적한 보스 없음)
            Assert.That(flow.SkipSection(), Is.True); // 전환
            Assert.That(flow.SkipSection(), Is.True); // 2라운드

            Assert.That(flow.Round, Is.EqualTo(2));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(8));
        }

        [Test]
        public void Flow_DefaultIsThreePlayersWithoutScaling()
        {
            var plan = new RoundPlan(SameTable(), Array.Empty<BossSpawn>());

            var flow = new RoundFlow(new[] { plan });

            Assert.That(flow.PlayerCount, Is.EqualTo(3));
            Assert.That(flow.PlayerScale, Is.EqualTo(1f));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(14));
        }

        [TestCase(0)]
        [TestCase(4)]
        public void Flow_PlayerCountOutsideOneToThree_Throws(int playerCount)
        {
            var plan = new RoundPlan(SameTable(), Array.Empty<BossSpawn>());

            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundFlow(new[] { plan }, playerCount));
        }

        // 중간 이탈: 접속이 끊겨 인원이 줄어도 보정은 판을 시작할 때의 값 그대로다(다음 라운드도).
        [Test]
        public void PlayerLeavingMidMatch_DoesNotRescale()
        {
            var flow = Flow(3);
            var match = new Match(2500, flow);
            var first = match.AddPlayer(TestDefinitions.Player(), System.Numerics.Vector3.Zero);
            match.AddPlayer(TestDefinitions.Player(), System.Numerics.Vector3.Zero);
            match.AddPlayer(TestDefinitions.Player(), System.Numerics.Vector3.Zero);
            match.Start();

            Assert.That(match.RemovePlayer(first), Is.True);
            Assume.That(match.ConnectedPlayerCount, Is.EqualTo(2));
            flow.SkipSection();
            flow.SkipSection();
            flow.SkipSection();

            Assert.That(flow.Round, Is.EqualTo(2));
            Assert.That(flow.PlayerCount, Is.EqualTo(3));
            Assert.That(flow.PlayerScale, Is.EqualTo(1f));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(14));
        }
    }
}
