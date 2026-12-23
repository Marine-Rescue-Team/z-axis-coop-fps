using System.Collections;
using System.Linq;
using System.Reflection;
using Game.Core;
using Game.MatchFlow;
using Game.MatchFlow.Dev;
using Game.Runtime;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 플레이어 상태 동기화의 표시(#194). 개발용 ExtraEmbers의 showReplicas로 진짜 엠버 셋과 값만 받는 복제 엠버 셋을 한 씬에 세우고,
    /// 피해·쓰러짐·부활·재시작·나감 동안 값과 래그돌, 캡슐이 같은지 본다.
    /// </summary>
    public class ReplicaPlayTests : PlayTestFixture
    {
        private const string MatchScenePath = "Assets/Game/Scenes/Match/Match.unity";

        private static void SetField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static ExtraEmbers AddExtras(GameObject match, int extraCount)
        {
            var extras = match.AddComponent<ExtraEmbers>();
            SetField(extras, "extraCount", extraCount);
            SetField(extras, "showReplicas", true);
            SetField(extras, "emberPrefab", LoadPrefab(EmberPrefabPath).GetComponent<EmberPlayer>());
            return extras;
        }

        private static ExtraEmbers NewMatch(out MatchRunner runner, out EmberPlayer mine)
        {
            TestStage.Floor();
            var match = new GameObject("Match");
            match.SetActive(false);
            runner = match.AddComponent<MatchRunner>();
            SetField(runner, "playerSpawnPosition", Vector3.up * TestStage.DropHeight);
            SetField(runner, "playerReviveDelay", 2f);
            var extras = AddExtras(match, 2);
            match.SetActive(true);
            var instance = Object.Instantiate(LoadPrefab(EmberPrefabPath));
            instance.name = "Mine";
            instance.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            mine = instance.GetComponent<EmberPlayer>();
            return extras;
        }

        // 값은 LateUpdate에서 넘어가고 코루틴은 그 앞에서 깨어나므로, 키로 바꾼 상태는 한 프레임 더 기다린 뒤에 견준다.
        private IEnumerator TapAndSend(Key key)
        {
            yield return Tap(key);
            yield return null;
        }

        private static void AssertSame(EmberPlayer real, EmberPlayer replica, string when)
        {
            var info = when + ": " + real.name;
            var a = real.PlayerUnit;
            var b = replica.PlayerUnit;
            Assert.That(b.IsReplica, Is.True, info);
            Assert.That(b.CaptureSnapshot().EqualsExceptTime(a.CaptureSnapshot()), Is.True,
                info + " " + a.CurrentHealth + " " + a.State + " / " + b.CurrentHealth + " " + b.State);
            Assert.That(b.InvincibleRemaining, Is.EqualTo(a.InvincibleRemaining).Within(0.05f), info);
            var downed = a.State == UnitLifeState.Downed;
            Assert.That(replica.GetComponent<CharacterRagdoll>().IsActive, Is.EqualTo(real.GetComponent<CharacterRagdoll>().IsActive), info);
            Assert.That(replica.GetComponent<CharacterRagdoll>().IsActive, Is.EqualTo(downed && CharacterRagdollHasGraphics), info);
            Assert.That(replica.GetComponent<CharacterController>().enabled, Is.EqualTo(!downed), info);
        }

        private static bool CharacterRagdollHasGraphics =>
            SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        [UnityTest]
        public IEnumerator ThreeRealAndThreeReplicas_StayTheSame()
        {
            var extras = NewMatch(out var runner, out var mine);
            yield return null;
            yield return null;
            var reals = extras.Extras.Prepend(mine).ToArray();
            var replicas = extras.Replicas.ToArray();
            Assert.That(replicas, Has.Length.EqualTo(3));
            Assert.That(runner.Current.ConnectedPlayerCount, Is.EqualTo(3), "복제는 판에 들지 않는다");

            void AssertAll(string when)
            {
                for (var i = 0; i < reals.Length; i++)
                {
                    AssertSame(reals[i], replicas[i], when);
                }
            }

            AssertAll("시작");
            foreach (var replica in replicas)
            {
                yield return Settle(replica.transform, replica.GetComponent<UnitMotorDriver>());
            }

            // F6: 모두 다친다. 셋 모두 같은 체력이다.
            yield return TapAndSend(Key.F6);
            Assert.That(mine.PlayerUnit.CurrentHealth, Is.EqualTo(mine.PlayerUnit.MaxHealth - 30));
            AssertAll("피해");

            // F11: 더한 엠버만 쓰러지고, 부활하고, 무적이 끝날 때까지 매 프레임 견준다.
            yield return TapAndSend(Key.F11);
            Assert.That(replicas.Select(replica => replica.PlayerUnit.State),
                Is.EqualTo(new[] { UnitLifeState.Alive, UnitLifeState.Downed, UnitLifeState.Downed }));
            var sawRevive = false;
            var stood = replicas[1].transform.position;
            for (var i = 0; i < FramesFor(6f); i++)
            {
                AssertAll("프레임 " + i);
                sawRevive |= replicas[1].PlayerUnit.IsInvincible;
                yield return null;
            }

            Assert.That(sawRevive, Is.True);
            Assert.That(replicas[1].PlayerUnit.IsInvincible, Is.False, "받은 뒤 스스로 줄어 끝난다");
            Assert.That(TestStage.Flat(replicas[1].transform.position - stood), Is.LessThan(0.05f));

            // 쓰러진 채 재시작.
            yield return TapAndSend(Key.F11);
            runner.Restart();
            yield return null;
            yield return null;
            AssertAll("재시작");
            Assert.That(replicas.Select(replica => replica.PlayerUnit.State), Has.All.EqualTo(UnitLifeState.Alive));

            // 나감: 진짜와 복제가 함께 사라지고 나머지는 그대로다.
            yield return TapAndSend(Key.F12);
            Assert.That(replicas[2] == null, Is.True);
            Assert.That(extras.Replicas.Count(), Is.EqualTo(2));
            Assert.That(MatchViews.Teammates.Count, Is.EqualTo(3), "더한 엠버 하나와 복제 둘");
            AssertSame(reals[0], replicas[0], "나간 뒤");
            AssertSame(reals[1], replicas[1], "나간 뒤");
        }

        // 판도 MatchRunner도 없는 씬. 이미 쓰러진 값을 처음 받고, 내 캐릭터 지정은 그 뒤에 온다.
        [UnityTest]
        public IEnumerator WithoutAnyMatch_FirstValueIsDowned_ThenBecomesMine()
        {
            TestStage.Floor();
            Physics.SyncTransforms();
            var ember = Object.Instantiate(LoadPrefab(EmberPrefabPath), Vector3.up * TestStage.DropHeight, Quaternion.identity)
                .GetComponent<EmberPlayer>();
            ember.ApplySnapshot(new PlayerSnapshot(1,
                new UnitSnapshot(0, 100, UnitLifeState.Downed, 0f, System.Numerics.Vector3.UnitX), 10, 100));
            yield return null;
            yield return null;

            Assert.That(ember.GetComponent<CharacterRagdoll>().IsActive, Is.EqualTo(CharacterRagdollHasGraphics));
            Assert.That(ember.transform.position.y, Is.LessThan(TestStage.DropHeight), "쓰러진 캡슐은 바닥에 놓인다");
            Assert.That(ember.GetComponent<DownedThirdPersonView>().IsDowned, Is.False);

            ember.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            yield return null;
            Assert.That(ember.GetComponent<DownedThirdPersonView>().IsDowned, Is.True);
            Assert.That(MatchViews.LocalPlayer.State, Is.EqualTo(UnitLifeState.Downed));

            ember.ApplySnapshot(new PlayerSnapshot(1, new UnitSnapshot(100, 100, UnitLifeState.Alive, 3f), 10, 100));
            Assert.That(ember.GetComponent<CharacterRagdoll>().IsActive, Is.False);
            yield return Settle(ember.transform, ember.GetComponent<UnitMotorDriver>());
            var start = ember.transform.position;
            HoldKeys(Key.W);
            yield return WaitSeconds(0.5f);
            ReleaseAllKeys();
            Assert.That(TestStage.Flat(ember.transform.position - start), Is.GreaterThan(1f), "내 복제 캐릭터는 걸을 수 있다");
        }

        // 실제 Match 씬: 꺼진 채 저장돼 있고, 켜면 내 엠버의 복제가 같은 바닥에 선다.
        [UnityTest]
        public IEnumerator MatchScene_SavedOff_AndReplicaStandsOnTheSameFloor()
        {
            yield return LoadScene(MatchScenePath);
            var runner = Object.FindAnyObjectByType<MatchRunner>();
            var saved = runner.GetComponent<ExtraEmbers>();
            Assert.That(typeof(ExtraEmbers).GetField("showReplicas", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(saved), Is.False);
            yield return WaitUntil(() => runner.Current != null, 1f, "혼자인 판이 시작한다");
            Assert.That(MatchViews.Teammates, Is.Empty, "혼자 하는 판에는 팀원 줄이 없다");
            Object.DestroyImmediate(saved);
            runner.gameObject.SetActive(false);
            var extras = AddExtras(runner.gameObject, 2);
            runner.gameObject.SetActive(true);
            yield return WaitUntil(() => extras.Replicas.Count() == 3 && runner.Current.ConnectedPlayerCount == 3, 1f, "셋과 복제 셋이 선다");

            var mine = PlayerLocality.Local.GetComponent<EmberPlayer>();
            var reals = extras.Extras.Prepend(mine).ToArray();
            var replicas = extras.Replicas.ToArray();
            var eyes = mine.transform.position + Vector3.up * 1.6f;
            for (var k = 0; k < 8; k++)
            {
                var direction = Quaternion.Euler(0f, 45f * k, 0f) * Vector3.forward;
                var open = Physics.Raycast(eyes, direction, out var hit, 20f) ? hit.distance.ToString("F1") + " " + hit.collider.name : "-";
                TestContext.WriteLine(direction.ToString("F1") + " " + open);
            }

            TestContext.WriteLine("내 앞 " + mine.transform.forward.ToString("F2"));
            for (var i = 0; i < 3; i++)
            {
                yield return Settle(replicas[i].transform, replicas[i].GetComponent<UnitMotorDriver>());
                TestContext.WriteLine(replicas[i].name + " " + replicas[i].transform.position.ToString("F2"));
                Assert.That(replicas[i].transform.position.y, Is.EqualTo(reals[i].transform.position.y).Within(0.1f));
            }

            yield return TapAndSend(Key.F10);
            AssertSame(mine, replicas[0], "내 엠버가 쓰러짐");
            Assert.That(replicas[0].PlayerUnit.State, Is.EqualTo(UnitLifeState.Downed));
        }
    }
}
