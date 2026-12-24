using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using NVector3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Game.Runtime.Tests
{
    // 사격을 쏜 PC의 보고와 권한 쪽의 처리로 나눈 것(#193). server는 진짜 유닛의 무기, client는 복제인 내 캐릭터의 무기다.
    // 둘 사이의 전송은 테스트가 직접 한다(sent에 모아 두었다가 원하는 때에 넘긴다).
    public class WeaponReportTests
    {
        private const int Magazine = 5;
        private const float Interval = 0.1f;
        private const float Step = 0.02f;

        private readonly List<Object> created = new List<Object>();
        private readonly List<(WeaponReport Report, Component Target)> sent = new List<(WeaponReport, Component)>();
        private readonly List<WeaponVerdict> verdicts = new List<WeaponVerdict>();
        private UnitRegistry registry;
        private AttackDefinition rifle;
        private Unit serverUnit;
        private Unit enemy;
        private UnitLink enemyLink;
        private PlayerWeapon server;
        private PlayerWeapon client;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            rifle = new AttackDefinition(10, Interval, 60f, Magazine, 1f, headshotMultiplier: 2f,
                falloff: new DamageFalloff(30f, 60f, 0.5f));
            serverUnit = NewUnit(Team.Player);
            server = NewWeapon("Server", serverUnit);
            server.Judged += verdicts.Add;
            client = NewClient();
            enemy = NewUnit(Team.Enemy, 1000);
            enemyLink = NewTarget(enemy, new Vector3(0f, 0f, 10f));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in created.Where(obj => obj != null))
            {
                Object.DestroyImmediate(obj);
            }

            created.Clear();
            sent.Clear();
            verdicts.Clear();
        }

        // ---- 권한 쪽 ----

        [Test]
        public void NormalFire_ArrivingAllAtOnce_IsAllAccepted_AtTheWeaponsRate()
        {
            for (var i = 1; i <= Magazine; i++)
            {
                server.ReceiveReport(Hit(i), enemyLink);
            }

            Assert.That(verdicts, Is.Empty, "처리는 TickRemote에서 한다");
            server.TickRemote(Step, true);
            Assert.That(verdicts, Has.Count.EqualTo(1));
            Assert.That(verdicts[0].State.SettledNumber, Is.EqualTo(1));
            Run(server, Interval * 4 + Step);

            Assert.That(verdicts.Select(verdict => verdict.Outcome), Is.EqualTo(Enumerable.Repeat(WeaponOutcome.Damaged, Magazine)));
            Assert.That(verdicts.Select(verdict => verdict.Report.Number), Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
            Assert.That(verdicts.Select(verdict => verdict.Damage), Has.All.EqualTo(10));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(950));
            Assert.That(verdicts.Last().State.Ammo, Is.Zero);
            Assert.That(verdicts.Last().State.SettledNumber, Is.EqualTo(Magazine));
        }

        [Test]
        public void FiringTooFast_NeverBeatsTheFireRate_AndTheExcessIsRejected()
        {
            server.SetAttack(new Attack(serverUnit, new AttackDefinition(10, Interval, 60f, 1000, 1f)));
            for (var i = 1; i <= 100; i++)
            {
                server.ReceiveReport(Hit(i), enemyLink);
            }

            Assert.That(verdicts, Has.Count.EqualTo(100 - WeaponAuthority.Capacity));
            Assert.That(verdicts.Select(verdict => verdict.Outcome), Has.All.EqualTo(WeaponOutcome.TooFast));
            Assert.That(verdicts.Last().State.SettledNumber, Is.Zero, "앞서 쌓인 것은 아직 처리하지 않았다");
            verdicts.Clear();

            Run(server, 1f);
            Assert.That(verdicts.Count, Is.InRange(10, 12), "밀려 있는 동안의 1.1배까지다");
            Run(server, 5f);
            Assert.That(verdicts, Has.Count.EqualTo(WeaponAuthority.Capacity));
            Assert.That(server.CaptureState().SettledNumber, Is.EqualTo(100), "거절한 번호까지 모두 정리됐다");
            Assert.That(server.Attack.Ammo, Is.EqualTo(1000 - WeaponAuthority.Capacity));
        }

        [Test]
        public void NoAmmo_IsRejected_AndDoesNotStartReload()
        {
            for (var i = 1; i <= Magazine + 1; i++)
            {
                server.ReceiveReport(Hit(i), enemyLink);
            }

            Run(server, 1f);
            Assert.That(verdicts.Last().Outcome, Is.EqualTo(WeaponOutcome.NoAmmo));
            Assert.That(verdicts.Last().IsRejected, Is.True);
            Assert.That(server.Attack.IsReloading, Is.False);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(950));
        }

        [Test]
        public void ReloadBetweenShots_KeepsOrder_AndLaterShotsWaitForIt()
        {
            for (var i = 1; i <= Magazine; i++)
            {
                server.ReceiveReport(Hit(i), enemyLink);
            }

            server.ReceiveReport(new WeaponReport(6, WeaponAction.Reload), null);
            server.ReceiveReport(Hit(7), enemyLink);
            server.ReceiveReport(Hit(8), enemyLink);
            Run(server, 0.6f);
            Assert.That(server.Attack.IsReloading, Is.True);
            Assert.That(verdicts, Has.Count.EqualTo(6));
            Assert.That(verdicts[5].State.IsReloading, Is.True);
            Run(server, 1.2f);

            Assert.That(verdicts, Has.Count.EqualTo(8));
            Assert.That(verdicts.Select(verdict => verdict.IsRejected), Has.All.False);
            Assert.That(server.Attack.Ammo, Is.EqualTo(Magazine - 2));
        }

        [Test]
        public void ReloadWithFullMagazine_IsRejected()
        {
            server.ReceiveReport(new WeaponReport(1, WeaponAction.Reload), null);
            server.TickRemote(Step, true);
            Assert.That(verdicts.Single().Outcome, Is.EqualTo(WeaponOutcome.CannotReload));
        }

        [Test]
        public void Damage_ComesFromServerPositions_NotFromTheReport()
        {
            // 60m면 거리 감소로 절반이다. 바로 앞에서 맞혔다고 보고해도 달라지지 않는다.
            enemyLink.transform.position = new Vector3(0f, 0f, 60f);
            Physics.SyncTransforms();
            server.ReceiveReport(Hit(1, HitZone.Head), enemyLink);
            server.TickRemote(Step, true);
            Assert.That(verdicts.Single().Damage, Is.EqualTo(10), "10 × 머리 2 × 감소 0.5");
            Assert.That(enemy.CurrentHealth, Is.EqualTo(990));
        }

        [TestCase(62f, WeaponOutcome.Damaged, 5)]
        [TestCase(64f, WeaponOutcome.OutOfRange, 0)]
        public void Range_IsCheckedOnServerPositions_WithRoomForSyncDelay(float distance, WeaponOutcome expected, int damage)
        {
            enemyLink.transform.position = new Vector3(0f, 0f, distance);
            Physics.SyncTransforms();
            server.ReceiveReport(Hit(1), enemyLink);
            server.TickRemote(Step, true);
            Assert.That(verdicts.Single().Outcome, Is.EqualTo(expected));
            Assert.That(1000 - enemy.CurrentHealth, Is.EqualTo(damage));
            Assert.That(server.Attack.Ammo, Is.EqualTo(Magazine - 1), "사거리 밖도 쏜 것이다");
        }

        [Test]
        public void KillingShot_IsReported_AndTheNextShotOnTheCorpseDoesNothing()
        {
            enemy.TakeDamage(new DamageInfo(995, DamageKind.NormalAttack));
            server.ReceiveReport(Hit(1), enemyLink);
            server.ReceiveReport(Hit(2), enemyLink);
            Run(server, 0.3f);
            Assert.That(verdicts[0].Killed, Is.True);
            Assert.That(verdicts[1].Outcome, Is.EqualTo(WeaponOutcome.TargetCannotBeDamaged));
            Assert.That(verdicts[1].Killed, Is.False);
            Assert.That(server.Attack.Ammo, Is.EqualTo(Magazine - 2));
        }

        [Test]
        public void MissingTargets_StillCostAmmo_AndHurtNobody()
        {
            var plain = NewObject("Plain").transform;
            var unbound = NewObject("Unbound").AddComponent<UnitLink>();
            var destroyed = NewTarget(NewUnit(Team.Enemy), Vector3.forward);
            server.ReceiveReport(Hit(1), null);
            server.ReceiveReport(Hit(2), plain);
            server.ReceiveReport(Hit(3), unbound);
            server.ReceiveReport(Hit(4), destroyed);
            Object.DestroyImmediate(destroyed.gameObject);
            Run(server, 1f);
            Assert.That(verdicts.Select(verdict => verdict.Outcome),
                Is.EqualTo(Enumerable.Repeat(WeaponOutcome.Accepted, 4)));
            Assert.That(server.Attack.Ammo, Is.EqualTo(1));
        }

        [Test]
        public void TargetObjectReusedWhileWaiting_DoesNotHurtTheNewUnit()
        {
            server.ReceiveReport(Hit(1), enemyLink);
            server.ReceiveReport(Hit(2), enemyLink);
            server.TickRemote(Step, true);
            enemy.Remove();
            var next = NewUnit(Team.Enemy);
            enemyLink.Bind(next);
            Run(server, 0.3f);
            Assert.That(verdicts[1].Outcome, Is.EqualTo(WeaponOutcome.TargetCannotBeDamaged));
            Assert.That(next.CurrentHealth, Is.EqualTo(next.MaxHealth));
        }

        [Test]
        public void GateAndCrate_UseTheSamePath()
        {
            var crate = NewObject("Crate");
            crate.transform.position = Vector3.forward * 5f;
            crate.AddComponent<BoxCollider>();
            var crateLink = crate.AddComponent<DestructibleLink>();
            crateLink.Bind(new Destructible(15));
            var gate = NewObject("Gate").AddComponent<GateLink>();
            gate.Bind(new Gate(Team.Player, 100));
            server.ReceiveReport(Hit(1), crateLink);
            server.ReceiveReport(Hit(2), gate);
            server.ReceiveReport(Hit(3), crate.transform);
            Run(server, 1f);
            Assert.That(verdicts.Select(verdict => verdict.Outcome), Is.EqualTo(new[]
                { WeaponOutcome.Damaged, WeaponOutcome.SameTeam, WeaponOutcome.Damaged }));
            Assert.That(verdicts.Select(verdict => verdict.Killed), Is.EqualTo(new[] { false, false, true }));
            Assert.That(crateLink.Destructible.IsBroken, Is.True);
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void BrokenValues_AreRejected_AndNotPassedOn(float bad)
        {
            server.ReceiveReport(new WeaponReport(1, WeaponAction.Shot, new NVector3(bad, 0f, 0f), NVector3.UnitZ), enemyLink);
            server.ReceiveReport(new WeaponReport(2, WeaponAction.Shot, NVector3.Zero, NVector3.UnitZ, true,
                new NVector3(0f, bad, 0f)), enemyLink);
            Run(server, 1f);
            Assert.That(verdicts.Select(verdict => verdict.Outcome), Is.EqualTo(new[] { WeaponOutcome.Invalid, WeaponOutcome.Invalid }));
            Assert.That(verdicts.Select(verdict => verdict.Report.IsFinite), Has.All.True);
            Assert.That(server.Attack.Ammo, Is.EqualTo(Magazine));
        }

        [Test]
        public void UnknownAction_IsRejected_AndNeverDealsDamage()
        {
            server.ReceiveReport(Hit(1), enemyLink);
            server.ReceiveReport(new WeaponReport(2, WeaponAction.Reload), null);
            Run(server, 0.1f);
            Assert.That(server.Attack.IsReloading, Is.True);
            verdicts.Clear();
            foreach (var action in new[] { 2, 99, -1 })
            {
                server.ReceiveReport(new WeaponReport(3, (WeaponAction)action, NVector3.Zero, NVector3.UnitZ, true, NVector3.UnitZ), enemyLink);
                server.TickRemote(Step, true);
            }

            Assert.That(verdicts.Select(verdict => verdict.Outcome), Is.EqualTo(Enumerable.Repeat(WeaponOutcome.Invalid, 3)));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(990));
            Assert.That(server.Attack.IsReloading, Is.True);
        }

        // 쉬지 않고 5분 동안 쏜다(탄창을 비우면 바로 재장전). 서버가 프레임 때문에 잃는 시간과 멈춘 시간이 쌓이지 않아야 한다.
        [TestCase(144, 30, 0f)]
        [TestCase(237, 20, 0f)]
        [TestCase(60, 60, 1f)]
        public void ContinuousFire_ServerDelayDoesNotGrow(int clientFps, int serverFps, float stallEvery20Seconds)
        {
            const double seconds = 300.0;
            var definition = new AttackDefinition(1, 0.125f, 60f, 30, 2f);
            var target = NewTarget(NewUnit(Team.Enemy, 100000), new Vector3(0f, 0f, 10f));
            server.SetAttack(new Attack(serverUnit, definition));
            client.SetAttack(new Attack(client.Attack.Owner, definition));
            var sentAt = new Dictionary<int, double>();
            var now = 0.0;
            var lag = 0.0;
            var settledLags = new List<double>();
            client.Reported += (report, _) =>
            {
                sentAt[report.Number] = now;
                server.ReceiveReport(report, target);
            };
            server.Judged += verdict =>
            {
                lag = now - sentAt[verdict.Report.Number];
                client.ApplyVerdict(verdict);

                // 멈춤은 20초마다 처음 1초다. 되찾을 시간을 준 뒤(15초부터)를 본다.
                if (now % 20.0 >= 15.0)
                {
                    settledLags.Add(lag);
                }
            };
            for (double nextClient = 0.0, nextServer = 0.003; now < seconds;)
            {
                if (nextClient <= nextServer)
                {
                    now = nextClient;
                    nextClient += 1.0 / clientFps;
                    client.Attack.Tick(1f / clientFps);
                    if (client.Attack.TryFire())
                    {
                        client.Shoot(client.Attack);
                    }
                }
                else
                {
                    now = nextServer;
                    nextServer += 1.0 / serverFps;
                    if (now % 20.0 >= stallEvery20Seconds)
                    {
                        server.TickRemote(1f / serverFps, true);
                    }
                }
            }

            TestContext.Out.WriteLine("최대 지연(회복 뒤) " + settledLags.Max().ToString("F2") + "초, 마지막 " + lag.ToString("F2") + "초");
            Assert.That(verdicts.Select(verdict => verdict.IsRejected), Has.All.False);
            Assert.That(settledLags.Max(), Is.LessThan(0.8));
        }

        [Test]
        public void DownedOwnerOrStoppedMatch_RejectsEverythingQueued()
        {
            server.ReceiveReport(Hit(1), enemyLink);
            server.TickRemote(Step, false);
            Assert.That(verdicts.Single().Outcome, Is.EqualTo(WeaponOutcome.CannotAct));

            server.ReceiveReport(Hit(2), enemyLink);
            server.ReceiveReport(Hit(3), enemyLink);
            serverUnit.TakeDamage(new DamageInfo(serverUnit.MaxHealth, DamageKind.NormalAttack));
            server.TickRemote(Step, true);
            Assert.That(verdicts.Skip(1).Select(verdict => verdict.Outcome),
                Is.EqualTo(new[] { WeaponOutcome.CannotAct, WeaponOutcome.CannotAct }));
            Assert.That(server.Attack.Ammo, Is.EqualTo(Magazine));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(1000));
        }

        [Test]
        public void NewAttack_DropsWhatWasQueued()
        {
            server.ReceiveReport(Hit(1), enemyLink);
            server.SetAttack(new Attack(serverUnit, rifle));
            Run(server, 1f);
            Assert.That(verdicts, Is.Empty);
            Assert.That(server.CaptureState().SettledNumber, Is.EqualTo(1));
        }

        // ---- 혼자 하는 판 ----

        [Test]
        public void RealUnit_ShootsAndDamagesInTheSameCall_WithoutReporting()
        {
            var shots = new List<PlayerShot>();
            server.Shot += (_, shot) => shots.Add(shot);
            server.ShotResolved += (_, _, _) => Assert.Fail("결과는 Shot에 있다");
            server.Reported += (_, _) => Assert.Fail("보고하지 않는다");
            Fire(server);

            Assert.That(enemy.CurrentHealth, Is.EqualTo(990));
            Assert.That(shots.Single().Result, Is.EqualTo(AttackHitResult.Applied));
            Assert.That(shots.Single().IsPending, Is.False);
            Assert.That(verdicts.Single().Outcome, Is.EqualTo(WeaponOutcome.Damaged), "다른 PC에 보이도록 같은 길로 알린다");

            server.Attack.StartReload();
            Assert.That(verdicts.Last().Report.Action, Is.EqualTo(WeaponAction.Reload));
            Assert.That(verdicts.Last().State.IsReloading, Is.True);
        }

        // ---- 쏜 PC ----

        [Test]
        public void Replica_ReportsInsteadOfDamaging_AndResultComesLater()
        {
            var shots = new List<PlayerShot>();
            var resolved = new List<(PlayerShot Shot, WeaponVerdict Verdict)>();
            client.Shot += (_, shot) => shots.Add(shot);
            client.ShotResolved += (_, shot, verdict) => resolved.Add((shot, verdict));
            Fire(client);

            Assert.That(enemy.CurrentHealth, Is.EqualTo(1000));
            Assert.That(shots.Single().IsPending, Is.True);
            Assert.That(shots.Single().Result, Is.Null);
            Assert.That(sent.Single().Target, Is.SameAs(enemyLink));
            Assert.That(sent.Single().Report.HasHit, Is.True);

            Deliver();
            Assert.That(enemy.CurrentHealth, Is.EqualTo(990));
            Assert.That(resolved.Single().Shot.Result, Is.EqualTo(AttackHitResult.Applied));
            Assert.That(resolved.Single().Shot.Collider, Is.SameAs(shots[0].Collider));
            Assert.That(resolved.Single().Verdict.Damage, Is.EqualTo(10));
        }

        [Test]
        public void Replica_ReportsMissesWallsAndUnboundTargets()
        {
            enemyLink.gameObject.SetActive(false);
            Fire(client);
            Assert.That(sent[0].Target, Is.Null);
            Assert.That(sent[0].Report.HasHit, Is.False);

            // 클라에는 상자의 규칙 객체가 없을 수 있다. 그래도 무엇을 맞혔는지는 보고한다.
            var crate = NewObject("Crate");
            crate.transform.position = Vector3.forward * 5f;
            crate.AddComponent<BoxCollider>();
            var link = crate.AddComponent<DestructibleLink>();
            Physics.SyncTransforms();
            Fire(client);
            Assert.That(sent[1].Target, Is.SameAs(link));
            Assert.That(sent[1].Report.Number, Is.EqualTo(2));

            Object.DestroyImmediate(link);
            var pending = true;
            client.Shot += (_, shot) => pending = shot.IsPending;
            Fire(client);
            Assert.That(sent[2].Target, Is.Null);
            Assert.That(sent[2].Report.HasHit, Is.True);
            Assert.That(pending, Is.False, "벽은 기다릴 결과가 없다");
        }

        [Test]
        public void Results_MatchByNumber_EvenWhenSomeAreMissingOrRejected()
        {
            var resolved = new List<(int Number, AttackHitResult? Result)>();
            client.ShotResolved += (_, shot, verdict) => resolved.Add((verdict.Report.Number, shot.Result));
            for (var i = 0; i < 4; i++)
            {
                Fire(client);
            }

            var reports = sent.Select(message => message.Report).ToArray();
            // 4번이 먼저 거절되고(쌓인 양이 넘음), 1번 답은 없어지고, 2번과 3번이 온다. 같은 답이 또 와도 한 번만 알린다.
            client.ApplyVerdict(new WeaponVerdict(reports[3], WeaponOutcome.TooFast, 0, false, new WeaponState(0, Magazine)));
            client.ApplyVerdict(new WeaponVerdict(reports[1], WeaponOutcome.Damaged, 10, false, new WeaponState(2, Magazine - 2)));
            client.ApplyVerdict(new WeaponVerdict(reports[2], WeaponOutcome.OutOfRange, 0, false, new WeaponState(3, Magazine - 3)));
            client.ApplyVerdict(new WeaponVerdict(reports[2], WeaponOutcome.OutOfRange, 0, false, new WeaponState(3, Magazine - 3)));
            client.ApplyVerdict(new WeaponVerdict(reports[0], WeaponOutcome.Damaged, 10, false, new WeaponState(3, Magazine - 3)));

            Assert.That(resolved, Is.EqualTo(new (int, AttackHitResult?)[]
                { (4, null), (2, AttackHitResult.Applied), (3, AttackHitResult.OutOfRange) }));
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine - 3), "거절된 발의 탄은 돌아온다");
        }

        // ---- 탄 보정 ----

        [Test]
        public void ShotsStillOnTheWay_DoNotMoveTheAmmoCount()
        {
            Fire(client);
            Fire(client);
            Fire(client);
            for (var settled = 0; settled <= 3; settled++)
            {
                client.ApplyState(new WeaponState(settled, Magazine - settled));
                Assert.That(client.Attack.Ammo, Is.EqualTo(2), settled + "번까지 반영된 값");
            }
        }

        [Test]
        public void Mismatch_IsCorrected_KeepingShotsOnTheWay()
        {
            Fire(client);
            Fire(client);
            client.ApplyState(new WeaponState(1, 2));
            Assert.That(client.Attack.Ammo, Is.EqualTo(1), "서버 2발에서 아직 가는 중인 한 발을 뺀다");
        }

        [Test]
        public void ReloadFinishedHereFirst_IsNotRestarted_ByTheServersLaterReload()
        {
            Fire(client);
            client.Attack.StartReload();
            Assert.That(sent.Last().Report.Action, Is.EqualTo(WeaponAction.Reload));
            client.ApplyState(new WeaponState(1, Magazine - 1));
            Assert.That(client.Attack.IsReloading, Is.True, "재장전 보고가 가는 중이다");
            client.Attack.Tick(1.01f);
            client.ApplyState(new WeaponState(2, Magazine - 1, true, 0.8f));
            Assert.That(client.Attack.IsReloading, Is.False);
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine));
            Fire(client);
            client.ApplyState(new WeaponState(2, Magazine - 1, true, 0.9f));
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine - 1));
            client.ApplyState(new WeaponState(3, Magazine - 1));
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine - 1));
        }

        [Test]
        public void RefusedReload_IsCancelled()
        {
            Fire(client);
            client.Attack.StartReload();
            client.ApplyVerdict(new WeaponVerdict(sent[1].Report, WeaponOutcome.CannotReload, 0, false, new WeaponState(2, Magazine)));
            Assert.That(client.Attack.IsReloading, Is.False);
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine));
        }

        [Test]
        public void Reconnect_NewReplicaTakesServerAmmo_AndStartsNumbersOver()
        {
            Fire(client);
            Fire(client);
            Deliver();
            Fire(client);
            server.ReceiveReport(sent[0].Report, sent[0].Target);
            sent.Clear();

            // 끊김. 쌓여 있던 한 발은 버려지고 서버의 캐릭터는 그대로 남는다.
            server.ResetReports();
            Object.DestroyImmediate(client.gameObject);
            Run(server, 1f);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(980), "끊긴 뒤에는 쏘지 않는다");

            client = NewClient();
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine));
            client.ApplyState(server.CaptureState());
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine - 2));
            Fire(client);
            Assert.That(sent.Single().Report.Number, Is.EqualTo(1));
            client.ApplyState(server.CaptureState());
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine - 3), "가는 중인 첫 발을 처리한 것으로 보지 않는다");
            Deliver();
            Assert.That(enemy.CurrentHealth, Is.EqualTo(970));
            Assert.That(client.Attack.Ammo, Is.EqualTo(server.Attack.Ammo));
        }

        [Test]
        public void Reconnect_WhileTheServerIsReloading_ContinuesThatReload()
        {
            client.ApplyState(new WeaponState(0, 1, true, 0.6f));
            Assert.That(client.Attack.IsReloading, Is.True);
            Assert.That(client.Attack.ReloadProgress, Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(sent, Is.Empty, "받은 재장전은 다시 보고하지 않는다");
            client.Attack.Tick(0.41f);
            Assert.That(client.Attack.Ammo, Is.EqualTo(Magazine));
        }

        // ---- 다른 PC ----

        [Test]
        public void OtherPlayersCharacter_ShowsShotsAndReloads_ButNotRejectedOnes()
        {
            var other = NewWeapon("Other", Replica());
            var shots = new List<PlayerShot>();
            other.Shot += (_, shot) => shots.Add(shot);
            other.Reported += (_, _) => Assert.Fail("남의 캐릭터는 보고하지 않는다");
            other.ApplyVerdict(new WeaponVerdict(Hit(1), WeaponOutcome.Damaged, 10, false, new WeaponState(1, 4)));
            other.ApplyVerdict(new WeaponVerdict(Hit(2), WeaponOutcome.TooFast, 0, false, new WeaponState(1, 4)));
            Assert.That(other.View.ShotCount, Is.EqualTo(1), "3인칭 사격 동작이 이 수를 본다");
            Assert.That(shots.Single().Result, Is.EqualTo(AttackHitResult.Applied));
            Assert.That(shots.Single().HitPoint, Is.EqualTo(new Vector3(0f, 0f, 1f)));

            other.ApplyVerdict(new WeaponVerdict(new WeaponReport(3, WeaponAction.Reload), WeaponOutcome.Accepted, 0, false,
                new WeaponState(3, 4, true)));
            Assert.That(other.View.IsReloading, Is.True);
            other.TickRemote(0.5f, true);
            Assert.That(other.View.ReloadProgress, Is.EqualTo(0.5f).Within(1e-4f));
            other.TickRemote(0.6f, true);
            Assert.That(other.View.IsReloading, Is.False);
            Assert.That(shots, Has.Count.EqualTo(1));
        }

        [Test]
        public void WrongSide_CallsAreIgnored()
        {
            client.ReceiveReport(Hit(1), enemyLink);
            client.TickRemote(Step, true);
            server.ApplyState(new WeaponState(0, 1));
            server.ApplyVerdict(new WeaponVerdict(Hit(1), WeaponOutcome.Damaged, 10, false, new WeaponState(1, 1)));
            Assert.That(server.Attack.Ammo, Is.EqualTo(Magazine));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(1000));
            Assert.Throws<InvalidOperationException>(() => server.Attack.Restore(1, false, 0f));
            Assert.Throws<InvalidOperationException>(() => server.Attack.EchoShot());
        }

        [Test]
        public void Messages_HaveOnlyPublicFields()
        {
            // 네트워크 직렬화는 공개 필드만 본다(PlayerSnapshot과 같다).
            foreach (var type in new[] { typeof(WeaponReport), typeof(WeaponVerdict), typeof(WeaponState) })
            {
                var fields = type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic);
                Assert.That(fields.Select(field => field.IsPublic), Has.All.True, type.Name);
            }
        }

        // ---- 도우미 ----

        // 가까이에서 맞혔다고 보고한다. 거리는 서버가 자기 위치로 잰다.
        private static WeaponReport Hit(int number, HitZone zone = HitZone.Body)
        {
            return new WeaponReport(number, WeaponAction.Shot, NVector3.Zero, NVector3.UnitZ, true, NVector3.UnitZ, zone);
        }

        private void Fire(PlayerWeapon weapon)
        {
            weapon.Attack.Tick(Interval);
            Assert.That(weapon.Attack.TryFire(), Is.True);
            weapon.Shoot(weapon.Attack);
        }

        private void Deliver()
        {
            foreach (var message in sent)
            {
                server.ReceiveReport(message.Report, message.Target);
            }

            sent.Clear();
            verdicts.Clear();
            Run(server, 1f);
            foreach (var verdict in verdicts)
            {
                client.ApplyVerdict(verdict);
            }
        }

        private static void Run(PlayerWeapon weapon, float seconds)
        {
            for (var time = 0f; time < seconds - 1e-4f; time += Step)
            {
                weapon.TickRemote(Step, true);
            }
        }

        private PlayerWeapon NewClient()
        {
            var weapon = NewWeapon("Client", Replica());
            weapon.gameObject.AddComponent<PlayerLocality>().IsLocalPlayer = true;
            weapon.Reported += (report, target) => sent.Add((report, target));
            return weapon;
        }

        private Unit Replica()
        {
            return Unit.CreateReplica(FeedbackTestObjects.UnitDefinition(), Team.Player, NVector3.Zero,
                new UnitSnapshot(100, 100, UnitLifeState.Alive));
        }

        private PlayerWeapon NewWeapon(string name, Unit unit)
        {
            var gameObject = NewObject(name);
            var weapon = gameObject.AddComponent<PlayerWeapon>();
            var view = new GameObject("Camera").AddComponent<Camera>();
            view.transform.SetParent(gameObject.transform, false);
            FeedbackTestObjects.Set(weapon, "viewCamera", view);
            gameObject.GetComponent<UnitLink>().Bind(unit);
            weapon.SetAttack(new Attack(unit, rifle));
            return weapon;
        }

        private UnitLink NewTarget(Unit unit, Vector3 position)
        {
            var target = NewObject("Target");
            target.transform.position = position;
            target.AddComponent<SphereCollider>().radius = 0.01f;
            var link = target.AddComponent<UnitLink>();
            link.Bind(unit);
            Physics.SyncTransforms();
            return link;
        }

        private GameObject NewObject(string name)
        {
            var gameObject = new GameObject(name);
            created.Add(gameObject);
            return gameObject;
        }

        private Unit NewUnit(Team team, int health = 100)
        {
            return registry.Create(new UnitDefinition(health, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f), team, NVector3.Zero);
        }
    }
}
