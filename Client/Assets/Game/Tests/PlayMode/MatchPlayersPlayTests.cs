using System.Collections;
using System.Linq;
using System.Reflection;
using Game.Core;
using Game.MatchFlow;
using Game.MatchFlow.Dev;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 플레이어가 여러 명인 판(#295)을 개발용 ExtraEmbers로 연다(서버가 부를 순서와 같다). 공유 입력 액션이 켜지고 꺼지는 것과
    /// 여러 컴포넌트의 Update가 시간을 한 번씩만 흘리는지는 실제로 도는 플레이 모드에서만 보인다.
    /// </summary>
    public class MatchPlayersPlayTests : PlayTestFixture
    {
        private const string MatchScenePath = "Assets/Game/Scenes/Match/Match.unity";

        private static void SetField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static object GetField(object target, string name)
        {
            return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        // 꺼 둔 오브젝트에서 값을 정한 뒤 켠다. 켜는 순간 Awake가 불리는 것이 씬에 저장된 값으로 시작하는 것과 같다.
        private static ExtraEmbers NewMatch(int extraCount, out MatchRunner runner)
        {
            var match = new GameObject("Match");
            match.SetActive(false);
            runner = match.AddComponent<MatchRunner>();
            SetField(runner, "playerSpawnPosition", Vector3.up * TestStage.DropHeight);
            var extras = match.AddComponent<ExtraEmbers>();
            SetField(extras, "extraCount", extraCount);
            SetField(extras, "emberPrefab", LoadPrefab(EmberPrefabPath).GetComponent<EmberPlayer>());
            return extras;
        }

        private static EmberPlayer NewLocalEmber()
        {
            var mine = Object.Instantiate(LoadPrefab(EmberPrefabPath));
            mine.name = "Mine";
            mine.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            return mine.GetComponent<EmberPlayer>();
        }

        private static InputAction[] SharedActions(EmberPlayer ember)
        {
            return new (Component Component, string Field)[]
            {
                (ember.GetComponent<PlayerLook>(), "look"), (ember.GetComponent<PlayerMoveInput>(), "move"),
                (ember.GetComponent<PlayerWeapon>(), "fire"), (ember.GetComponent<PlayerWeapon>(), "reload"),
                (ember.GetComponent<PlayerSkillInput>(), "skill1"),
            }.Select(entry => ((InputActionReference)GetField(entry.Component, entry.Field)).action).ToArray();
        }

        [UnityTest]
        public IEnumerator Extras_StartTogether_KeepMyInput_ThroughLeavingAndRestart()
        {
            TestStage.Floor();
            var extras = NewMatch(2, out var runner);
            var created = 0;
            runner.MatchCreated += _ => created++;
            runner.gameObject.SetActive(true);
            var mine = NewLocalEmber();
            yield return null;
            yield return null;

            Assert.That(created, Is.EqualTo(1), "자동 시작과 겹쳐 두 번 시작하지 않는다");
            Assert.That(runner.Current.ConnectedPlayerCount, Is.EqualTo(3));
            Assert.That(runner.Player, Is.SameAs(mine.PlayerUnit));
            var actions = SharedActions(mine);
            Assert.That(actions.Select(action => action.enabled), Has.All.True);
            var others = extras.Extras.ToArray();
            yield return Settle(mine.transform, mine.GetComponent<UnitMotorDriver>());

            // 걸으면 나만 움직인다.
            var before = others.Select(other => other.transform.position).ToArray();
            var start = mine.transform.position;
            HoldKeys(Key.W);
            yield return WaitSeconds(0.5f);
            ReleaseAllKeys();
            Assert.That(TestStage.Flat(mine.transform.position - start), Is.GreaterThan(1f));
            for (var i = 0; i < others.Length; i++)
            {
                Assert.That(TestStage.Flat(others[i].transform.position - before[i]), Is.LessThan(0.05f));
            }

            yield return Tap(Key.F12);
            yield return null;
            Assert.That(runner.Current.ConnectedPlayerCount, Is.EqualTo(2));
            Assert.That(others[1] == null, Is.True, "나간 엠버는 사라진다");
            Assert.That(actions.Select(action => action.enabled), Has.All.True, "남이 나가도 내 입력은 켜져 있다");

            yield return Tap(Key.F11);
            Assert.That(others[0].PlayerUnit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));

            var old = runner.Current;
            runner.Restart();
            yield return null;
            Assert.That(runner.Current, Is.Not.SameAs(old));
            Assert.That(new[] { mine.Match, others[0].Match }, Has.All.SameAs(runner.Current));
            Assert.That(others[0].PlayerUnit.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(actions.Select(action => action.enabled), Has.All.True);
        }

        // 내 엠버(PlayerWeapon.Update)와 남의 엠버(EmberPlayer.Update)의 재장전이 같은 때 끝난다. 두 곳에서 흘리면 절반에 끝난다.
        [UnityTest]
        public IEnumerator AttackAndSkillTime_FlowsOncePerFrame_ForMineAndOthers()
        {
            TestStage.Floor();
            var extras = NewMatch(1, out var runner);
            runner.gameObject.SetActive(true);
            var mine = NewLocalEmber();
            yield return null;
            yield return null;
            var embers = new[] { mine, extras.Extras[0] };
            foreach (var ember in embers)
            {
                Assert.That(ember.Kit.Hero.Attack.TryFire(), Is.True);
                Assert.That(ember.Kit.Hero.Attack.StartReload(), Is.True);
            }

            var reloadTime = mine.Kit.Hero.Attack.Definition.ReloadTime;
            yield return WaitSeconds(reloadTime * 0.5f);
            foreach (var ember in embers)
            {
                Assert.That(ember.Kit.Hero.Attack.ReloadProgress, Is.EqualTo(0.5f).Within(0.05f), ember.name);
            }

            yield return WaitSeconds(reloadTime * 0.5f + 0.1f);
            Assert.That(embers.Select(ember => ember.Kit.Hero.Attack.IsReloading), Has.All.False);

            // 방울 호령은 재장전 속도를 올리므로 재장전을 본 뒤에 쓴다.
            foreach (var ember in embers)
            {
                Assert.That(ember.GetComponent<EmberKitDriver>().UseSkill2(), Is.True);
            }

            yield return WaitSeconds(1f);
            foreach (var ember in embers)
            {
                var skill = ember.Kit.Hero.Abilities.Get(AbilitySlot.Skill2);
                Assert.That(skill.ActiveRemaining, Is.EqualTo(skill.Definition.Duration - 1f).Within(0.05f), ember.name);
            }
        }

        // 호령을 쓴 캐릭터의 오브젝트만 먼저 파괴돼도(유닛은 판에 남음) 남에게 건 효과가 남지 않는다.
        [UnityTest]
        public IEnumerator HornCall_EndsOnOthers_WhenCasterObjectIsDestroyed()
        {
            TestStage.Floor();
            var extras = NewMatch(1, out var runner);
            runner.gameObject.SetActive(true);
            var mine = NewLocalEmber();
            yield return null;
            yield return null;
            var caster = extras.Extras[0];
            var unit = caster.PlayerUnit;
            Assert.That(caster.GetComponent<EmberKitDriver>().UseSkill2(), Is.True);
            yield return WaitUntil(() => mine.Kit.Hero.MoveSpeedMultiplier > 1f, 2f, "호령이 나에게 걸린다");

            Object.Destroy(caster.gameObject);
            yield return null;
            yield return null;

            Assert.That(runner.Current.IsConnectedPlayer(unit), Is.True);
            Assert.That(mine.Kit.Hero.MoveSpeedMultiplier, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(mine.Kit.Hero.Attack.ReloadSpeedMultiplier, Is.EqualTo(1f).Within(1e-5f));
        }

        // 헤드리스 서버처럼 내 캐릭터가 하나도 없는 판. 아무도 공유 입력 액션을 켜지 않는다.
        [UnityTest]
        public IEnumerator WithoutLocalPlayer_EveryoneIsBound_AndNoInputIsEnabled()
        {
            TestStage.Floor();
            var extras = NewMatch(2, out var runner);
            runner.gameObject.SetActive(true);
            yield return null;
            yield return null;

            Assert.That(runner.Current.ConnectedPlayerCount, Is.EqualTo(2));
            Assert.That(runner.Player, Is.Null);
            foreach (var ember in extras.Extras)
            {
                Assert.That(ember.Match, Is.SameAs(runner.Current));
                Assert.That(ember.Kit, Is.Not.Null);
                Assert.That(ember.GetComponent<PlayerLocality>().FirstPersonView.activeSelf, Is.False);
                Assert.That(SharedActions(ember).Select(action => action.enabled), Has.All.False);
            }
        }

        // 실제 Match 씬: 저장된 값은 0명이라 혼자 시작한다. 2명으로 바꾸면 셋이 겹치지 않고 바닥에 서고, 전원이 쓰러지면 패배한다.
        [UnityTest]
        public IEnumerator MatchScene_DefaultIsSolo_AndThreeEmbersStandApart_AndLoseTogether()
        {
            yield return LoadScene(MatchScenePath);
            var runner = Object.FindAnyObjectByType<MatchRunner>();
            var saved = runner.GetComponent<ExtraEmbers>();
            Assert.That(GetField(saved, "extraCount"), Is.EqualTo(0));
            Assert.That(GetField(saved, "emberPrefab"), Is.Not.Null);
            yield return WaitUntil(() => runner.Current != null, 1f, "혼자인 판이 스스로 시작한다");
            Assert.That(runner.Current.ConnectedPlayerCount, Is.EqualTo(1));
            Assert.That(runner.StartingPlayerCount, Is.EqualTo(1));

            // 씬에 저장된 컴포넌트를 2명으로 다시 깨운다(새로 붙여 Awake와 Start가 불리게 한다).
            var prefab = GetField(saved, "emberPrefab");
            Object.DestroyImmediate(saved);
            runner.gameObject.SetActive(false);
            var extras = runner.gameObject.AddComponent<ExtraEmbers>();
            SetField(extras, "extraCount", 2);
            SetField(extras, "emberPrefab", prefab);
            runner.gameObject.SetActive(true);
            yield return WaitUntil(() => runner.Current != null && runner.Current.ConnectedPlayerCount == 3, 1f, "셋이 시작한다");

            Assert.That(runner.Rounds.PlayerScale, Is.EqualTo(1f));
            var mine = PlayerLocality.Local.GetComponent<EmberPlayer>();
            var embers = extras.Extras.Prepend(mine).ToArray();
            foreach (var ember in embers)
            {
                yield return Settle(ember.transform, ember.GetComponent<UnitMotorDriver>());
            }

            foreach (var ember in embers)
            {
                TestContext.WriteLine(ember.name + " " + ember.transform.position.ToString("F3"));
                Assert.That(ember.transform.position.y, Is.EqualTo(mine.transform.position.y).Within(0.05f), "같은 바닥에 선다");
                Assert.That(embers.Where(other => other != ember).Select(other =>
                    TestStage.Flat(other.transform.position - ember.transform.position)), Has.All.GreaterThan(1f));
            }

            yield return Tap(Key.F11);
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
            yield return Tap(Key.F10);
            Assert.That(runner.Current.EndReason, Is.EqualTo(MatchEndReason.AllPlayersDowned));

            yield return null;
            var lost = runner.Current;
            yield return Tap(Key.Enter);
            yield return WaitUntil(() => runner.Current != lost, 0.5f, "Enter로 재시작한다");
            Assert.That(embers.Select(ember => ember.Match), Has.All.SameAs(runner.Current));
        }
    }
}
