using System.Collections.Generic;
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

        // 개발용 키(#258): 일반 구간에서 건너뛰면 나와 있던 적이 모두 쓰러지고, 보스 구간에 새로 나온 보스는 살아 있다.
        // 플레이어와 거점은 건드리지 않는다.
        [Test]
        public void Skip_InNormal_DownsSpawnedEnemies_AndNewBossIsAlive()
        {
            var runner = CreateRunner(out var input);
            runner.Restart();
            var bosses = SpawnBossesOnRequest(runner);
            var kept = AddEnemy(runner, removeOnDowned: false);
            var removed = AddEnemy(runner, removeOnDowned: true);

            Assert.That(input.TrySkip(), Is.True);

            Assert.That(kept.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(removed.IsRemoved, Is.True);
            Assert.That(runner.Rounds.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(bosses, Has.Count.EqualTo(1));
            Assert.That(bosses[0].State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(runner.Rounds.AliveBossCount, Is.EqualTo(1));
            Assert.That(runner.Player.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(runner.Player.CurrentHealth, Is.EqualTo(runner.Player.MaxHealth));
            Assert.That(runner.Current.Base.CurrentDurability, Is.EqualTo(runner.Current.Base.MaxDurability));
        }

        // 보스 구간에서 건너뛰면 보스와 나와 있던 일반 적이 모두 쓰러지고 전환으로 넘어간다.
        [Test]
        public void Skip_InBoss_DownsBossAndNormalEnemies_AndGoesToTransition()
        {
            var runner = CreateRunner(out var input);
            runner.Restart();
            var bosses = SpawnBossesOnRequest(runner);
            Assume.That(input.TrySkip(), Is.True);
            Assume.That(runner.Rounds.Section, Is.EqualTo(RoundSection.Boss));
            var enemy = AddEnemy(runner, removeOnDowned: false);

            Assert.That(input.TrySkip(), Is.True);

            Assert.That(runner.Rounds.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(bosses[0].State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(enemy.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(runner.Player.State, Is.EqualTo(UnitLifeState.Alive));
        }

        // 실제 규칙은 그대로다: 건너뛰기 없이 보스를 처치하면 전환으로 넘어가고 남은 일반 적은 살아 있다.
        [Test]
        public void KillingBossDirectly_LeavesNormalEnemiesAlive()
        {
            var runner = CreateRunner(out var input);
            runner.Restart();
            var bosses = SpawnBossesOnRequest(runner);
            Assume.That(input.TrySkip(), Is.True);
            var enemy = AddEnemy(runner, removeOnDowned: false);

            bosses[0].TakeDamage(new DamageInfo(bosses[0].MaxHealth, DamageKind.NormalAttack));
            runner.Rounds.Tick(0.1f);

            Assert.That(runner.Rounds.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(enemy.State, Is.EqualTo(UnitLifeState.Alive));
        }

        // 쓰러짐 알림을 듣는 쪽이 도중에 다른 적을 빼거나 새 적을 만들어도 건너뛰기는 예외 없이 끝난다.
        [Test]
        public void Skip_WhenDownedListenerChangesUnits_IsSafe()
        {
            var runner = CreateRunner(out var input);
            runner.Restart();
            var first = AddEnemy(runner, removeOnDowned: false);
            var second = AddEnemy(runner, removeOnDowned: false);
            Unit created = null;
            first.Downed += _ =>
            {
                second.Remove();
                created = AddEnemy(runner, removeOnDowned: false);
            };

            Assert.That(input.TrySkip(), Is.True);

            Assert.That(first.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(second.IsRemoved, Is.True);
            Assert.That(created, Is.Not.Null);
            Assert.That(runner.Rounds.Section, Is.EqualTo(RoundSection.Boss));
        }

        // F10: 이 PC의 플레이어를 바로 쓰러뜨리고, 평소처럼 자동 부활한다.
        [Test]
        public void DownPlayer_DownsLocalPlayer_ThenAutoRevives()
        {
            var runner = CreateRunner(out var input);
            runner.Restart();
            var player = runner.Player;

            Assert.That(input.TryDownPlayer(), Is.True);
            Assert.That(player.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));

            runner.Current.Tick(player.Definition.AutoReviveDelay + 0.1f);

            Assert.That(player.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(input.TryDownPlayer(), Is.False, "부활 직후 무적 중에는 쓰러지지 않는다");
        }

        [Test]
        public void DownPlayer_WithoutMatchOrAfterLoss_DoesNothing()
        {
            var runner = CreateRunner(out var input);
            Assert.That(input.TryDownPlayer(), Is.False);

            runner.Restart();
            var match = runner.Current;
            match.Base.TakeDamage(new DamageInfo(match.Base.MaxDurability, DamageKind.NormalAttack));

            Assert.That(input.TryDownPlayer(), Is.False);
            Assert.That(runner.Player.State, Is.EqualTo(UnitLifeState.Alive));
        }

        [Test]
        public void DownPlayerInput_DefaultBinding_IsF10()
        {
            var input = objects.NewGameObject("Match").AddComponent<RoundSkipInput>();

            Assert.That(input.DownPlayerAction.bindings.Select(binding => binding.path), Is.EqualTo(new[] { "<Keyboard>/f10" }));
        }

        /// <summary>보스 구간이 시작될 때 요청마다 적 유닛을 만들어 보스로 추적한다(WaveSpawner 대신). 만든 보스를 담는 목록을 돌려준다.</summary>
        private static List<Unit> SpawnBossesOnRequest(MatchRunner runner)
        {
            var spawned = new List<Unit>();
            runner.Rounds.BossSpawnRequested += (rounds, _) =>
            {
                var boss = AddEnemy(runner, removeOnDowned: false);
                rounds.TrackBoss(boss);
                spawned.Add(boss);
            };
            return spawned;
        }

        private static Unit AddEnemy(MatchRunner runner, bool removeOnDowned)
        {
            var definition = new UnitDefinition(50, removeOnDowned, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            return runner.Current.Registry.Create(definition, Team.Enemy, System.Numerics.Vector3.Zero);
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

        // 보스 구간의 일반 적(#254): 새 칸(bossWaves)이 없던 기존 계획 에셋도 그대로 읽히고, 보스 구간에는 보스만 나온다.
        [Test]
        public void ExistingPlaceholderPlan_ReadsWithoutBossWaves()
        {
            var plan = AssetDatabase.LoadAssetAtPath<MatchPlanAsset>("Assets/Game/Data/Waves/MatchPlanPlaceholder.asset");
            Assert.That(plan, Is.Not.Null);

            var rounds = plan.ToRounds();

            Assert.That(rounds, Has.Count.EqualTo(3));
            Assert.That(rounds.All(round => round.BossWaves == null && !round.HasBossWaves), Is.True);
            Assert.That(Enumerable.Range(0, plan.RoundCount).All(index => plan.GetBossWaves(index) == null), Is.True);
        }

        // 처치하면 승리하는 보스(#296): 적 종류 에셋 가운데 가짜 산타만 켜져 있다.
        // 보스 에셋을 다시 만드는 메뉴(Game/Dev/Build Boss Assets)가 이 값을 끄면 여기서 드러난다.
        [Test]
        public void OnlyFakeSantaType_WinsMatchOnDefeat()
        {
            var names = AssetDatabase.FindAssets($"t:{nameof(EnemyTypeAsset)}", new[] { "Assets/Game/Data" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(type => type.WinsMatchOnDefeat).Select(type => type.name);

            Assert.That(names, Is.EqualTo(new[] { "FakeSantaType" }));
        }

        // 실제 판 계획과 실제 적 종류 에셋: 최종전에서 가짜 산타를 처치하면 다른 보스가 남아 있어도 승리하고, 다른 보스만으로는 승리하지 않는다.
        [TestCase(true)]
        [TestCase(false)]
        public void PlaceholderPlan_FinalRound_IsWonByFakeSantaOnly(bool killFakeSanta)
        {
            var plan = AssetDatabase.LoadAssetAtPath<MatchPlanAsset>("Assets/Game/Data/Waves/MatchPlanPlaceholder.asset");

            AssertFinalRoundIsWonByFakeSantaOnly(plan, killFakeSanta);
        }

        // 새로 만든 판 계획(웨이브 툴이 쓰는 것과 같은 필드): 계획에 따로 적지 않아도 가짜 산타를 보스로 넣기만 하면 같은 규칙이다.
        [TestCase(true)]
        [TestCase(false)]
        public void NewPlanWithFakeSanta_FinalRound_IsWonByFakeSantaOnly(bool killFakeSanta)
        {
            var runner = CreateRunner(out _);
            var data = new SerializedObject(runner.Plan);
            var bosses = data.FindProperty("rounds").GetArrayElementAtIndex(2).FindPropertyRelative("bosses");
            var names = new[] { "ToySoldierType", "TreeManType", "FakeSantaType" };
            for (var index = 0; index < names.Length; index++)
            {
                bosses.GetArrayElementAtIndex(index).FindPropertyRelative("enemy").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>($"Assets/Game/Data/Enemies/{names[index]}.asset");
            }

            data.ApplyModifiedPropertiesWithoutUndo();

            AssertFinalRoundIsWonByFakeSantaOnly(runner.Plan, killFakeSanta);
        }

        /// <summary>계획의 최종전 보스 구간까지 건너뛴 뒤 가짜 산타만, 또는 가짜 산타를 뺀 나머지 보스를 모두 쓰러뜨리고 승패를 본다.</summary>
        private void AssertFinalRoundIsWonByFakeSantaOnly(MatchPlanAsset plan, bool killFakeSanta)
        {
            var runner = CreateRunner(out var input);
            MatchFlowTestObjects.Set(runner, "plan", plan);
            runner.Restart();
            var spawned = new List<(int Round, string Id, Unit Unit)>();
            runner.Rounds.BossSpawnRequested += (rounds, boss) =>
            {
                var unit = AddEnemy(runner, removeOnDowned: false);
                rounds.TrackBoss(unit);
                spawned.Add((rounds.Round, boss.EnemyId, unit));
            };
            while (!runner.Rounds.IsFinalRound || runner.Rounds.Section != RoundSection.Boss)
            {
                Assert.That(input.TrySkip(), Is.True);
            }

            var final = spawned.Where(boss => boss.Round == runner.Rounds.RoundCount).ToArray();
            Assert.That(final.Count(boss => boss.Id == "fake-santa"), Is.EqualTo(1));
            Assert.That(final.Length, Is.GreaterThan(1));
            foreach (var boss in final.Where(boss => boss.Id == "fake-santa" == killFakeSanta))
            {
                boss.Unit.TakeDamage(new DamageInfo(boss.Unit.MaxHealth, DamageKind.NormalAttack));
            }

            runner.Rounds.Tick(0.1f);
            runner.Current.Tick(0.1f);

            Assert.That(final.Any(boss => boss.Unit.State == UnitLifeState.Alive), Is.True);
            Assert.That(runner.Current.State, Is.EqualTo(killFakeSanta ? MatchState.Won : MatchState.InProgress));
        }

        // 보스 구간 구성을 넣으면 그 라운드의 계획에 들어가고, 그 구성에만 있는 적 종류도 계획에서 찾는다.
        [Test]
        public void PlanWithBossWaves_PutsThemInRoundPlanAndFindsTheirEnemy()
        {
            var runner = CreateRunner(out _);
            var guard = objects.Add(ScriptableObject.CreateInstance<EnemyTypeAsset>());
            var guardData = new SerializedObject(guard);
            guardData.FindProperty("id").stringValue = "guard";
            guardData.ApplyModifiedPropertiesWithoutUndo();
            var bossWaves = objects.Add(ScriptableObject.CreateInstance<RoundWavesAsset>());
            var wavesData = new SerializedObject(bossWaves);
            var waves = wavesData.FindProperty("waves");
            waves.arraySize = 1;
            var entries = waves.GetArrayElementAtIndex(0).FindPropertyRelative("entries");
            entries.arraySize = 1;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("enemy").objectReferenceValue = guard;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = 2;
            wavesData.ApplyModifiedPropertiesWithoutUndo();
            var planData = new SerializedObject(runner.Plan);
            planData.FindProperty("rounds").GetArrayElementAtIndex(1).FindPropertyRelative("bossWaves").objectReferenceValue = bossWaves;
            planData.ApplyModifiedPropertiesWithoutUndo();

            var rounds = runner.Plan.ToRounds();

            Assert.That(rounds[0].HasBossWaves, Is.False);
            Assert.That(rounds[1].HasBossWaves, Is.True);
            Assert.That(rounds[1].BossWaves.Waves[0].Entries[0].EnemyId, Is.EqualTo("guard"));
            Assert.That(rounds[2].HasBossWaves, Is.False);
            Assert.That(runner.Plan.GetBossWaves(1), Is.SameAs(bossWaves));
            Assert.That(runner.Plan.TryFindEnemy("guard", out var found), Is.True);
            Assert.That(found, Is.SameAs(guard));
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
