using System;
using System.Linq;
using Game.Core;
using Game.WaveTool.Editor;
using NUnit.Framework;

namespace Game.WaveTool.Tests
{
    /// <summary>웨이브 툴 요약(#203): 게임과 같은 스폰 계산으로 종류별·입구별·시간 구간별 수를 센다.</summary>
    public class WaveSummaryTests
    {
        [Test]
        public void Build_CountsEnemiesEntrancesAndBuckets()
        {
            // 웨이브 1(5초): 근접 4마리 돌아가며 2초 간격 → 5, 7, 9, 11초, 입구 0,1,2,0.
            //                원거리 1마리 2번 입구(1), 지연 30초 → 35초.
            // 웨이브 2(60초): 근접 2마리 3번 입구(2), 한꺼번에 → 60초 두 마리.
            var round = new RoundWaveDefinition(90f, 3, new[]
            {
                new WaveDefinition(60f, new[] { new WaveSpawnEntry("melee", 2, 2, 0f, 0f) }),
                new WaveDefinition(5f, new[]
                {
                    new WaveSpawnEntry("melee", WaveSpawnEntry.AllEntrances, 4, 2f, 0f),
                    new WaveSpawnEntry("ranged", 1, 1, 0f, 30f),
                }),
            });

            var summary = WaveSummary.Build(round, 30f);

            Assert.AreEqual(7, summary.Total);
            CollectionAssert.AreEqual(new[] { ("melee", 6), ("ranged", 1) }, summary.CountsByEnemy.ToArray());
            CollectionAssert.AreEqual(new[] { 2, 2, 3 }, summary.CountsByEntrance.ToArray());
            CollectionAssert.AreEqual(new[] { 4, 1, 2 }, summary.CountsByBucket.ToArray());
            Assert.AreEqual(60f, summary.LastSpawnTime);
        }

        [Test]
        public void Build_AddsBucketForSpawnAtRoundEndAndShowsOutOfRangeEntrance()
        {
            var round = new RoundWaveDefinition(60f, 2, new[]
            {
                new WaveDefinition(60f, new[] { new WaveSpawnEntry("melee", 3, 1, 0f, 0f) }),
            });

            var summary = WaveSummary.Build(round, 30f);

            CollectionAssert.AreEqual(new[] { 0, 0, 1 }, summary.CountsByBucket.ToArray());
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 1 }, summary.CountsByEntrance.ToArray());
        }

        [Test]
        public void Build_EmptyRoundHasNoLastSpawn()
        {
            var summary = WaveSummary.Build(new RoundWaveDefinition(45f, 3, new WaveDefinition[0]), 30f);

            Assert.AreEqual(0, summary.Total);
            Assert.IsNull(summary.LastSpawnTime);
            CollectionAssert.AreEqual(new[] { 0, 0 }, summary.CountsByBucket.ToArray());
        }

        [Test]
        public void ForPlayers_UsesGameScaling()
        {
            var round = new RoundWaveDefinition(120f, 3, new[]
            {
                new WaveDefinition(0f, new[]
                {
                    new WaveSpawnEntry("melee", WaveSpawnEntry.AllEntrances, 6, 1f, 0f),
                    new WaveSpawnEntry("ranged", 0, 1, 0f, 0f),
                }),
            });

            // 1명 0.5: 근접 3, 원거리는 최소 1. 2명 0.75: 근접 4.5 → 5(0.5 올림). 3명 그대로.
            Assert.AreEqual(4, WaveSummary.ForPlayers(round, 1, 30f).Total);
            Assert.AreEqual(6, WaveSummary.ForPlayers(round, 2, 30f).Total);
            Assert.AreEqual(7, WaveSummary.ForPlayers(round, 3, 30f).Total);
            // 1명: 근접 3마리가 첫 적(0초)과 마지막 적(5초)을 지키도록 간격 2.5초로 늘어난다.
            Assert.AreEqual(5f, WaveSummary.ForPlayers(round, 1, 30f).LastSpawnTime);
            Assert.AreEqual(5f, WaveSummary.ForPlayers(round, 3, 30f).LastSpawnTime);
        }

        [Test]
        public void BossTime_IsLastWaveStartOrLastSpawnNotDuration()
        {
            // 길이 240초여도 보스는 마지막 스폰(60 + 2 × 2 = 64초) 직후에 나온다.
            var round = new RoundWaveDefinition(240f, 3, new[]
            {
                new WaveDefinition(10f, new[] { new WaveSpawnEntry("melee", 0, 2, 0f, 0f) }),
                new WaveDefinition(60f, new[] { new WaveSpawnEntry("melee", 1, 3, 2f, 0f) }),
            });
            Assert.AreEqual(64f, WaveSummary.BossTime(round));

            // 항목 없이 늦게 시작하는 웨이브가 있으면 그 시작 시각까지 기다린다(게임의 WaveRunner와 같다).
            var withEmptyWave = new RoundWaveDefinition(240f, 3, new[]
            {
                new WaveDefinition(10f, new[] { new WaveSpawnEntry("melee", 0, 1, 0f, 0f) }),
                new WaveDefinition(90f, new WaveSpawnEntry[0]),
            });
            Assert.AreEqual(90f, WaveSummary.BossTime(withEmptyWave));
        }

        [Test]
        public void Build_CountsSpawnsBeyondSceneEntrancesAsDropped()
        {
            // 라운드 입구 4, Match 씬 입구 3: 돌아가며 4마리 중 4번 입구(3)의 한 마리는 게임에서 나오지 않는다.
            var round = new RoundWaveDefinition(60f, 4, new[]
            {
                new WaveDefinition(0f, new[] { new WaveSpawnEntry("melee", WaveSpawnEntry.AllEntrances, 4, 1f, 0f) }),
            });

            var summary = WaveSummary.Build(round, 30f, 3);

            Assert.AreEqual(3, summary.Total);
            Assert.AreEqual(1, summary.Dropped);
            Assert.AreEqual(2f, summary.LastSpawnTime);
            CollectionAssert.AreEqual(new[] { ("melee", 3) }, summary.CountsByEnemy.ToArray());
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1 }, summary.CountsByEntrance.ToArray());
            Assert.AreEqual(4, WaveSummary.Build(round, 30f).Total);
        }

        [Test]
        public void CheckSize_RefusesHugeRoundsBeforeExpanding()
        {
            var many = new RoundWaveDefinition(60f, 3, new[]
            {
                new WaveDefinition(0f, new[] { new WaveSpawnEntry("melee", 0, 1000000, 0f, 0f) }),
            });
            var longRound = new RoundWaveDefinition(1e8f, 3, new[]
            {
                new WaveDefinition(0f, new[] { new WaveSpawnEntry("melee", 0, 1, 0f, 0f) }),
            });

            Assert.IsNotNull(WaveSummary.CheckSize(many, 30f));
            Assert.IsNotNull(WaveSummary.CheckSize(longRound, 30f));
            Assert.Throws<ArgumentOutOfRangeException>(() => WaveSummary.Build(many, 30f));
        }

        [TestCase(0f, "0:00")]
        [TestCase(5f, "0:05")]
        [TestCase(95f, "1:35")]
        [TestCase(5.5f, "0:05.5")]
        [TestCase(59.96f, "1:00")]
        [TestCase(240f, "4:00")]
        public void FormatTime_ShowsMinutesAndSeconds(float seconds, string expected)
        {
            Assert.AreEqual(expected, WaveToolText.FormatTime(seconds));
        }

        [Test]
        public void EntranceOptions_StartFromOneAndRotateIsFirst()
        {
            CollectionAssert.AreEqual(new[] { "돌아가며", "1번", "2번", "3번" }, WaveToolText.EntryEntranceOptions(3));
            CollectionAssert.AreEqual(new[] { "1번", "2번" }, WaveToolText.EntranceOptions(2));
            Assert.AreEqual("돌아가며", WaveToolText.EntranceLabel(WaveSpawnEntry.AllEntrances));
        }

        [Test]
        public void RoundLabel_MarksLastRoundAsFinal()
        {
            Assert.AreEqual("1라운드", WaveToolText.RoundLabel(0, 3));
            Assert.AreEqual("3라운드 (최종전)", WaveToolText.RoundLabel(2, 3));
        }
    }
}
