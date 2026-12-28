using System.Collections;
using System.Collections.Generic;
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
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 사격 보고와 권한 처리(#193)를 지연과 지터가 있는 통로(NetworkLoopback)로 이어 실제 입력으로 쏜다.
    /// 서버 쪽 엠버는 진짜 유닛에, 클라 쪽 엠버와 적은 복제 유닛에 붙어 있다.
    /// </summary>
    public class NetworkShotPlayTests : PlayTestFixture
    {
        private const float Delay = 0.1f;
        private const float Jitter = 0.2f;

        private Mouse mouse;
        private EmberPlayer server;
        private UnitLink serverEnemy;
        private UnitLink clientEnemy;
        private readonly List<WeaponVerdict> results = new List<WeaponVerdict>();

        public override void Setup()
        {
            base.Setup();
            mouse = InputSystem.AddDevice<Mouse>();
            results.Clear();
        }

        private static void SetField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private void HoldFire(bool held)
        {
            InputSystem.QueueStateEvent(mouse, held ? new MouseState().WithButton(MouseButton.Left) : new MouseState());
        }

        // 배치 실행에서는 커서가 잠기지 않을 수 있어, 커서와 상관없이 쏘게 한다.
        private static void IgnoreCursor(EmberPlayer ember)
        {
            SetField(ember.GetComponent<PlayerWeapon>(), "look", null);
        }

        private EmberPlayer NewClient()
        {
            var ember = Object.Instantiate(LoadPrefab(EmberPrefabPath), Vector3.up * TestStage.DropHeight, Quaternion.identity)
                .GetComponent<EmberPlayer>();
            ember.name = "Client";
            ember.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            IgnoreCursor(ember);
            ember.GetComponent<PlayerWeapon>().ShotResolved += (_, _, verdict) => results.Add(verdict);
            return ember;
        }

        // 서버의 엠버와 적은 클라의 것과 같은 자리에 있고, 클라의 레이에 맞지 않게 콜라이더를 끈다.
        private IEnumerator NewServer()
        {
            TestStage.Floor();
            var runner = new GameObject("Match").AddComponent<MatchRunner>();
            runner.AutoStart = false;
            runner.OpenMatch();
            server = Object.Instantiate(LoadPrefab(EmberPrefabPath)).GetComponent<EmberPlayer>();
            server.name = "Server";
            yield return null;
            server.AssignPlayer(runner.AddPlayer());
            runner.StartMatch();
            server.GetComponent<UnitMotorDriver>().enabled = false;
            server.GetComponent<CharacterController>().enabled = false;
            server.transform.position = Vector3.zero;

            serverEnemy = TestStage.Enemy(runner, new Vector3(0f, 0f, 10f), 10000);
            serverEnemy.GetComponent<UnitMotorDriver>().enabled = false;
            serverEnemy.GetComponent<CharacterController>().enabled = false;
            var body = new GameObject("ClientEnemy");
            body.transform.position = new Vector3(0f, 0f, 10f);
            var controller = body.AddComponent<CharacterController>();
            controller.radius = 0.6f;
            controller.height = 2f;
            controller.center = Vector3.up;
            clientEnemy = body.AddComponent<UnitLink>();
            clientEnemy.Bind(Unit.CreateReplica(serverEnemy.Unit.Definition, Team.Enemy, System.Numerics.Vector3.Zero,
                serverEnemy.Unit.CaptureSnapshot()));
            Physics.SyncTransforms();
        }

        private NetworkLoopback Connect(EmberPlayer client)
        {
            var link = new NetworkLoopback(client, server, Delay, Jitter)
            {
                ToServerTarget = target => target == clientEnemy ? serverEnemy : null,
            };
            serverEnemy.Unit.Damaged += (unit, _) =>
            {
                var snapshot = unit.CaptureSnapshot();
                link.SendToClient(() => clientEnemy.ApplySnapshot(snapshot));
            };
            return link;
        }

        [UnityTest]
        public IEnumerator OneMagazineAndReload_OverAJitteryLink_EndsTheSameOnBothSides()
        {
            yield return NewServer();
            var client = NewClient();
            var link = Connect(client);
            yield return Pump(link, 0.5f);
            var weapon = client.GetComponent<PlayerWeapon>();
            var serverWeapon = server.GetComponent<PlayerWeapon>();
            var rejected = 0;
            serverWeapon.Judged += verdict => rejected += verdict.IsRejected ? 1 : 0;
            var magazine = weapon.Attack.Definition.MagazineSize;
            Assert.That(weapon.Attack.Ammo, Is.EqualTo(magazine));

            // 한 탄창을 비우고, 누른 채로 재장전하고, 다시 몇 발 쏜다. 탄 수는 한 발씩 줄거나 재장전으로 가득 차기만 한다.
            HoldFire(true);
            var last = magazine;
            var shots = 0;
            var refills = 0;
            for (var i = 0; i < FramesFor(7f); i++)
            {
                link.Tick(Time.deltaTime);
                yield return null;
                var ammo = weapon.Attack.Ammo;
                if (last == 0 && ammo >= magazine - 1)
                {
                    // 가득 찬 프레임에 누르고 있던 첫 발까지 나간다.
                    refills++;
                    shots += magazine - ammo;
                }
                else
                {
                    Assert.That(ammo, Is.EqualTo(last).Or.EqualTo(last - 1), "프레임 " + i);
                    shots += last - ammo;
                }

                last = ammo;
            }

            HoldFire(false);
            yield return Pump(link, 1.5f);
            shots += last - weapon.Attack.Ammo;
            Assert.That(refills, Is.EqualTo(1));
            Assert.That(shots, Is.GreaterThan(magazine));
            Assert.That(rejected, Is.Zero, "정상 연사는 거절되지 않는다");
            Assert.That(results, Has.Count.EqualTo(shots));
            Assert.That(results.Select(verdict => verdict.Outcome), Has.All.EqualTo(WeaponOutcome.Damaged));
            Assert.That(serverWeapon.Attack.Ammo, Is.EqualTo(weapon.Attack.Ammo));
            Assert.That(10000 - serverEnemy.Unit.CurrentHealth, Is.EqualTo(results.Sum(verdict => verdict.Damage)));
            Assert.That(clientEnemy.Unit.CurrentHealth, Is.EqualTo(serverEnemy.Unit.CurrentHealth));
        }

        [UnityTest]
        public IEnumerator DisconnectMidMagazine_ThenANewReplicaCarriesOn()
        {
            yield return NewServer();
            var client = NewClient();
            var link = Connect(client);
            yield return Pump(link, 0.5f);
            HoldFire(true);
            yield return Pump(link, 1.5f);
            var serverWeapon = server.GetComponent<PlayerWeapon>();
            var magazine = serverWeapon.Attack.Definition.MagazineSize;

            // 누른 채로 끊긴다. 서버의 캐릭터는 남고, 더 쏘지 않는다.
            link.Dispose();
            Object.Destroy(client.gameObject);
            HoldFire(false);
            var ammo = serverWeapon.Attack.Ammo;
            var health = serverEnemy.Unit.CurrentHealth;
            Assert.That(ammo, Is.LessThan(magazine).And.GreaterThan(0));
            yield return WaitSeconds(1f);
            Assert.That(serverWeapon.Attack.Ammo, Is.EqualTo(ammo));
            Assert.That(serverEnemy.Unit.CurrentHealth, Is.EqualTo(health));

            // 새 복제로 돌아온다. 탄은 서버 값이고, 1번부터 다시 센 발이 모두 받아들여진다.
            results.Clear();
            client = NewClient();
            link = Connect(client);
            yield return Pump(link, 0.5f);
            var weapon = client.GetComponent<PlayerWeapon>();
            Assert.That(weapon.Attack.Ammo, Is.EqualTo(ammo));
            HoldFire(true);
            yield return Pump(link, 0.5f);
            HoldFire(false);
            yield return Pump(link, 1.5f);
            Assert.That(results, Is.Not.Empty);
            Assert.That(results[0].Report.Number, Is.EqualTo(1));
            Assert.That(results.Select(verdict => verdict.Outcome), Has.All.EqualTo(WeaponOutcome.Damaged));
            Assert.That(weapon.Attack.Ammo, Is.EqualTo(ammo - results.Count));
            Assert.That(serverWeapon.Attack.Ammo, Is.EqualTo(weapon.Attack.Ammo));
            Assert.That(health - serverEnemy.Unit.CurrentHealth, Is.EqualTo(results.Sum(verdict => verdict.Damage)));
        }

        private static IEnumerator Pump(NetworkLoopback link, float seconds)
        {
            for (var i = 0; i < FramesFor(seconds); i++)
            {
                link.Tick(Time.deltaTime);
                yield return null;
            }
        }

        // 개발용 스위치로 여는 길: 내 엠버는 복제, 옆에는 남의 캐릭터로 보이는 복제. 상자를 쏘고, 거점을 쏘고, 재장전한다.
        [UnityTest]
        public IEnumerator DevLoopback_CrateAndGate_AndTheOtherReplicaShootsFromItsThirdPersonGun()
        {
            TestStage.Floor();
            var match = new GameObject("Match");
            match.SetActive(false);
            var runner = match.AddComponent<MatchRunner>();
            SetField(runner, "playerSpawnPosition", Vector3.up * TestStage.DropHeight);
            var extras = match.AddComponent<ExtraEmbers>();
            SetField(extras, "showReplicas", true);
            SetField(extras, "loopback", true);
            SetField(extras, "emberPrefab", LoadPrefab(EmberPrefabPath).GetComponent<EmberPlayer>());
            var crate = TestStage.Box("Crate", new Vector3(0f, 1.5f, 6f), new Vector3(3f, 3f, 1f)).AddComponent<DestructibleLink>();
            var gateBox = TestStage.Box("Gate", new Vector3(0f, 1.5f, 12f), new Vector3(3f, 3f, 1f));
            match.SetActive(true);
            var client = NewClient();
            yield return WaitUntil(() => client.PlayerUnit != null, 1f, "내 엠버가 복제로 붙는다");
            yield return Settle(client.transform, client.GetComponent<UnitMotorDriver>());
            Assert.That(client.PlayerUnit.IsReplica, Is.True);
            Assert.That(MatchViews.LocalPlayer, Is.Not.Null);
            gateBox.AddComponent<GateLink>().Bind(runner.Current.Base);

            var watcher = extras.Replicas.Single();
            var feedback = watcher.GetComponent<PlayerWeaponFeedback>();
            var animation = watcher.GetComponent<CharacterAnimationDriver>();
            var muzzle = (Transform)typeof(PlayerWeaponFeedback).GetField("thirdPersonMuzzle",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(feedback);
            var flashes = 0;
            watcher.GetComponent<PlayerWeapon>().Shot += (_, _) => flashes += muzzle.childCount > 0 ? 1 : 0;
            Assert.That(muzzle.gameObject.activeInHierarchy, Is.True);

            HoldFire(true);
            yield return WaitUntil(() => crate.Destructible.IsBroken, 3f, "상자가 부서진다");
            Assert.That(results.Any(verdict => verdict.Outcome == WeaponOutcome.Damaged), Is.True);
            yield return WaitUntil(() => results.Any(verdict => verdict.Outcome == WeaponOutcome.SameTeam), 1.5f, "뒤의 거점은 같은 편이다");
            Assert.That(results.Any(verdict => verdict.Killed), Is.True);
            HoldFire(false);
            yield return WaitSeconds(0.5f);
            Assert.That(flashes, Is.GreaterThan(0), "3인칭 총구에 섬광이 붙는다");
            Assert.That(animation.KickCount, Is.EqualTo(client.GetComponent<PlayerWeapon>().View.ShotCount));

            yield return Tap(Key.R);
            yield return WaitSeconds(0.6f);
            var watched = watcher.GetComponent<PlayerWeapon>().View;
            Assert.That(watched.IsReloading, Is.True);
            yield return WaitSeconds(2.2f);
            Assert.That(watched.IsReloading, Is.False);
            Assert.That(runner.Current.Base.CurrentDurability, Is.EqualTo(runner.Current.Base.MaxDurability));

            // 쓰러짐과 부활, 재시작 뒤에도 내 엠버와 서버의 엠버가 같은 자리에서 이어진다.
            var serverEmber = Object.FindObjectsByType<EmberPlayer>(FindObjectsSortMode.None).Single(ember => ember.name.EndsWith("(서버)"));
            serverEmber.PlayerUnit.TakeDamage(new DamageInfo(1000, DamageKind.NormalAttack));
            yield return WaitUntil(() => client.PlayerUnit.State == UnitLifeState.Downed, 1f, "내 엠버가 쓰러진다");
            runner.Restart();
            yield return WaitUntil(() => client.PlayerUnit.State == UnitLifeState.Alive, 1f, "새 유닛으로 다시 선다");
            yield return WaitSeconds(0.5f);
            Assert.That(Vector3.Distance(client.transform.position, serverEmber.transform.position), Is.LessThan(0.2f));
            results.Clear();
            HoldFire(true);
            yield return WaitSeconds(0.5f);
            HoldFire(false);
            yield return WaitSeconds(1f);
            Assert.That(results, Is.Not.Empty);
            Assert.That(results.Select(verdict => verdict.IsRejected), Has.All.False);
            Assert.That(serverEmber.GetComponent<PlayerWeapon>().Attack.Ammo, Is.EqualTo(client.GetComponent<PlayerWeapon>().Attack.Ammo));
        }
    }
}
