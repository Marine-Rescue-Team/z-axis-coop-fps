using System.Linq;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Data;
using Game.MatchFlow.Dev;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.MatchFlow.Tests
{
    // 판 계획이 있는 MatchRunner(#196): 새 판마다 1라운드부터 시작하는 RoundFlow를 승리 조건으로 쓰고, 개발용 건너뛰기 키로 구간을 넘긴다.
    // EditMode에서는 Start가 불리지 않으므로 Restart로 판을 만든다.
    public class MatchRoundFlowTests
    {
        private MatchFlowTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void WithoutPlan_HasNoRoundsAndNeverWins()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();

            runner.Restart();
            runner.Current.Tick(1000f);

            Assert.That(runner.Plan, Is.Null);
            Assert.That(runner.Rounds, Is.Null);
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
        }

        [Test]
        public void WithPlan_StartsAtRoundOneNormalWithPlannedBosses()
        {
            var runner = CreateRunner(out _);

            runner.Restart();

            var rounds = runner.Rounds;
            Assert.That(rounds, Is.Not.Null);
            Assert.That(rounds.RoundCount, Is.EqualTo(3));
            Assert.That(rounds.Round, Is.EqualTo(1));
            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Normal));
            Assert.That(rounds.CurrentPlan.Bosses.Select(boss => boss.EnemyId), Is.EqualTo(new[] { "boss" }));
        }

        [Test]
        public void Restart_ReturnsToRoundOneWithNewRoundFlow()
        {
            var runner = CreateRunner(out var input);
            runner.Restart();
            var first = runner.Rounds;
            for (var i = 0; i < 4; i++)
            {
                Assert.That(input.TrySkip(), Is.True);
            }

            Assume.That(first.Round, Is.EqualTo(2));
            Assume.That(first.Section, Is.EqualTo(RoundSection.Boss));

            runner.Restart();

            Assert.That(runner.Rounds, Is.Not.SameAs(first));
            Assert.That(runner.Rounds.Round, Is.EqualTo(1));
            Assert.That(runner.Rounds.Section, Is.EqualTo(RoundSection.Normal));
            Assert.That(runner.Rounds.Waves.SpawnedCount, Is.Zero);
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
        }

        [Test]
        public void RoundsIsSetBeforeMatchCreated()
        {
            var runner = CreateRunner(out _);
            RoundFlow seen = null;
            runner.MatchCreated += source => seen = source.Rounds;

            runner.Restart();

            Assert.That(seen, Is.SameAs(runner.Rounds));
            Assert.That(seen, Is.Not.Null);
        }

        [Test]
        public void SkipThroughAllSections_WinsOnNextMatchTick()
        {
            var runner = CreateRunner(out var input);
            runner.Restart();

            // 1·2라운드는 일반 → 보스 → 전환 → 다음 라운드(3번), 최종전은 일반 → 보스 → Cleared(2번).
            for (var i = 0; i < 8; i++)
            {
                Assert.That(input.TrySkip(), Is.True, $"건너뛰기 {i + 1}");
            }

            Assert.That(runner.Rounds.IsCleared, Is.True);
            Assert.That(input.TrySkip(), Is.False);
            runner.Current.Tick(0.1f);

            Assert.That(runner.Current.State, Is.EqualTo(MatchState.Won));
            Assert.That(runner.Current.EndReason, Is.EqualTo(MatchEndReason.Victory));
        }

        // 결과 화면(#202): 승리한 판의 판 상태 뷰는 승리이고, 승리 화면에는 재시작이 없다(MatchRestartInput과 같은 조건).
        [Test]
        public void AfterWin_MatchViewIsWon_AndCannotRestart()
        {
            var runner = CreateRunner(out var input);
            runner.Restart();
            for (var i = 0; i < 8; i++)
            {
                Assume.That(input.TrySkip(), Is.True);
            }

            runner.Current.Tick(0.1f);
            Assume.That(runner.Current.State, Is.EqualTo(MatchState.Won));

            Assert.That(Game.Runtime.MatchViews.Match.State, Is.EqualTo(MatchState.Won));
            Assert.That(runner.CanRestart, Is.False);
            var won = runner.Current;
            runner.RequestRestart();
            Assert.That(runner.Current, Is.SameAs(won));
        }

        [Test]
        public void TrySkip_WithoutPlanOrAfterLoss_DoesNothing()
        {
            var plain = objects.NewGameObject("Plain").AddComponent<MatchRunner>();
            var plainInput = plain.gameObject.AddComponent<RoundSkipInput>();
            Assert.That(plainInput.TrySkip(), Is.False);
            plain.Restart();
            Assert.That(plainInput.TrySkip(), Is.False);

            var runner = CreateRunner(out var input);
            runner.Restart();
            var match = runner.Current;
            match.Base.TakeDamage(new DamageInfo(match.Base.MaxDurability, DamageKind.NormalAttack));

            Assert.That(input.TrySkip(), Is.False);
            Assert.That(runner.Rounds.Section, Is.EqualTo(RoundSection.Normal));
        }

        [Test]
        public void SkipInput_DefaultBinding_IsF9()
        {
            var input = objects.NewGameObject("Match").AddComponent<RoundSkipInput>();

            Assert.That(input.SkipAction.bindings.Select(binding => binding.path), Is.EqualTo(new[] { "<Keyboard>/f9" }));
        }

        [Test]
        public void InvalidPlan_WarnsAndStartsWithoutRounds()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            var plan = objects.Add(ScriptableObject.CreateInstance<MatchPlanAsset>());
            var serialized = new SerializedObject(plan);
            serialized.FindProperty("rounds").arraySize = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            MatchFlowTestObjects.Set(runner, "plan", plan);

            LogAssert.Expect(LogType.Warning, new Regex("판 계획 .*을 읽을 수 없어"));
            runner.Restart();

            Assert.That(runner.Rounds, Is.Null);
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
        }

        /// <summary>세 라운드(보스 1, 1, 3)의 판 계획을 가진 MatchRunner와 건너뛰기 입력. 웨이브 구성은 비어 있다.</summary>
        private MatchRunner CreateRunner(out RoundSkipInput input)
        {
            var gameObject = objects.NewGameObject("Match");
            var runner = gameObject.AddComponent<MatchRunner>();
            input = gameObject.AddComponent<RoundSkipInput>();
            MatchFlowTestObjects.Set(input, "runner", runner);

            var boss = objects.Add(ScriptableObject.CreateInstance<EnemyTypeAsset>());
            var bossData = new SerializedObject(boss);
            bossData.FindProperty("id").stringValue = "boss";
            bossData.ApplyModifiedPropertiesWithoutUndo();
            var waves = objects.Add(ScriptableObject.CreateInstance<RoundWavesAsset>());

            var plan = objects.Add(ScriptableObject.CreateInstance<MatchPlanAsset>());
            var serialized = new SerializedObject(plan);
            var rounds = serialized.FindProperty("rounds");
            var bossCounts = new[] { 1, 1, 3 };
            rounds.arraySize = bossCounts.Length;
            for (var index = 0; index < bossCounts.Length; index++)
            {
                var round = rounds.GetArrayElementAtIndex(index);
                round.FindPropertyRelative("waves").objectReferenceValue = waves;
                var bosses = round.FindPropertyRelative("bosses");
                bosses.arraySize = bossCounts[index];
                for (var bossIndex = 0; bossIndex < bossCounts[index]; bossIndex++)
                {
                    bosses.GetArrayElementAtIndex(bossIndex).FindPropertyRelative("enemy").objectReferenceValue = boss;
                }
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            MatchFlowTestObjects.Set(runner, "plan", plan);
            return runner;
        }
    }
}
