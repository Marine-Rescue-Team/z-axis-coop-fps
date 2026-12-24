using System.Linq;
using System.Runtime.InteropServices;
using Game.Core;
using Game.Runtime;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.MatchFlow.Tests
{
    // 플레이어 상태를 값으로 꺼내 판이 없는 캐릭터에 적용하기(#194). 실제 엠버 프리팹을 쓴다.
    // 서버 쪽 캐릭터는 MatchRunner에 붙고, 클라 쪽 캐릭터는 MatchRunner 없이 값만 받는다.
    public class PlayerSnapshotTests
    {
        private const string EmberPrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";

        private MatchFlowTestObjects objects;
        private MatchRunner runner;
        private EmberPlayer server;
        private EmberPlayer client;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
            MatchViews.Clear();
            runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            runner.OpenMatch();
            server = NewEmber("Server");
            server.Attach(runner);
            server.AssignPlayer(runner.AddPlayer());
            runner.StartMatch();
            client = NewEmber("Client");
            client.transform.position = new Vector3(100f, 0f, 0f);
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        private EmberPlayer NewEmber(string name)
        {
            var instance = objects.Add(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(EmberPrefabPath)));
            instance.name = name;
            return instance.GetComponent<EmberPlayer>();
        }

        private static void Hit(EmberPlayer ember, int amount)
        {
            ember.PlayerUnit.TakeDamage(new DamageInfo(amount, DamageKind.NormalAttack));
        }

        private static void Down(EmberPlayer ember)
        {
            Hit(ember, ember.PlayerUnit.MaxHealth);
        }

        private void Send()
        {
            client.ApplySnapshot(server.CaptureSnapshot());
        }

        private static ITeammateView[] TeammatesWith(Unit unit)
        {
            return MatchViews.Teammates.Where(mate => mate.Unit != null && mate.Unit.CurrentHealth == unit.CurrentHealth).ToArray();
        }

        [Test]
        public void Snapshot_IsASmallPlainValue()
        {
            // 네트워크 직렬화는 공개 필드만 본다. 공개 필드가 아닌 값이 끼면 조용히 빠진다.
            foreach (var type in new[] { typeof(PlayerSnapshot), typeof(UnitSnapshot) })
            {
                var all = type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic);
                Assert.That(all.Select(field => field.IsPublic), Has.All.True, type.Name);
            }

            Assert.That(Marshal.SizeOf<PlayerSnapshot>(), Is.LessThanOrEqualTo(64));
        }

        [Test]
        public void Capture_WithoutUnit_IsDefault()
        {
            Assert.That(client.CaptureSnapshot().HasUnit, Is.False);
            Send();
            Assert.That(client.CaptureSnapshot().HasUnit, Is.False, "복제는 보낼 값의 출처가 아니다");
        }

        [Test]
        public void RoundTrip_HealthDownedReviveAndGauge()
        {
            Send();
            var replica = client.PlayerUnit;
            Assert.That(replica.IsReplica, Is.True);
            Assert.That(replica, Is.SameAs(client.GetComponent<UnitLink>().Unit));
            Assert.That(client.Kit, Is.Null);
            Assert.That(client.Match, Is.Null);
            Assert.That(client.transform.position, Is.EqualTo(new Vector3(100f, 0f, 0f)), "자리는 바꾸지 않는다");

            Hit(server, 30);
            Send();
            Assert.That(replica.CurrentHealth, Is.EqualTo(server.PlayerUnit.CurrentHealth));

            Down(server);
            Send();
            Assert.That(replica.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(client.GetComponent<CharacterController>().enabled, Is.False, "쓰러진 캡슐은 판정에서 빠진다");

            var ground = client.transform.position;
            runner.Current.Registry.Revive(server.PlayerUnit);
            Send();
            Assert.That(client.PlayerUnit, Is.SameAs(replica), "부활은 같은 유닛이다");
            Assert.That(replica.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(replica.InvincibleRemaining, Is.EqualTo(server.PlayerUnit.InvincibleRemaining).And.GreaterThan(0f));
            Assert.That(client.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(client.transform.position, Is.EqualTo(ground));
        }

        [Test]
        public void Revive_StandsWhereTheObjectIsNow_NotWhereItWasLastFrame()
        {
            // 위치 동기화가 부활 자리로 먼저 옮긴 같은 프레임에 부활 값이 온다. 옛 자리로 되돌리면 안 된다.
            Down(server);
            Send();
            client.transform.position = new Vector3(200f, 1f, 0f);
            runner.Current.Registry.Revive(server.PlayerUnit);

            Send();

            Assert.That(client.transform.position, Is.EqualTo(new Vector3(200f, 1f, 0f)));
        }

        [Test]
        public void FirstValueIsDowned_StartsFallen()
        {
            Down(server);

            Send();

            Assert.That(client.PlayerUnit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(client.GetComponent<CharacterController>().enabled, Is.False);
        }

        [Test]
        public void Restart_BindsAFreshUnit_WithoutReviving()
        {
            Down(server);
            Send();
            var old = client.PlayerUnit;
            var revived = 0;
            old.Revived += _ => revived++;

            runner.Restart();
            Send();

            Assert.That(client.PlayerUnit, Is.Not.SameAs(old));
            Assert.That(client.PlayerUnit.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(client.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(revived, Is.Zero);
            Assert.That(MatchViews.Teammates.Count, Is.EqualTo(2), "다시 이어져도 팀원 줄이 늘지 않는다");
        }

        [Test]
        public void Leaving_ReleasesTheReplica_AndMayComeBack()
        {
            client.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            Send();
            var old = client.PlayerUnit;

            runner.RemovePlayer(server.PlayerUnit);
            Send();
            Send();

            Assert.That(old.IsRemoved, Is.True);
            Assert.That(client.PlayerUnit, Is.Null);
            Assert.That(client.GetComponent<UnitLink>().Unit, Is.Null);
            Assert.That(client.GetComponent<PlayerMoveInput>().enabled, Is.False);
            Assert.That(MatchViews.LocalPlayer, Is.Null);
            Assert.That(MatchViews.LocalAbilities, Is.Null);
            Assert.That(MatchViews.Teammates, Is.Empty);

            client.ApplySnapshot(new PlayerSnapshot(9, new UnitSnapshot(5, 100, UnitLifeState.Alive), 0, 1));
            Assert.That(client.PlayerUnit.CurrentHealth, Is.EqualTo(5));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LocalCharacter_FillsHud_WhicheverComesFirst(bool localFirst)
        {
            var locality = client.GetComponent<PlayerLocality>();
            if (localFirst)
            {
                locality.IsLocalPlayer = true;
            }

            Hit(server, 40);
            server.Kit.Hero.Gauge.Charge(new DamageInfo(500, DamageKind.NormalAttack, server.PlayerUnit));
            Send();
            locality.IsLocalPlayer = true;

            Assert.That(MatchViews.LocalPlayer.CurrentHealth, Is.EqualTo(server.PlayerUnit.CurrentHealth));
            var view = MatchViews.LocalAbilities;
            Assert.That(view.GaugeCurrent, Is.EqualTo(500));
            Assert.That(view.GaugeMax, Is.EqualTo(server.Kit.Hero.Gauge.Max));
            Assert.That(view.Get(AbilitySlot.Ultimate).IsAssigned, Is.True, "게이지는 궁극기 칸에 보인다");
            Assert.That(view.Get(AbilitySlot.Ultimate).CanUse, Is.False);
            Assert.That(view.Get(AbilitySlot.Skill1).IsAssigned, Is.False, "대기시간을 모르는 칸은 비워 둔다(#195)");
            Assert.That(client.GetComponent<PlayerMoveInput>().enabled, Is.True);
            Assert.That(MatchViews.Teammates.Count, Is.EqualTo(1), "내 캐릭터는 팀원 줄에 없다");

            server.Kit.Hero.Gauge.Charge(new DamageInfo(100000, DamageKind.NormalAttack, server.PlayerUnit));
            Send();
            Assert.That(MatchViews.LocalAbilities, Is.SameAs(view));
            Assert.That(view.Get(AbilitySlot.Ultimate).CanUse, Is.True);

            locality.IsLocalPlayer = false;
            Assert.That(MatchViews.LocalPlayer, Is.Null);
            Assert.That(MatchViews.LocalAbilities, Is.Null);
            Assert.That(client.PlayerUnit, Is.Not.Null, "남의 캐릭터가 되어도 표시는 이어진다");
            Assert.That(client.GetComponent<PlayerMoveInput>().enabled, Is.False);
            Assert.That(MatchViews.Teammates.Count, Is.EqualTo(2));
        }

        [Test]
        public void Restart_OfLocalReplica_ReplacesHudViews()
        {
            client.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            Down(server);
            Send();
            Assert.That(MatchViews.LocalPlayer.State, Is.EqualTo(UnitLifeState.Downed));

            runner.Restart();
            Send();

            Assert.That(MatchViews.LocalPlayer.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(MatchViews.LocalPlayer.CurrentHealth, Is.EqualTo(client.PlayerUnit.CurrentHealth));
            Assert.That(MatchViews.LocalAbilities.GaugeCurrent, Is.Zero);
        }

        [Test]
        public void OtherCharacters_RealOrReplica_AreTeammates()
        {
            Assert.That(MatchViews.Teammates.Count, Is.EqualTo(1), "진짜 유닛에 붙은 남의 캐릭터");
            Send();
            Hit(server, 25);
            Send();

            Assert.That(TeammatesWith(server.PlayerUnit), Has.Length.EqualTo(2));
            Assert.That(MatchViews.Teammates.Select(mate => mate.Name), Has.All.Empty);
        }

        [Test]
        public void ReplicaBesideARunner_IsNotTakenByNewMatches()
        {
            // 클라의 씬에도 MatchRunner가 있을 수 있다. 판이 만들어져도 복제는 받은 값만 따른다.
            client.Attach(runner);
            Send();
            var replica = client.PlayerUnit;

            runner.Restart();

            Assert.That(client.PlayerUnit, Is.SameAs(replica));
            Assert.That(client.Kit, Is.Null);
        }

        [Test]
        public void RealCharacter_IgnoresReceivedValues()
        {
            var unit = server.PlayerUnit;

            server.ApplySnapshot(new PlayerSnapshot(77, new UnitSnapshot(1, 100, UnitLifeState.Alive), 0, 0));
            server.ApplySnapshot(default);

            Assert.That(server.PlayerUnit, Is.SameAs(unit));
            Assert.That(unit.CurrentHealth, Is.EqualTo(unit.MaxHealth));
        }

        [Test]
        public void Overhead_ShowsOthersOnly()
        {
            var overhead = client.GetComponent<UnitOverheadFeedback>();
            Assert.That(overhead.IsLocalPlayer, Is.False);
            client.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            Send();
            Assert.That(overhead.IsLocalPlayer, Is.True);
        }

        [Test]
        public void EqualsExceptTime_IgnoresOnlyTime()
        {
            var unit = new UnitSnapshot(50, 100, UnitLifeState.Alive, 3f);
            var sent = new PlayerSnapshot(1, unit, 10, 100);

            Assert.That(sent.EqualsExceptTime(new PlayerSnapshot(1, new UnitSnapshot(50, 100, UnitLifeState.Alive, 1f), 10, 100)), Is.True);
            Assert.That(sent.EqualsExceptTime(new PlayerSnapshot(2, unit, 10, 100)), Is.False);
            Assert.That(sent.EqualsExceptTime(new PlayerSnapshot(1, unit, 11, 100)), Is.False);
            Assert.That(sent.EqualsExceptTime(new PlayerSnapshot(1, new UnitSnapshot(49, 100, UnitLifeState.Alive, 3f), 10, 100)), Is.False);
            Assert.That(sent.EqualsExceptTime(default), Is.False);
        }
    }
}
