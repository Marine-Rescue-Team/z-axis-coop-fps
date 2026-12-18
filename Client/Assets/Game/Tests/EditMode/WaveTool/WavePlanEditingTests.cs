using System.IO;
using System.Linq;
using Game.Core;
using Game.Data;
using Game.WaveTool.Editor;
using NUnit.Framework;
using UnityEditor;

namespace Game.WaveTool.Tests
{
    /// <summary>
    /// 웨이브 툴(#203)의 편집 경로. 창이 쓰는 함수(WavePlanEditing)로 계획을 만들고 편성한 결과가
    /// 게임이 읽는 MatchPlanAsset.ToRounds()에 그대로 나오는지 본다. 임시 에셋은 테스트가 끝나면 폴더째 지운다.
    /// </summary>
    public class WavePlanEditingTests
    {
        private const string TempFolder = "Assets/Game/Data/Waves/WaveToolTestTemp";
        private const string PotbellyPath = "Assets/Game/Data/Enemies/PotbellyType.asset";
        private const string LankyPath = "Assets/Game/Data/Enemies/LankyType.asset";
        private const string ToySoldierPath = "Assets/Game/Data/Enemies/ToySoldierType.asset";

        private EnemyTypeAsset potbelly;
        private EnemyTypeAsset lanky;
        private EnemyTypeAsset toySoldier;

        [SetUp]
        public void SetUp()
        {
            potbelly = AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>(PotbellyPath);
            lanky = AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>(LankyPath);
            toySoldier = AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>(ToySoldierPath);
            Assert.IsNotNull(potbelly);
            Assert.IsNotNull(lanky);
            Assert.IsNotNull(toySoldier);
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(TempFolder);
        }

        [Test]
        public void CreatePlan_MakesRoundsWithNamingRuleAndMapEntrances()
        {
            var plan = WavePlanEditing.CreatePlan(TempFolder, "TestPlan");

            Assert.AreEqual($"{TempFolder}/TestPlan.asset", AssetDatabase.GetAssetPath(plan));
            Assert.AreEqual(WavePlanEditing.DefaultRoundCount, plan.RoundCount);
            for (var index = 0; index < plan.RoundCount; index++)
            {
                var waves = plan.GetWaves(index);
                Assert.AreEqual($"{TempFolder}/TestPlan_Round{index + 1}.asset", AssetDatabase.GetAssetPath(waves));
                Assert.AreEqual(WavePlanEditing.MapEntranceCount, waves.EntranceCount);
                Assert.AreEqual(240f, WavePlanEditing.GetDuration(waves));
            }

            var second = WavePlanEditing.CreatePlan(TempFolder, "TestPlan", 1);
            Assert.AreNotEqual(AssetDatabase.GetAssetPath(plan), AssetDatabase.GetAssetPath(second));
            Assert.AreEqual(1, second.RoundCount);
        }

        [Test]
        public void EditPath_ToRoundsMatchesWhatWasPlanned()
        {
            var plan = WavePlanEditing.CreatePlan(TempFolder, "TestPlan");

            // 1라운드: 근접 6마리 돌아가며 1.5초 간격(5초), 원거리 2마리 2번 입구 지연 3초 4초 간격(5초), 근접 9마리 3번 입구(70초).
            var first = plan.GetWaves(0);
            WavePlanEditing.SetRoundSettings(first, 120f, 3);
            var opening = WavePlanEditing.AddWave(first);
            WavePlanEditing.SetWave(first, opening, "시작", 5f);
            WavePlanEditing.SetEntry(first, opening, 0, potbelly, WaveSpawnEntry.AllEntrances, 6, 1.5f, 0f);
            var ranged = WavePlanEditing.AddEntry(first, opening);
            WavePlanEditing.SetEntry(first, opening, ranged, lanky, 1, 2, 4f, 3f);
            var rush = WavePlanEditing.DuplicateWave(first, opening);
            WavePlanEditing.SetWave(first, rush, "몰이", 70f);
            WavePlanEditing.RemoveEntry(first, rush, 1);
            WavePlanEditing.SetEntry(first, rush, 0, potbelly, 2, 9, 0.8f, 0f);
            WavePlanEditing.AddBoss(plan, 0, toySoldier, 1);

            // 2라운드: 일찍 시작하는 웨이브를 뒤에 적고 정렬한다. 3라운드(최종전): 보스 둘.
            var second = plan.GetWaves(1);
            var late = WavePlanEditing.AddWave(second);
            WavePlanEditing.SetWave(second, late, "늦은", 50f);
            WavePlanEditing.SetEntry(second, late, 0, lanky, 0, 3, 2f, 0f);
            var early = WavePlanEditing.AddWave(second);
            WavePlanEditing.SetWave(second, early, "이른", 10f);
            WavePlanEditing.SetEntry(second, early, 0, potbelly, WaveSpawnEntry.AllEntrances, 4, 1f, 1f);
            WavePlanEditing.SortWavesByStartTime(second);
            var final = plan.GetWaves(2);
            var finalWave = WavePlanEditing.AddWave(final);
            WavePlanEditing.SetEntry(final, finalWave, 0, potbelly, WaveSpawnEntry.AllEntrances, 3, 1f, 0f);
            WavePlanEditing.AddBoss(plan, 2, toySoldier, 0);
            WavePlanEditing.AddBoss(plan, 2, lanky, 2);

            Assert.IsEmpty(WavePlanEditing.CollectProblems(plan, WavePlanEditing.MapEntranceCount));
            var rounds = plan.ToRounds();

            Assert.AreEqual(3, rounds.Count);
            var round1 = rounds[0].Waves;
            Assert.AreEqual(120f, round1.Duration);
            Assert.AreEqual(3, round1.EntranceCount);
            Assert.AreEqual(2, round1.Waves.Count);
            AssertEntry(round1.Waves[0].Entries[0], "potbelly", WaveSpawnEntry.AllEntrances, 6, 1.5f, 0f);
            AssertEntry(round1.Waves[0].Entries[1], "lanky", 1, 2, 4f, 3f);
            Assert.AreEqual(5f, round1.Waves[0].StartTime);
            Assert.AreEqual(70f, round1.Waves[1].StartTime);
            Assert.AreEqual(1, round1.Waves[1].Entries.Count);
            AssertEntry(round1.Waves[1].Entries[0], "potbelly", 2, 9, 0.8f, 0f);
            CollectionAssert.AreEqual(new[] { ("toy-soldier", 1) },
                rounds[0].Bosses.Select(boss => (boss.EnemyId, boss.Entrance)).ToArray());

            // 게임이 펼친 스폰 목록: 편성한 시각과 입구 그대로.
            var spawns = WaveSchedule.Build(round1);
            Assert.AreEqual(17, spawns.Count);
            CollectionAssert.AreEqual(new[] { 5f, 6.5f, 8f }, spawns.Take(3).Select(spawn => spawn.Time).ToArray());
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, spawns.Take(3).Select(spawn => spawn.Entrance).ToArray());
            var lankySpawns = spawns.Where(spawn => spawn.EnemyId == "lanky").ToArray();
            CollectionAssert.AreEqual(new[] { 8f, 12f }, lankySpawns.Select(spawn => spawn.Time).ToArray());
            Assert.IsTrue(lankySpawns.All(spawn => spawn.Entrance == 1));

            var round2 = rounds[1].Waves;
            Assert.AreEqual(10f, round2.Waves[0].StartTime);
            Assert.AreEqual("이른", WavePlanEditing.GetWave(second, 0).Name);
            Assert.AreEqual("늦은", WavePlanEditing.GetWave(second, 1).Name);
            AssertEntry(round2.Waves[1].Entries[0], "lanky", 0, 3, 2f, 0f);
            Assert.IsEmpty(rounds[1].Bosses);
            CollectionAssert.AreEqual(new[] { ("toy-soldier", 0), ("lanky", 2) },
                rounds[2].Bosses.Select(boss => (boss.EnemyId, boss.Entrance)).ToArray());
        }

        [Test]
        public void EntryAndWaveOperations_KeepOrder()
        {
            var plan = WavePlanEditing.CreatePlan(TempFolder, "TestPlan", 1);
            var round = plan.GetWaves(0);
            var wave = WavePlanEditing.AddWave(round);
            WavePlanEditing.SetEntry(round, wave, 0, potbelly, 0, 1, 0f, 0f);
            WavePlanEditing.AddEntry(round, wave);
            // 새 행은 마지막 행의 값을 이어받는다.
            Assert.AreEqual((potbelly, 0, 1, 0f, 0f), WavePlanEditing.GetEntry(round, wave, 1));
            WavePlanEditing.SetEntry(round, wave, 1, lanky, 1, 2, 0f, 0f);
            WavePlanEditing.DuplicateEntry(round, wave, 1);
            WavePlanEditing.SetEntry(round, wave, 2, toySoldier, 2, 3, 0f, 0f);

            Assert.IsTrue(WavePlanEditing.MoveEntry(round, wave, 2, -2));
            Assert.IsFalse(WavePlanEditing.MoveEntry(round, wave, 0, -1));
            CollectionAssert.AreEqual(new[] { toySoldier, potbelly, lanky },
                Enumerable.Range(0, 3).Select(index => WavePlanEditing.GetEntry(round, wave, index).Enemy).ToArray());

            // 새 웨이브는 마지막 웨이브 30초 뒤에, 마지막 항목의 적으로 한 줄을 갖고 생긴다.
            var next = WavePlanEditing.AddWave(round);
            Assert.AreEqual(30f, WavePlanEditing.GetWave(round, next).StartTime);
            Assert.AreEqual(lanky, WavePlanEditing.GetEntry(round, next, 0).Enemy);
            WavePlanEditing.SetWave(round, next, "B", 0f);
            WavePlanEditing.SetWave(round, wave, "A", 0f);
            var third = WavePlanEditing.AddWave(round);
            WavePlanEditing.SetWave(round, third, "C", 0f);
            Assert.IsTrue(WavePlanEditing.MoveWave(round, 2, -1));
            WavePlanEditing.SortWavesByStartTime(round);
            // 시각이 같으면 순서를 지킨다.
            CollectionAssert.AreEqual(new[] { "A", "C", "B" },
                Enumerable.Range(0, 3).Select(index => WavePlanEditing.GetWave(round, index).Name).ToArray());

            WavePlanEditing.RemoveWave(round, 1);
            Assert.AreEqual(2, WavePlanEditing.GetWaveCount(round));
        }

        [Test]
        public void RoundOperations_AddMoveRemoveAndMakeUnique()
        {
            var plan = WavePlanEditing.CreatePlan(TempFolder, "TestPlan", 2);
            var first = plan.GetWaves(0);
            var second = plan.GetWaves(1);

            Assert.IsTrue(WavePlanEditing.MoveRound(plan, 1, -1));
            Assert.AreEqual(second, plan.GetWaves(0));
            var added = WavePlanEditing.AddRound(plan);
            Assert.AreEqual(3, plan.RoundCount);
            Assert.AreEqual($"{TempFolder}/TestPlan_Round3.asset", AssetDatabase.GetAssetPath(added));

            // 한 구성표를 두 라운드가 쓰면 복사본으로 갈라 낸다.
            WavePlanEditing.SetRoundWaves(plan, 2, first);
            CollectionAssert.AreEqual(new[] { 1, 2 }, WavePlanEditing.RoundsUsing(plan, first));
            var wave = WavePlanEditing.AddWave(first);
            WavePlanEditing.SetEntry(first, wave, 0, potbelly, 1, 4, 1f, 0f);
            var copy = WavePlanEditing.MakeRoundWavesUnique(plan, 2);
            Assert.AreNotEqual(first, copy);
            Assert.AreEqual(copy, plan.GetWaves(2));
            Assert.AreEqual((potbelly, 1, 4, 1f, 0f), WavePlanEditing.GetEntry(copy, 0, 0));
            CollectionAssert.AreEqual(new[] { 1 }, WavePlanEditing.RoundsUsing(plan, first));

            Assert.AreEqual(second, WavePlanEditing.RemoveRound(plan, 0));
            Assert.AreEqual(2, plan.RoundCount);
            Assert.AreEqual(first, plan.GetWaves(0));
        }

        [Test]
        public void CollectProblems_PointsToRowsBossesAndPlan()
        {
            var plan = WavePlanEditing.CreatePlan(TempFolder, "TestPlan", 2);
            var round = plan.GetWaves(0);
            var wave = WavePlanEditing.AddWave(round);
            WavePlanEditing.SetEntry(round, wave, 0, potbelly, 0, 1, 0f, 0f);
            WavePlanEditing.AddEntry(round, wave);
            WavePlanEditing.SetEntry(round, wave, 1, null, 0, 1, 0f, 0f);
            WavePlanEditing.AddBoss(plan, 0, toySoldier, 5);
            WavePlanEditing.SetRoundSettings(plan.GetWaves(1), 60f, WavePlanEditing.MapEntranceCount + 1);
            var otherWave = WavePlanEditing.AddWave(plan.GetWaves(1));
            WavePlanEditing.SetEntry(plan.GetWaves(1), otherWave, 0, potbelly, 0, 1, 0f, 0f);

            var problems = WavePlanEditing.CollectProblems(plan, WavePlanEditing.MapEntranceCount);

            Assert.IsTrue(problems.Any(problem => problem.Round == 0 && problem.Wave == wave && problem.Entry == 1 && problem.IsError));
            Assert.IsTrue(problems.Any(problem => problem.Round == 0 && problem.Boss == 0 && problem.IsError));
            Assert.IsTrue(problems.Any(problem => problem.Round == 1 && problem.Wave < 0 && !problem.IsError));

            WavePlanEditing.SetRoundWaves(plan, 1, null);
            problems = WavePlanEditing.CollectProblems(plan, WavePlanEditing.MapEntranceCount);
            Assert.IsTrue(problems.Any(problem => problem.Round < 0 && problem.Message.Contains("2라운드")));
        }

        [Test]
        public void ParseRunnerPlanGuid_ReadsOnlyMatchRunnerPlan()
        {
            const string yaml = "--- !u!114 &1\nMonoBehaviour:\n  m_EditorClassIdentifier: Game.Waves::Game.Waves.WaveSpawner\n" +
                "  plan: {fileID: 11400000, guid: 11111111111111111111111111111111, type: 2}\n" +
                "--- !u!114 &2\nMonoBehaviour:\n  m_EditorClassIdentifier: Game.MatchFlow::Game.MatchFlow.MatchRunner\n" +
                "  baseDurability: 2500\n  plan: {fileID: 11400000, guid: 25486d27d4134f289e146dae18888297, type: 2}\n";

            Assert.AreEqual("25486d27d4134f289e146dae18888297", WavePlanEditing.ParseRunnerPlanGuid(yaml));
            Assert.IsNull(WavePlanEditing.ParseRunnerPlanGuid(
                "--- !u!114 &2\nMonoBehaviour:\n  m_EditorClassIdentifier: Game.MatchFlow::Game.MatchFlow.MatchRunner\n  plan: {fileID: 0}\n"));
        }

        [Test]
        public void ReadMatchScenePlan_ReadsPlanOfSceneRunner()
        {
            // 씬이 어느 계획을 쓰는지는 기획에 따라 바뀌므로 파일에 적힌 참조와 같은지만 본다.
            var guid = WavePlanEditing.ParseRunnerPlanGuid(File.ReadAllText(WavePlanEditing.MatchScenePath));
            var expected = AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(AssetDatabase.GUIDToAssetPath(guid));

            Assert.IsNotNull(expected);
            Assert.AreEqual(expected, WavePlanEditing.ReadMatchScenePlan());
        }

        private static void AssertEntry(WaveSpawnEntry entry, string enemyId, int entrance, int count, float interval,
            float startDelay)
        {
            Assert.AreEqual(enemyId, entry.EnemyId);
            Assert.AreEqual(entrance, entry.Entrance);
            Assert.AreEqual(count, entry.Count);
            Assert.AreEqual(interval, entry.Interval);
            Assert.AreEqual(startDelay, entry.StartDelay);
        }
    }
}
