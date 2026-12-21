using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>
    /// 인원별 보정(#197): 판 시작 인원수로 적 수와 보스 체력을 줄인다(3명 1.0, 싱글 0.5). 판 중간에 인원이 줄어도 다시 보정하지 않는다.
    /// 적 수는 라운드 안의 적 종류별 합계에 곱하고, 일반 구간이 끝나는 시각(보스 등장)은 인원과 관계없이 같다.
    /// </summary>
    public class PlayerCountScalingTests
    {
        // 개발용 판 계획의 구성표(Data/Waves/MatchRound1)와 같은 모양. 배불뚝이 30(3, 6, 6, 6, 9), 키다리 6(1, 2, 1, 2).
        // 마지막 생성은 190 + 0.8 * 8 = 196.4초(배불뚝이), 키다리의 마지막은 190 + 2 + 4 = 196초.
        private static RoundWaveDefinition MatchTable()
        {
            return new RoundWaveDefinition(240f, 3, new[]
            {
                new WaveDefinition(5f, new[]
                {
                    new WaveSpawnEntry("belly", 0, 3, 1.5f, 0f),
                    new WaveSpawnEntry("lanky", 1, 1, 0f, 4f),
                }),
                new WaveDefinition(45f, new[] { new WaveSpawnEntry("belly", 1, 6, 1.5f, 0f) }),
                new WaveDefinition(90f, new[]
                {
                    new WaveSpawnEntry("belly", 2, 6, 1.2f, 0f),
                    new WaveSpawnEntry("lanky", 0, 2, 4f, 2f),
                }),
                new WaveDefinition(140f, new[]
                {
                    new WaveSpawnEntry("belly", WaveSpawnEntry.AllEntrances, 6, 1f, 0f),
                    new WaveSpawnEntry("lanky", 2, 1, 0f, 3f),
                }),
                new WaveDefinition(190f, new[]
                {
                    new WaveSpawnEntry("belly", WaveSpawnEntry.AllEntrances, 9, 0.8f, 0f),
                    new WaveSpawnEntry("lanky", 1, 2, 4f, 2f),
                }),
            });
        }

        private static RoundFlow Flow(RoundWaveDefinition table, int playerCount)
        {
            var plan = new RoundPlan(table, new[] { new BossSpawn("boss", 0) });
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

        // 0.25초씩(2진수로 정확한 값) 흘려 보스 구간이 시작된 시각을 잰다.
        private static double BossStartTime(RoundWaveDefinition table, int playerCount)
        {
            var flow = Flow(table, playerCount);
            var time = 0d;
            while (flow.Section == RoundSection.Normal)
            {
                flow.Tick(0.25f);
                time += 0.25d;
                Assume.That(time, Is.LessThan(1000d));
            }

            return time;
        }

        private static Dictionary<string, int> CountByType(RoundWaveDefinition table)
        {
            return table.Waves.SelectMany(wave => wave.Entries)
                .GroupBy(entry => entry.EnemyId)
                .ToDictionary(group => group.Key, group => group.Sum(entry => entry.Count));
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

        [TestCase(30, 0.5f, 15)]
        [TestCase(3, 0.5f, 2)]
        [TestCase(1, 0.5f, 1)]
        [TestCase(30, 0.75f, 23)]
        [TestCase(6, 0.75f, 5)]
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

        // 완료 조건: 같은 구성표로 1명과 3명일 때 나오는 적 수가 보정 값대로 다르다. 종류별 합계가 정확히 합계 × 보정(반올림).
        [TestCase(1, 15, 3)]
        [TestCase(2, 23, 5)]
        [TestCase(3, 30, 6)]
        public void ScaleWaves_MatchTable_PerTypeTotalIsTotalTimesScale(int playerCount, int belly, int lanky)
        {
            var scaled = PlayerCountScaling.ScaleWaves(MatchTable(), PlayerCountScaling.GetScale(playerCount));

            var counts = CountByType(scaled);
            Assert.That(counts["belly"], Is.EqualTo(belly));
            Assert.That(counts["lanky"], Is.EqualTo(lanky));
        }

        [Test]
        public void ScaleWaves_Single_SplitsByCumulativeRoundingInOrderAndDropsZeroEntries()
        {
            var scaled = PlayerCountScaling.ScaleWaves(MatchTable(), 0.5f);

            // 배불뚝이 누적 3, 9, 15, 21, 30 → 2, 5, 8, 11, 15. 키다리 누적 1, 3, 4, 6 → 1, 2, 2, 3(140초 웨이브의 키다리는 빠진다).
            Assert.That(scaled.Waves.Select(wave => wave.StartTime), Is.EqualTo(new[] { 5f, 45f, 90f, 140f, 190f }));
            Assert.That(scaled.Waves.SelectMany(wave => wave.Entries).Where(entry => entry.EnemyId == "belly").Select(entry => entry.Count),
                Is.EqualTo(new[] { 2, 3, 3, 3, 4 }));
            Assert.That(scaled.Waves.Select(wave => wave.Entries.Count(entry => entry.EnemyId == "lanky")),
                Is.EqualTo(new[] { 1, 0, 1, 0, 1 }));
            Assert.That(scaled.Waves.SelectMany(wave => wave.Entries).Where(entry => entry.EnemyId == "lanky").Select(entry => entry.Count),
                Is.EqualTo(new[] { 1, 1, 1 }));

            // 남은 항목: 입구와 첫 적 시각은 그대로, 2마리 이상이면 마지막 적 시각도 그대로(190초 배불뚝이 9 → 4: 0.8 * 8 = 6.4 = 간격 * 3).
            var last = scaled.Waves[4].Entries[0];
            Assert.That(last.Entrance, Is.EqualTo(WaveSpawnEntry.AllEntrances));
            Assert.That(last.StartDelay, Is.EqualTo(0f));
            Assert.That(last.Interval * 3f, Is.EqualTo(6.4f).Within(1e-4f));
            Assert.That(WaveSchedule.Validate(scaled), Is.Empty);

            // 같은 입력이면 같은 결과(결정적).
            Assert.That(PlayerCountScaling.ScaleWaves(MatchTable(), 0.5f).Waves.SelectMany(wave => wave.Entries).Select(entry => entry.Count),
                Is.EqualTo(scaled.Waves.SelectMany(wave => wave.Entries).Select(entry => entry.Count)));
        }

        [Test]
        public void ScaleWaves_KindWithOneEnemy_KeepsOne()
        {
            var table = new RoundWaveDefinition(60f, 1, new[]
            {
                new WaveDefinition(0f, new[] { new WaveSpawnEntry("rare", 0, 1, 0f, 5f), new WaveSpawnEntry("belly", 0, 4, 1f, 0f) }),
            });

            var counts = CountByType(PlayerCountScaling.ScaleWaves(table, 0.5f));

            Assert.That(counts["rare"], Is.EqualTo(1));
            Assert.That(counts["belly"], Is.EqualTo(2));
        }

        [Test]
        public void ScaleWaves_FullScale_ReturnsSameTable()
        {
            var table = MatchTable();

            Assert.That(PlayerCountScaling.ScaleWaves(table, 1f), Is.SameAs(table));
        }

        [Test]
        public void SameTable_SingleSpawnsHalfPerTypeOfThreePlayers()
        {
            var three = RunNormal(Flow(MatchTable(), 3));
            var single = RunNormal(Flow(MatchTable(), 1));

            Assert.That(three.Count(spawn => spawn.EnemyId == "belly"), Is.EqualTo(30));
            Assert.That(three.Count(spawn => spawn.EnemyId == "lanky"), Is.EqualTo(6));
            Assert.That(single.Count(spawn => spawn.EnemyId == "belly"), Is.EqualTo(15));
            Assert.That(single.Count(spawn => spawn.EnemyId == "lanky"), Is.EqualTo(3));
        }

        // 보스 등장 시각은 인원과 관계없다: 실제 구성표 모양(마지막 생성 196.4초).
        [Test]
        public void BossStartTime_MatchTable_SameForOneTwoAndThreePlayers()
        {
            var three = BossStartTime(MatchTable(), 3);

            Assert.That(three, Is.EqualTo(196.5d));
            Assert.That(BossStartTime(MatchTable(), 1), Is.EqualTo(three));
            Assert.That(BossStartTime(MatchTable(), 2), Is.EqualTo(three));
        }

        // 라운드의 마지막 생성이 2마리 항목(2, 6초)이고 1명이면 1마리(2초)가 되어도 보스는 6초에 나온다.
        [Test]
        public void BossStartTime_LastSpawnFromTwoToOneEntry_SameForOneAndThreePlayers()
        {
            var table = new RoundWaveDefinition(60f, 1, new[]
            {
                new WaveDefinition(0f, new[] { new WaveSpawnEntry("belly", 0, 4, 1f, 0f), new WaveSpawnEntry("lanky", 0, 2, 4f, 2f) }),
            });
            Assume.That(CountByType(PlayerCountScaling.ScaleWaves(table, 0.5f))["lanky"], Is.EqualTo(1));

            Assert.That(BossStartTime(table, 3), Is.EqualTo(6d));
            Assert.That(BossStartTime(table, 1), Is.EqualTo(6d));
        }

        // 라운드의 마지막 생성(10초)이 1명에서 0마리가 되어 빠져도 보스는 10초에 나온다.
        [Test]
        public void BossStartTime_LastSpawnEntryDropped_SameForOneAndThreePlayers()
        {
            var table = new RoundWaveDefinition(60f, 1, new[]
            {
                new WaveDefinition(0f, new[] { new WaveSpawnEntry("lanky", 0, 1, 0f, 0f), new WaveSpawnEntry("belly", 0, 2, 1f, 0f) }),
                new WaveDefinition(5f, new[] { new WaveSpawnEntry("lanky", 0, 1, 0f, 5f) }),
            });
            Assume.That(PlayerCountScaling.ScaleWaves(table, 0.5f).Waves[1].Entries, Is.Empty);

            Assert.That(BossStartTime(table, 3), Is.EqualTo(10d));
            Assert.That(BossStartTime(table, 1), Is.EqualTo(10d));
        }

        [Test]
        public void Flow_KeepsPlayerCountAndScaleAndScalesEveryRound()
        {
            var flow = Flow(MatchTable(), 1);

            Assert.That(flow.PlayerCount, Is.EqualTo(1));
            Assert.That(flow.PlayerScale, Is.EqualTo(0.5f));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(18));
            Assert.That(flow.CurrentPlan.Waves.Waves[0].Entries[0].Count, Is.EqualTo(3)); // 계획은 보정 전 그대로

            Assert.That(flow.SkipSection(), Is.True); // 보스 구간(추적한 보스 없음)
            Assert.That(flow.SkipSection(), Is.True); // 전환
            Assert.That(flow.SkipSection(), Is.True); // 2라운드

            Assert.That(flow.Round, Is.EqualTo(2));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(18));
        }

        [Test]
        public void Flow_DefaultIsThreePlayersWithoutScaling()
        {
            var plan = new RoundPlan(MatchTable(), Array.Empty<BossSpawn>());

            var flow = new RoundFlow(new[] { plan });

            Assert.That(flow.PlayerCount, Is.EqualTo(3));
            Assert.That(flow.PlayerScale, Is.EqualTo(1f));
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(36));
        }

        [TestCase(0)]
        [TestCase(4)]
        public void Flow_PlayerCountOutsideOneToThree_Throws(int playerCount)
        {
            var plan = new RoundPlan(MatchTable(), Array.Empty<BossSpawn>());

            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundFlow(new[] { plan }, playerCount));
        }

        // 중간 이탈: 접속이 끊겨 인원이 줄어도 보정은 판을 시작할 때의 값 그대로다(다음 라운드도).
        [Test]
        public void PlayerLeavingMidMatch_DoesNotRescale()
        {
            var flow = Flow(MatchTable(), 3);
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
            Assert.That(flow.Waves.TotalSpawnCount, Is.EqualTo(36));
        }
    }
}
