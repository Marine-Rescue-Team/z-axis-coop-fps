using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Data;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.MatchFlow.Tests
{
    // 플레이어가 여러 명인 판(#295). 바깥(서버)이 부르는 순서대로 부르고, 캐릭터는 실제 엠버 프리팹을 쓴다.
    // EditMode에서는 Awake·Start·Update가 불리지 않는다. Attach로 붙고 시간은 직접 흘린다.
    public class MatchPlayersTests
    {
        private const string EmberPrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";
        private const string PlanPath = "Assets/Game/Data/Waves/MatchPlanPlaceholder.asset";

        private MatchFlowTestObjects objects;
        private MatchRunner runner;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
            runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        private EmberPlayer NewEmber(bool local = false)
        {
            var instance = objects.Add(UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(EmberPrefabPath)));
            if (local)
            {
                instance.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            }

            var ember = instance.GetComponent<EmberPlayer>();
            ember.Attach(runner);
            return ember;
        }

        // 판을 열고 엠버 count명을 지정한다. localIndex번째가 내 캐릭터이고, -1이면 내 캐릭터가 없다(헤드리스 서버).
        private EmberPlayer[] OpenWithEmbers(int count, int localIndex = -1)
        {
            runner.OpenMatch();
            var embers = new EmberPlayer[count];
            for (var i = 0; i < count; i++)
            {
                embers[i] = NewEmber(i == localIndex);
                embers[i].AssignPlayer(runner.AddPlayer());
            }

            return embers;
        }

        private static void Down(EmberPlayer ember)
        {
            var unit = ember.PlayerUnit;
            unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
        }

        private static bool InputEnabled(EmberPlayer ember)
        {
            var states = new[]
            {
                ember.GetComponent<PlayerMoveInput>().enabled, ember.GetComponent<PlayerSkillInput>().enabled,
                ember.GetComponent<PlayerWeapon>().enabled,
            };
            Assert.That(states.Distinct().Count(), Is.EqualTo(1), "이동, 스킬, 무기는 함께 켜지고 꺼진다");
            return states[0];
        }

        // ---- 열기, 넣기, 빼기, 시작 ----

        [Test]
        public void OpenAddStart_WaitsUntilStarted_AndAnnouncesOnlyTheStartedMatch()
        {
            var created = new List<MatchState>();
            runner.MatchCreated += source => created.Add(source.Current.State);

            var match = runner.OpenMatch();
            var first = runner.AddPlayer();
            var second = runner.AddPlayer();

            Assert.That(match.State, Is.EqualTo(MatchState.Waiting));
            Assert.That(runner.Waiting, Is.SameAs(match));
            Assert.That(runner.Current, Is.Null, "시작 전에는 웨이브 등이 붙을 판이 없다");
            Assert.That(created, Is.Empty);
            Assert.That(match.ConnectedPlayerCount, Is.EqualTo(2));
            Assert.That(first, Is.Not.SameAs(second));

            runner.StartMatch();

            Assert.That(runner.Current, Is.SameAs(match));
            Assert.That(runner.Waiting, Is.Null);
            Assert.That(created, Is.EqualTo(new[] { MatchState.InProgress }));
            Assert.Throws<InvalidOperationException>(() => runner.AddPlayer(), "시작한 뒤에는 넣을 수 없다");
            Assert.Throws<InvalidOperationException>(() => runner.StartMatch());
        }

        [Test]
        public void SoloMatch_StillStartsWithOnePlayer()
        {
            Assert.That(runner.AutoStart, Is.True);

            runner.Restart();

            Assert.That(runner.Current.ConnectedPlayerCount, Is.EqualTo(1));
            Assert.That(runner.Current.IsConnectedPlayer(runner.Player), Is.True);
            Assert.That(runner.StartingPlayerCount, Is.EqualTo(1));
        }

        [Test]
        public void RemovePlayer_UnknownOrNull_ReturnsFalse()
        {
            runner.OpenMatch();
            var unit = runner.AddPlayer();

            Assert.That(runner.RemovePlayer(null), Is.False);
            Assert.That(runner.RemovePlayer(unit), Is.True);
            Assert.That(runner.RemovePlayer(unit), Is.False);
            Assert.That(runner.Waiting.ConnectedPlayerCount, Is.Zero);
        }

        // ---- 인원별 보정 ----

        // 0명과 4명 이상은 게임에 없지만 예외로 멈추지 않고 가까운 인원의 보정을 쓴다.
        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(3, 3)]
        [TestCase(4, 3)]
        public void Scaling_UsesPlayersConnectedAtStart(int count, int expected)
        {
            MatchFlowTestObjects.Set(runner, "plan", AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(PlanPath));
            runner.OpenMatch();
            var leaving = runner.AddPlayer();
            for (var i = 0; i < count; i++)
            {
                runner.AddPlayer();
            }

            runner.RemovePlayer(leaving);
            runner.StartMatch();

            Assert.That(runner.StartingPlayerCount, Is.EqualTo(expected));
            Assert.That(runner.Rounds.PlayerCount, Is.EqualTo(expected));
            Assert.That(runner.Rounds.PlayerScale, Is.EqualTo(PlayerCountScaling.GetScale(expected)));
            Assert.DoesNotThrow(() => runner.Current.Tick(0.1f));
        }

        [Test]
        public void Scaling_DoesNotChangeWhenSomeoneLeaves_ButRestartUsesRemaining()
        {
            MatchFlowTestObjects.Set(runner, "plan", AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(PlanPath));
            var embers = OpenWithEmbers(3);
            runner.StartMatch();
            var rounds = runner.Rounds;

            runner.RemovePlayer(embers[2].PlayerUnit);

            Assert.That(runner.Rounds, Is.SameAs(rounds));
            Assert.That(runner.StartingPlayerCount, Is.EqualTo(3));

            runner.Restart();

            Assert.That(runner.StartingPlayerCount, Is.EqualTo(2));
        }

        [Test]
        public void ClearedRounds_WinTheMatchOpenedFromOutside()
        {
            MatchFlowTestObjects.Set(runner, "plan", AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(PlanPath));
            OpenWithEmbers(3);
            runner.StartMatch();
            for (var i = 0; i < 100 && runner.Rounds.SkipSection(); i++)
            {
            }

            runner.Current.Tick(0.1f);

            Assert.That(runner.Current.State, Is.EqualTo(MatchState.Won));
        }

        // ---- 캐릭터 연결 ----

        [Test]
        public void Headless_EveryAssignedEmberIsBoundAndTimeFlows_WithoutInputOrHud()
        {
            var embers = OpenWithEmbers(3);
            runner.StartMatch();

            Assert.That(runner.Player, Is.Null);
            Assert.That(MatchViews.LocalPlayer, Is.Null);
            Assert.That(MatchViews.LocalAbilities, Is.Null);
            Assert.That(embers.Select(ember => ember.PlayerUnit).Distinct().Count(), Is.EqualTo(3));
            foreach (var ember in embers)
            {
                var weapon = ember.GetComponent<PlayerWeapon>();
                var driver = ember.GetComponent<EmberKitDriver>();
                Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(ember.PlayerUnit));
                Assert.That(ember.Kit.Hero.Unit, Is.SameAs(ember.PlayerUnit));
                Assert.That(weapon.Attack, Is.SameAs(ember.Kit.Hero.Attack));
                Assert.That(driver.Kit, Is.SameAs(ember.Kit));
                Assert.That(driver.enabled, Is.True, "스킬 시간이 흐른다");
                Assert.That(InputEnabled(ember), Is.False);

                Assert.That(weapon.Attack.TryFire(), Is.True);
                Assert.That(weapon.Attack.StartReload(), Is.True);
                ember.TickWeapon(weapon.Attack.Definition.ReloadTime + 0.01f);
                Assert.That(weapon.Attack.IsReloading, Is.False, "재장전 시간이 흐른다");
            }

            embers[0].PlayerUnit.TakeDamage(new DamageInfo(30, DamageKind.NormalAttack));
            Assert.That(embers[1].PlayerUnit.CurrentHealth, Is.EqualTo(embers[1].PlayerUnit.MaxHealth), "체력은 각자의 것이다");
        }

        [Test]
        public void OnlyTheLocalEmberGetsInputAndHud_WhicheverSeatItHas()
        {
            var embers = OpenWithEmbers(3, localIndex: 1);
            Assert.That(InputEnabled(embers[1]), Is.False, "시작 전에는 움직이지 않는다");

            runner.StartMatch();

            Assert.That(embers.Select(InputEnabled), Is.EqualTo(new[] { false, true, false }));
            Assert.That(runner.Player, Is.SameAs(embers[1].PlayerUnit));
            embers[1].PlayerUnit.TakeDamage(new DamageInfo(7, DamageKind.NormalAttack));
            Assert.That(MatchViews.LocalPlayer.CurrentHealth, Is.EqualTo(embers[1].PlayerUnit.CurrentHealth));
            Assert.That(MatchViews.LocalAbilities.Get(AbilitySlot.Skill2).IsActive, Is.False);
            Assert.That(embers[0].GetComponent<EmberKitDriver>().UseSkill2(), Is.True);
            Assert.That(MatchViews.LocalAbilities.Get(AbilitySlot.Skill2).IsActive, Is.False, "남의 스킬은 내 HUD에 나오지 않는다");
            Assert.That(embers[1].GetComponent<EmberKitDriver>().UseSkill2(), Is.True);
            Assert.That(MatchViews.LocalAbilities.Get(AbilitySlot.Skill2).IsActive, Is.True);
        }

        // 내 캐릭터의 Attack은 PlayerWeapon.Update가 흘린다. 여기서도 흘리면 두 배로 빨라진다.
        [Test]
        public void TickWeapon_DoesNothingForLocalEmber_OrWhenMatchIsNotRunning()
        {
            var embers = OpenWithEmbers(2, localIndex: 0);
            var other = embers[1].Kit.Hero.Attack;
            other.TryFire();
            Assert.That(other.StartReload(), Is.True);
            embers[1].TickWeapon(100f);
            Assert.That(other.IsReloading, Is.True, "시작 전");
            runner.StartMatch();

            var mine = embers[0].Kit.Hero.Attack;
            mine.TryFire();
            Assert.That(mine.StartReload(), Is.True);
            embers[0].TickWeapon(100f);
            Assert.That(mine.IsReloading, Is.True, "내 캐릭터");

            runner.Current.Base.TakeDamage(new DamageInfo(runner.Current.Base.MaxDurability, DamageKind.NormalAttack));
            Assert.That(runner.Current.IsEnded, Is.True);
            embers[1].TickWeapon(100f);
            Assert.That(other.IsReloading, Is.True, "끝난 뒤");
            Assert.That(embers[1].GetComponent<EmberKitDriver>().enabled, Is.False);
        }

        [Test]
        public void AssignedEmber_ChangingLocality_KeepsUnitAndKit_AndMovesInputAndHud()
        {
            var embers = OpenWithEmbers(2, localIndex: 0);
            runner.StartMatch();
            var kits = embers.Select(ember => ember.Kit).ToArray();
            var units = embers.Select(ember => ember.PlayerUnit).ToArray();

            embers[0].GetComponent<PlayerLocality>().IsLocalPlayer = false;

            Assert.That(runner.Player, Is.Null);
            Assert.That(MatchViews.LocalPlayer, Is.Null);
            Assert.That(MatchViews.LocalAbilities, Is.Null);
            Assert.That(InputEnabled(embers[0]), Is.False);
            Assert.That(embers[0].GetComponent<EmberKitDriver>().enabled, Is.True);

            embers[1].GetComponent<PlayerLocality>().IsLocalPlayer = true;

            Assert.That(runner.Player, Is.SameAs(units[1]));
            Assert.That(MatchViews.LocalPlayer, Is.Not.Null);
            Assert.That(MatchViews.LocalAbilities, Is.Not.Null);
            Assert.That(InputEnabled(embers[1]), Is.True);
            Assert.That(embers.Select(ember => ember.Kit), Is.EqualTo(kits));
            Assert.That(embers.Select(ember => ember.PlayerUnit), Is.EqualTo(units));
        }

        [Test]
        public void AssignPlayer_RejectsUnitsThatAreNotFreePlayersOfThisMatch()
        {
            var embers = OpenWithEmbers(1);
            var late = NewEmber();
            var enemy = runner.Waiting.Registry.Create(embers[0].PlayerUnit.Definition, Team.Enemy, default);

            Assert.Throws<ArgumentNullException>(() => late.AssignPlayer(null));
            Assert.Throws<ArgumentException>(() => late.AssignPlayer(enemy));
            Assert.Throws<InvalidOperationException>(() => late.AssignPlayer(embers[0].PlayerUnit));
            Assert.That(late.PlayerUnit, Is.Null);
            Assert.That(embers[0].PlayerUnit, Is.Not.Null);
        }

        // ---- 패배, 이탈 ----

        [Test]
        public void ThreePlayers_LoseOnlyWhenAllAreDowned()
        {
            var embers = OpenWithEmbers(3);
            runner.StartMatch();

            Down(embers[0]);
            Down(embers[1]);
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
            Down(embers[2]);

            Assert.That(runner.Current.EndReason, Is.EqualTo(MatchEndReason.AllPlayersDowned));
        }

        [Test]
        public void Leaving_ReleasesTheCharacter_AndReevaluatesDefeatWithTheRest()
        {
            var embers = OpenWithEmbers(3);
            runner.StartMatch();
            var leaving = embers[2].PlayerUnit;
            var kitChanges = 0;
            embers[2].KitChanged += _ => kitChanges++;

            Down(embers[0]);
            Assert.That(runner.RemovePlayer(leaving), Is.True);

            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(leaving.IsRemoved, Is.True);
            Assert.That(embers[2].PlayerUnit, Is.Null);
            Assert.That(embers[2].Kit, Is.Null);
            Assert.That(embers[2].Match, Is.Null);
            Assert.That(embers[2].GetComponent<UnitLink>().Unit, Is.Null);
            Assert.That(kitChanges, Is.EqualTo(1));

            Down(embers[1]);
            Assert.That(runner.Current.EndReason, Is.EqualTo(MatchEndReason.AllPlayersDowned));
        }

        [Test]
        public void LastStandingPlayerLeaving_LosesWhenTheRestAreDowned()
        {
            var embers = OpenWithEmbers(3);
            runner.StartMatch();
            Down(embers[0]);
            Down(embers[1]);

            runner.RemovePlayer(embers[2].PlayerUnit);

            Assert.That(runner.Current.EndReason, Is.EqualTo(MatchEndReason.AllPlayersDowned));
        }

        // 적은 유닛 목록의 살아 있는 플레이어 가운데 가까운 쪽을 노린다. 셋 다 그 후보다.
        [Test]
        public void EnemiesCanTargetEveryPlayer()
        {
            var embers = OpenWithEmbers(3);
            runner.StartMatch();
            var buffer = new List<Unit>();

            foreach (var ember in embers)
            {
                Assert.That(TargetSelector.NearestAlivePlayer(runner.Current.Registry, ember.PlayerUnit.Position, buffer),
                    Is.SameAs(ember.PlayerUnit));
            }
        }

        // ---- 방울 호령 ----

        private static void UseHornCall(EmberPlayer ember)
        {
            var driver = ember.GetComponent<EmberKitDriver>();
            Assert.That(driver.UseSkill2(), Is.True);
            ember.Kit.Tick(ember.Kit.Definition.HornCallWindUp);
            Assert.That(ember.Kit.IsHornCallActive, Is.True);
        }

        [Test]
        public void HornCall_ReachesEveryPlayerInRange_AndSkipsThoseWhoLeft()
        {
            var embers = OpenWithEmbers(3);
            runner.StartMatch();

            UseHornCall(embers[1]);

            Assert.That(embers[1].Kit.HornCallTargets, Is.EquivalentTo(embers.Select(ember => ember.Kit.Hero)));
            Assert.That(embers.Select(ember => ember.Kit.Hero.MoveSpeedMultiplier), Has.All.GreaterThan(1f));

            runner.RemovePlayer(embers[2].PlayerUnit);
            Assert.That(runner.PlayerHeroes, Is.EqualTo(new[] { embers[0].Kit.Hero, embers[1].Kit.Hero }));
            UseHornCall(embers[0]);

            Assert.That(embers[0].Kit.HornCallTargets, Is.EquivalentTo(new[] { embers[0].Kit.Hero, embers[1].Kit.Hero }));
        }

        // 쓴 사람의 Kit이 더 흐르지 않게 돼도(완전히 빠짐, 연결 해제. 오브젝트 파괴도 이 길) 남에게 건 효과는 원래 지속 시간에 끝난다.
        [TestCase(true)]
        [TestCase(false)]
        public void HornCall_LastsItsDurationOnOthers_WhenCastersKitIsReleased(bool removed)
        {
            var embers = OpenWithEmbers(3);
            runner.StartMatch();
            var caster = embers[1].Kit;
            UseHornCall(embers[1]);
            var duration = caster.Definition.HornCall.Duration;
            caster.Tick(duration * 0.25f);
            var other = embers[0].Kit.Hero;
            var buffed = other.MoveSpeedMultiplier;
            Assert.That(buffed, Is.GreaterThan(1f));

            if (removed)
            {
                runner.RemovePlayer(embers[1].PlayerUnit);
            }
            else
            {
                embers[1].GetComponent<EmberKitDriver>().Unbind();
            }

            runner.Current.Tick(duration * 0.74f);
            Assert.That(other.MoveSpeedMultiplier, Is.EqualTo(buffed));
            Assert.That(other.Attack.ReloadSpeedMultiplier, Is.GreaterThan(1f));

            runner.Current.Tick(duration * 0.02f);
            Assert.That(other.MoveSpeedMultiplier, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(other.Attack.ReloadSpeedMultiplier, Is.EqualTo(1f).Within(1e-5f));
            runner.Current.Tick(duration);
            Assert.That(other.MoveSpeedMultiplier, Is.EqualTo(1f).Within(1e-5f), "두 번 되돌리지 않는다");
        }

        [Test]
        public void AddAlly_AddsToPlayers_AndPlayersAreAlreadyCandidates()
        {
            var embers = OpenWithEmbers(2);
            runner.StartMatch();
            var unit = runner.Current.Registry.Create(embers[0].PlayerUnit.Definition, Team.Player, embers[0].PlayerUnit.Position);
            var ally = new EmberKit(runner.Current.Registry, unit, embers[0].Kit.Hero.Attack.Definition,
                embers[0].Kit.Definition, Array.Empty<Hero>).Hero;

            Assert.That(embers[0].AddAlly(embers[1].Kit.Hero), Is.False);
            Assert.That(embers[0].AddAlly(ally), Is.True);
            UseHornCall(embers[0]);

            Assert.That(embers[0].Kit.HornCallTargets, Is.EquivalentTo(new[] { embers[0].Kit.Hero, embers[1].Kit.Hero, ally }));
        }

        // ---- 재시작, 출발 위치 ----

        [Test]
        public void Restart_RebindsEveryRemainingPlayerToANewUnit()
        {
            var embers = OpenWithEmbers(3, localIndex: 1);
            runner.StartMatch();
            runner.RemovePlayer(embers[0].PlayerUnit);
            Down(embers[1]);
            Down(embers[2]);
            Assert.That(runner.CanRestart, Is.True);
            var oldUnits = embers.Select(ember => ember.PlayerUnit).ToArray();

            runner.RequestRestart();

            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(runner.Current.ConnectedPlayerCount, Is.EqualTo(2));
            Assert.That(embers[0].PlayerUnit, Is.Null);
            foreach (var index in new[] { 1, 2 })
            {
                var ember = embers[index];
                Assert.That(ember.PlayerUnit, Is.Not.SameAs(oldUnits[index]));
                Assert.That(runner.Current.IsConnectedPlayer(ember.PlayerUnit), Is.True);
                Assert.That(ember.PlayerUnit.State, Is.EqualTo(UnitLifeState.Alive));
                Assert.That(ember.Match, Is.SameAs(runner.Current));
                Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(ember.PlayerUnit));
            }

            Assert.That(runner.PlayerHeroes, Is.EqualTo(new[] { embers[1].Kit.Hero, embers[2].Kit.Hero }));
            Assert.That(runner.Player, Is.SameAs(embers[1].PlayerUnit));
            Assert.That(InputEnabled(embers[1]), Is.True);
            Assert.That(InputEnabled(embers[2]), Is.False);
        }

        // 새 판 알림 안에서 다시 재시작해도(듣는 쪽이 연달아 새 판을 만들어도) 캐릭터는 마지막 판에 이어진다.
        [Test]
        public void RestartInsideMatchCreated_StillBindsToTheLastMatch()
        {
            var restarted = false;
            runner.MatchCreated += source =>
            {
                if (!restarted)
                {
                    restarted = true;
                    source.Restart();
                }
            };
            var embers = OpenWithEmbers(3);

            runner.StartMatch();

            Assert.That(embers.Select(ember => ember.Match), Has.All.SameAs(runner.Current));
            Assert.That(embers.Select(ember => runner.Current.IsConnectedPlayer(ember.PlayerUnit)), Has.All.True);
        }

        [Test]
        public void OpenMatch_AfterAMatch_ReleasesItsPlayers()
        {
            var embers = OpenWithEmbers(2, localIndex: 0);
            runner.StartMatch();
            var old = runner.Current;

            var opened = runner.OpenMatch();

            Assert.That(old.ConnectedPlayerCount, Is.Zero);
            Assert.That(embers.Select(ember => ember.PlayerUnit), Has.All.Null);
            Assert.That(opened.ConnectedPlayerCount, Is.Zero);
            Assert.That(MatchViews.Match, Is.Null);
            Assert.That(MatchViews.LocalPlayer, Is.Null);

            embers[0].AssignPlayer(runner.AddPlayer());
            runner.StartMatch();
            Assert.That(runner.Current.IsConnectedPlayer(embers[0].PlayerUnit), Is.True);
            Assert.That(runner.Player, Is.SameAs(embers[0].PlayerUnit));
        }

        [Test]
        public void SpawnPositions_DoNotOverlap_AndFreedOneIsReused()
        {
            var embers = OpenWithEmbers(3);
            AssertApart(embers);
            var freed = embers[1].PlayerUnit.Position;

            runner.RemovePlayer(embers[1].PlayerUnit);
            embers[1].AssignPlayer(runner.AddPlayer());

            Assert.That(embers[1].PlayerUnit.Position, Is.EqualTo(freed));
            runner.StartMatch();
            runner.Restart();
            AssertApart(embers);
        }

        private static void AssertApart(EmberPlayer[] embers)
        {
            for (var i = 0; i < embers.Length; i++)
            {
                for (var j = i + 1; j < embers.Length; j++)
                {
                    Assert.That(Vector3.Distance(embers[i].transform.position, embers[j].transform.position),
                        Is.GreaterThanOrEqualTo(1f), $"{i}-{j}");
                }
            }
        }
    }
}
