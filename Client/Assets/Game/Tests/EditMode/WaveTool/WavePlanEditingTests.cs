using System;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Data;
using Game.WaveTool.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.WaveTool.Tests
{
    /// <summary>
    /// 웨이브 툴(#203)의 편집 경로. 창이 쓰는 함수(WavePlanEditing)로 계획을 만들고 편성한 결과가
    /// 게임이 읽는 MatchPlanAsset.ToRounds()에 그대로 나오는지 본다.
    /// 임시 에셋은 테스트마다 새로 만든 고유 폴더에 두고 끝나면 그 폴더만 지운다(같은 이름의 폴더가 있으면 건드리지 않고 다른 이름을 쓴다).
    /// </summary>
    public class WavePlanEditingTests
    {
        private const string TempParent = "Assets/Game/Data/Waves";
        private const string PotbellyPath = "Assets/Game/Data/Enemies/PotbellyType.asset";
        private const string LankyPath = "Assets/Game/Data/Enemies/LankyType.asset";
        private const string ToySoldierPath = "Assets/Game/Data/Enemies/ToySoldierType.asset";
        private const int SceneEntrances = 3;

        // 이 테스트가 만든 폴더. TearDown이 돌지 못했으면 다음 SetUp이 지운다.
        private static string createdFolder;

        private string tempFolder;
        private EnemyTypeAsset potbelly;
        private EnemyTypeAsset lanky;
        private EnemyTypeAsset toySoldier;

        [SetUp]
        public void SetUp()
        {
            DeleteCreatedFolder();
            tempFolder = AssetDatabase.GenerateUniqueAssetPath($"{TempParent}/WaveToolTestTemp");
            AssetDatabase.CreateFolder(TempParent, Path.GetFileName(tempFolder));
            createdFolder = tempFolder;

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
            DeleteCreatedFolder();
        }

        private static void DeleteCreatedFolder()
        {
            if (createdFolder != null && AssetDatabase.IsValidFolder(createdFolder))
            {
                AssetDatabase.DeleteAsset(createdFolder);
            }

            createdFolder = null;
        }

        [Test]
        public void CreatePlan_MakesRoundsWithNamingRuleAndGivenEntrances()
        {
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", WavePlanEditing.DefaultRoundCount, 4);

            Assert.AreEqual($"{tempFolder}/TestPlan.asset", AssetDatabase.GetAssetPath(plan));
            Assert.AreEqual(WavePlanEditing.DefaultRoundCount, plan.RoundCount);
            CollectionAssert.AreEqual(new[] { "TestPlan.asset", "TestPlan_Round1.asset", "TestPlan_Round2.asset", "TestPlan_Round3.asset" },
                WavePlanEditing.PlannedFileNames("TestPlan").ToArray());
            for (var index = 0; index < plan.RoundCount; index++)
            {
                var waves = plan.GetWaves(index);
                Assert.AreEqual($"{tempFolder}/TestPlan_Round{index + 1}.asset", AssetDatabase.GetAssetPath(waves));
                Assert.AreEqual(4, waves.EntranceCount);
                Assert.AreEqual(240f, WavePlanEditing.GetDuration(waves));
            }

            var second = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", 1);
            Assert.AreNotEqual(AssetDatabase.GetAssetPath(plan), AssetDatabase.GetAssetPath(second));
            Assert.AreEqual(1, second.RoundCount);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("a/b")]
        [TestCase("a\\b")]
        [TestCase("what?")]
        [TestCase("..")]
        [TestCase("name.")]
        public void InvalidPlanName_IsRejectedWithoutFiles(string name)
        {
            Assert.IsNotNull(WavePlanEditing.ValidatePlanName(name));
            Assert.Throws<ArgumentException>(() => WavePlanEditing.CreatePlan(tempFolder, name));
            Assert.IsEmpty(AssetDatabase.FindAssets("", new[] { tempFolder }));
        }

        [Test]
        public void ValidPlanName_IsAccepted()
        {
            Assert.IsNull(WavePlanEditing.ValidatePlanName("MatchPlan M2 초안"));
        }

        [Test]
        public void EditPath_ToRoundsMatchesWhatWasPlanned()
        {
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan");

            // 1라운드: 근접 6마리 돌아가며 1.5초 간격(5초), 원거리 2마리 2번 입구 지연 3초 4초 간격(5초), 근접 9마리 3번 입구(70초).
            var first = plan.GetWaves(0);
            WavePlanEditing.SetDuration(first, 120f);
            WavePlanEditing.SetEntranceCount(first, 3);
            var opening = WavePlanEditing.AddWave(first);
            WavePlanEditing.SetWaveName(first, opening, "시작");
            WavePlanEditing.SetWaveStartTime(first, opening, 5f);
            WavePlanEditing.SetEntryEnemy(first, opening, 0, potbelly);
            WavePlanEditing.SetEntryEntrance(first, opening, 0, WaveSpawnEntry.AllEntrances);
            WavePlanEditing.SetEntryCount(first, opening, 0, 6);
            WavePlanEditing.SetEntryInterval(first, opening, 0, 1.5f);
            var ranged = WavePlanEditing.AddEntry(first, opening);
            WavePlanEditing.SetEntry(first, opening, ranged, lanky, 1, 2, 4f, 3f);
            var rush = WavePlanEditing.DuplicateWave(first, opening);
            WavePlanEditing.SetWaveName(first, rush, "몰이");
            WavePlanEditing.SetWaveStartTime(first, rush, 70f);
            WavePlanEditing.RemoveEntry(first, rush, 1);
            WavePlanEditing.SetEntry(first, rush, 0, potbelly, 2, 9, 0.8f, 0f);
            WavePlanEditing.AddBoss(plan, 0, toySoldier, 1);

            // 2라운드: 일찍 시작하는 웨이브를 뒤에 적고 정렬한다. 3라운드(최종전): 보스 둘.
            var second = plan.GetWaves(1);
            var late = WavePlanEditing.AddWave(second);
            WavePlanEditing.SetWaveName(second, late, "늦은");
            WavePlanEditing.SetWaveStartTime(second, late, 50f);
            WavePlanEditing.SetEntry(second, late, 0, lanky, 0, 3, 2f, 0f);
            var early = WavePlanEditing.AddWave(second);
            WavePlanEditing.SetWaveName(second, early, "이른");
            WavePlanEditing.SetWaveStartTime(second, early, 10f);
            WavePlanEditing.SetEntry(second, early, 0, potbelly, WaveSpawnEntry.AllEntrances, 4, 1f, 1f);
            WavePlanEditing.SortWavesByStartTime(second);
            var final = plan.GetWaves(2);
            var finalWave = WavePlanEditing.AddWave(final);
            WavePlanEditing.SetEntry(final, finalWave, 0, potbelly, WaveSpawnEntry.AllEntrances, 3, 1f, 0f);
            WavePlanEditing.AddBoss(plan, 2, toySoldier, 0);
            WavePlanEditing.AddBoss(plan, 2, lanky, 2);

            Assert.IsEmpty(WavePlanEditing.CollectProblems(plan, SceneEntrances));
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
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", 1);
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
            WavePlanEditing.SetWaveName(round, next, "B");
            WavePlanEditing.SetWaveStartTime(round, next, 0f);
            WavePlanEditing.SetWaveName(round, wave, "A");
            var third = WavePlanEditing.AddWave(round);
            WavePlanEditing.SetWaveName(round, third, "C");
            WavePlanEditing.SetWaveStartTime(round, third, 0f);
            Assert.IsTrue(WavePlanEditing.MoveWave(round, 2, -1));
            WavePlanEditing.SortWavesByStartTime(round);
            // 시각이 같으면 순서를 지킨다.
            CollectionAssert.AreEqual(new[] { "A", "C", "B" },
                Enumerable.Range(0, 3).Select(index => WavePlanEditing.GetWave(round, index).Name).ToArray());

            WavePlanEditing.RemoveWave(round, 1);
            Assert.AreEqual(2, WavePlanEditing.GetWaveCount(round));
        }

        [Test]
        public void SingleFieldSetters_KeepOtherFields()
        {
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", 1);
            var round = plan.GetWaves(0);
            var wave = WavePlanEditing.AddWave(round);
            WavePlanEditing.SetEntry(round, wave, 0, lanky, 2, 7, 1.5f, 2f);

            WavePlanEditing.SetEntryCount(round, wave, 0, 8);
            WavePlanEditing.SetEntryInterval(round, wave, 0, 0.5f);

            Assert.AreEqual((lanky, 2, 8, 0.5f, 2f), WavePlanEditing.GetEntry(round, wave, 0));
        }

        [Test]
        public void LargeValues_AreClampedToLimits()
        {
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", 1);
            var round = plan.GetWaves(0);
            var wave = WavePlanEditing.AddWave(round);

            WavePlanEditing.SetEntry(round, wave, 0, potbelly, 999, 10000000, 1e9f, float.PositiveInfinity);
            WavePlanEditing.SetWaveStartTime(round, wave, 1e8f);
            WavePlanEditing.SetDuration(round, float.NaN);
            WavePlanEditing.SetEntranceCount(round, 1000);
            WavePlanEditing.AddBoss(plan, 0, toySoldier, 0);
            WavePlanEditing.SetBossEntrance(plan, 0, 0, 1000);

            Assert.AreEqual((potbelly, WavePlanEditing.MaxEntranceCount - 1, WavePlanEditing.MaxCount,
                WavePlanEditing.MaxSeconds, WavePlanEditing.MaxSeconds), WavePlanEditing.GetEntry(round, wave, 0));
            Assert.AreEqual(WavePlanEditing.MaxSeconds, WavePlanEditing.GetWave(round, wave).StartTime);
            Assert.AreEqual(0f, WavePlanEditing.GetDuration(round));
            Assert.AreEqual(WavePlanEditing.MaxEntranceCount, round.EntranceCount);
            Assert.AreEqual(WavePlanEditing.MaxEntranceCount - 1, WavePlanEditing.GetBoss(plan, 0, 0).Entrance);

            // 칸마다 상한 안이어도 펼친 시각(간격 × 수)이 너무 길면 요약은 펼치지 않고 이유만 돌려준다(에디터가 멈추지 않는다).
            WavePlanEditing.SetDuration(round, WavePlanEditing.MaxSeconds);
            Assert.IsNotNull(WaveSummary.CheckSize(round.ToDefinition(), 10f));
            WavePlanEditing.SetEntryInterval(round, wave, 0, 1f);
            WavePlanEditing.SetEntryStartDelay(round, wave, 0, 0f);
            WavePlanEditing.SetWaveStartTime(round, wave, 0f);
            Assert.IsNull(WaveSummary.CheckSize(round.ToDefinition(), 10f));
        }

        [Test]
        public void RoundOperations_AddMoveRemoveAndMakeUnique()
        {
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", 2);
            var first = plan.GetWaves(0);
            var second = plan.GetWaves(1);

            Assert.IsTrue(WavePlanEditing.MoveRound(plan, 1, -1));
            Assert.AreEqual(second, plan.GetWaves(0));
            var added = WavePlanEditing.AddRound(plan, 2);
            Assert.AreEqual(3, plan.RoundCount);
            Assert.AreEqual($"{tempFolder}/TestPlan_Round3.asset", AssetDatabase.GetAssetPath(added));
            Assert.AreEqual(2, added.EntranceCount);

            // 한 구성표를 두 라운드가 쓰면 복사본으로 갈라 낸다.
            WavePlanEditing.SetRoundWaves(plan, 2, first);
            CollectionAssert.AreEqual(new[] { 1, 2 }, WavePlanEditing.FindUsers(first).Select(user => user.Round).ToArray());
            var wave = WavePlanEditing.AddWave(first);
            WavePlanEditing.SetEntry(first, wave, 0, potbelly, 1, 4, 1f, 0f);
            var copy = WavePlanEditing.MakeRoundWavesUnique(plan, 2);
            Assert.AreNotEqual(first, copy);
            Assert.AreEqual(copy, plan.GetWaves(2));
            Assert.AreEqual((potbelly, 1, 4, 1f, 0f), WavePlanEditing.GetEntry(copy, 0, 0));
            CollectionAssert.AreEqual(new[] { 1 }, WavePlanEditing.FindUsers(first).Select(user => user.Round).ToArray());

            Assert.AreEqual(second, WavePlanEditing.RemoveRound(plan, 0));
            Assert.AreEqual(2, plan.RoundCount);
            Assert.AreEqual(first, plan.GetWaves(0));
        }

        [Test]
        public void FindUsers_SeesOtherPlans()
        {
            var planA = WavePlanEditing.CreatePlan(tempFolder, "PlanA", 1);
            var planB = WavePlanEditing.CreatePlan(tempFolder, "PlanB", 1);
            var shared = planA.GetWaves(0);

            WavePlanEditing.SetRoundWaves(planB, 0, shared);

            var users = WavePlanEditing.FindUsers(shared);
            CollectionAssert.AreEquivalent(new[] { planA, planB }, users.Select(user => user.Plan).ToArray());
            var copy = WavePlanEditing.MakeRoundWavesUnique(planB, 0);
            Assert.AreEqual(1, WavePlanEditing.FindUsers(shared).Count);
            Assert.AreEqual(planB, WavePlanEditing.FindUsers(copy).Single().Plan);
        }

        [Test]
        public void Undo_DoesNotTouchNewPlanAndAddRoundReusesFile()
        {
            Undo.ClearAll();
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan");

            // 새 계획은 실행 취소 기록이 없어 라운드가 빠지지 않는다.
            Undo.PerformUndo();
            Assert.AreEqual(3, plan.RoundCount);

            Undo.IncrementCurrentGroup();
            var added = WavePlanEditing.AddRound(plan);
            var path = AssetDatabase.GetAssetPath(added);
            Assert.AreEqual(4, plan.RoundCount);
            Undo.PerformUndo();
            Assert.AreEqual(3, plan.RoundCount);

            // 되돌린 뒤 남은 빈 파일을 다시 쓴다(번호 붙은 새 파일이 쌓이지 않는다).
            Undo.IncrementCurrentGroup();
            var again = WavePlanEditing.AddRound(plan);
            Assert.AreEqual(path, AssetDatabase.GetAssetPath(again));
            Assert.AreEqual(4, plan.RoundCount);
            Undo.ClearAll();
        }

        [Test]
        public void CollectProblems_PointsToRowsBossesAndRounds()
        {
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", 3);
            var round = plan.GetWaves(0);
            var wave = WavePlanEditing.AddWave(round);
            // 빈 행 뒤의 행: 문제 위치는 화면의 행 번호(1) 그대로다.
            WavePlanEditing.SetEntry(round, wave, 0, null, 0, 1, 0f, 0f);
            WavePlanEditing.AddEntry(round, wave);
            WavePlanEditing.SetEntry(round, wave, 1, potbelly, 0, 1, 0f, 0f);
            WavePlanEditing.AddEntry(round, wave);
            WavePlanEditing.SetEntry(round, wave, 2, potbelly, 0, 1, 0f, 500f);
            WavePlanEditing.SetDuration(round, 60f);
            WavePlanEditing.AddBoss(plan, 0, toySoldier, 5);
            WavePlanEditing.SetEntranceCount(plan.GetWaves(1), SceneEntrances + 1);
            var otherWave = WavePlanEditing.AddWave(plan.GetWaves(1));
            WavePlanEditing.SetEntry(plan.GetWaves(1), otherWave, 0, potbelly, 0, 1, 0f, 0f);

            var problems = WavePlanEditing.CollectProblems(plan, SceneEntrances);

            Assert.IsTrue(problems.Any(problem => problem.Round == 0 && problem.Wave == wave && problem.Entry == 0 && problem.IsError));
            Assert.IsTrue(problems.Any(problem => problem.Round == 0 && problem.Wave == wave && problem.Entry == 2 && problem.IsError));
            Assert.IsFalse(problems.Any(problem => problem.Round == 0 && problem.Entry == 1));
            Assert.IsTrue(problems.Any(problem => problem.Round == 0 && problem.Boss == 0 && problem.IsError));
            Assert.IsTrue(problems.Any(problem => problem.Round == 1 && problem.Wave < 0 && problem.Boss < 0 && !problem.IsError));

            // 구성 파일이 빈 라운드가 둘이어도 라운드마다 알리고, 그 라운드의 보스 검사도 계속한다.
            WavePlanEditing.AddBoss(plan, 1, null, 0);
            WavePlanEditing.AddBoss(plan, 2, toySoldier, -1);
            WavePlanEditing.SetRoundWaves(plan, 1, null);
            WavePlanEditing.SetRoundWaves(plan, 2, null);
            problems = WavePlanEditing.CollectProblems(plan, SceneEntrances);
            Assert.IsTrue(problems.Any(problem => problem.Round == 1 && problem.Boss < 0 && problem.IsError));
            Assert.IsTrue(problems.Any(problem => problem.Round == 2 && problem.Boss < 0 && problem.IsError));
            Assert.IsTrue(problems.Any(problem => problem.Round == 1 && problem.Boss == 0));
            Assert.IsTrue(problems.Any(problem => problem.Round == 2 && problem.Boss == 0));
        }

        [Test]
        public void CollectProblems_ReportsBossThatCannotSpawnAndSameIdAssets()
        {
            var noPrefab = CreateEnemyAsset("NoPrefabBoss", "no-prefab");
            var blankId = CreateEnemyAsset("BlankIdBoss", " ");
            var fakePotbelly = CreateEnemyAsset("FakePotbelly", "potbelly");
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", 2);
            for (var index = 0; index < 2; index++)
            {
                var wave = WavePlanEditing.AddWave(plan.GetWaves(index));
                WavePlanEditing.SetEntry(plan.GetWaves(index), wave, 0, index == 0 ? potbelly : fakePotbelly, 0, 1, 0f, 0f);
            }

            WavePlanEditing.AddBoss(plan, 0, noPrefab, 0);
            WavePlanEditing.AddBoss(plan, 1, blankId, 0);
            WavePlanEditing.AddBoss(plan, 1, toySoldier, 2);

            // Match 씬 입구가 둘이면 3번 입구(2) 보스는 나오지 않는다.
            var problems = WavePlanEditing.CollectProblems(plan, 2);

            Assert.IsTrue(problems.Any(problem => problem.Round == 0 && problem.Boss == 0 && problem.Message.Contains("프리팹")));
            Assert.IsTrue(problems.Any(problem => problem.Round == 1 && problem.Boss == 0 && problem.Message.Contains("ID")));
            Assert.IsTrue(problems.Any(problem => problem.Round == 1 && problem.Boss == 1 && problem.Message.Contains("Match 씬")));
            Assert.IsTrue(problems.Any(problem => problem.Round == 1 && !problem.IsError && problem.Message.Contains("'potbelly'")));
        }

        [Test]
        public void AssignToMatchScene_SavesAndReadsBackOnSceneCopy()
        {
            var scenePath = $"{tempFolder}/MatchCopy.unity";
            Assert.IsTrue(AssetDatabase.CopyAsset(WavePlanEditing.MatchScenePath, scenePath));
            var plan = WavePlanEditing.CreatePlan(tempFolder, "TestPlan", 1);

            // 닫힌 씬: 열어서 저장하고 닫는다. 파일에서 다시 읽으면 새 계획이다.
            Assert.IsTrue(WavePlanEditing.AssignToMatchScene(plan, scenePath));
            Assert.IsFalse(SceneManager.GetSceneByPath(scenePath).IsValid());
            Assert.AreEqual(plan, WavePlanEditing.ReadMatchScenePlan(scenePath));

            // Hierarchy에 언로드 상태로 있던 씬은 지정 뒤에도 언로드 상태로 남는다.
            var other = WavePlanEditing.CreatePlan(tempFolder, "OtherPlan", 1);
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            var openEntrances = WavePlanEditing.ReadMatchSceneEntranceCount(scenePath);
            EditorSceneManager.CloseScene(scene, false);
            try
            {
                Assert.IsTrue(WavePlanEditing.AssignToMatchScene(other, scenePath));
                scene = SceneManager.GetSceneByPath(scenePath);
                Assert.IsTrue(scene.IsValid());
                Assert.IsFalse(scene.isLoaded);
                Assert.AreEqual(other, WavePlanEditing.ReadMatchScenePlan(scenePath));
                Assert.AreEqual(openEntrances, WavePlanEditing.ReadMatchSceneEntranceCount(scenePath));
            }
            finally
            {
                scene = SceneManager.GetSceneByPath(scenePath);
                if (scene.IsValid())
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [Test]
        public void ParseScene_ReadsOnlyMatchRunnerPlanAndSpawnerEntrances()
        {
            const string yaml = "--- !u!114 &1\nMonoBehaviour:\n  m_EditorClassIdentifier: Game.Waves::Game.Waves.WaveSpawner\n" +
                "  plan: {fileID: 11400000, guid: 11111111111111111111111111111111, type: 2}\n" +
                "  entrances:\n  - {fileID: 1}\n  - {fileID: 2}\n  pool: {fileID: 3}\n" +
                "--- !u!114 &2\nMonoBehaviour:\n  m_EditorClassIdentifier: Game.MatchFlow::Game.MatchFlow.MatchRunner\n" +
                "  baseDurability: 2500\n  plan: {fileID: 11400000, guid: 25486d27d4134f289e146dae18888297, type: 2}\n";

            Assert.AreEqual("25486d27d4134f289e146dae18888297", WavePlanEditing.ParseRunnerPlanGuid(yaml));
            Assert.AreEqual(2, WavePlanEditing.ParseSpawnerEntranceCount(yaml));
            Assert.AreEqual(0, WavePlanEditing.ParseSpawnerEntranceCount(
                "--- !u!114 &1\nMonoBehaviour:\n  m_EditorClassIdentifier: Game.Waves::Game.Waves.WaveSpawner\n  entrances: []\n"));
            Assert.IsNull(WavePlanEditing.ParseSpawnerEntranceCount("--- !u!114 &1\nMonoBehaviour:\n  m_Name: x\n"));
            Assert.IsNull(WavePlanEditing.ParseRunnerPlanGuid(
                "--- !u!114 &2\nMonoBehaviour:\n  m_EditorClassIdentifier: Game.MatchFlow::Game.MatchFlow.MatchRunner\n  plan: {fileID: 0}\n"));
        }

        [Test]
        public void MatchScene_HasReadablePlanAndEntrances()
        {
            // 실제 Match 씬은 지정된 계획이 무엇이든 읽을 수 있어야 하고, 입구 수를 알 수 있어야 한다.
            var plan = WavePlanEditing.ReadMatchScenePlan();

            Assert.IsNotNull(plan);
            Assert.That(WavePlanEditing.ReadMatchSceneEntranceCount(), Is.GreaterThan(0));
        }

        private EnemyTypeAsset CreateEnemyAsset(string fileName, string id)
        {
            var enemy = ScriptableObject.CreateInstance<EnemyTypeAsset>();
            var data = new SerializedObject(enemy);
            data.FindProperty("id").stringValue = id;
            data.FindProperty("unit").objectReferenceValue = potbelly.Unit;
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(enemy, $"{tempFolder}/{fileName}.asset");
            return enemy;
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
