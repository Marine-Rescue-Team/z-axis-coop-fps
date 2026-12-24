using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.MatchFlow.Tests
{
    // 스킬 요청, 서버의 처리, 상태를 값으로 받아 반영하기(#195). 실제 엠버 프리팹을 쓴다. 클라 쪽은 값만 받는다.
    public class SkillSyncTests
    {
        private const string EmberPrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";

        private MatchFlowTestObjects objects;
        private MatchRunner runner;
        private EmberPlayer server;
        private EmberPlayer client;

        // 같은 판의 다른 엠버들.
        private EmberPlayer second;
        private EmberPlayer third;
        private EmberKitDriver serverKit;
        private EmberKitDriver clientKit;
        private int number;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
            number = 0;
            MatchViews.Clear();
            runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            runner.OpenMatch();
            server = NewServerEmber("Server");
            serverKit = server.GetComponent<EmberKitDriver>();
            server.GetComponent<UnitMotorDriver>().MovedRemotely = true;
            second = NewServerEmber("Second");
            third = NewServerEmber("Third");
            runner.StartMatch();
            client = NewClient();
            clientKit = client.GetComponent<EmberKitDriver>();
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

        private EmberPlayer NewServerEmber(string name)
        {
            var ember = NewEmber(name);
            ember.Attach(runner);
            ember.AssignPlayer(runner.AddPlayer());
            return ember;
        }

        private EmberPlayer NewClient()
        {
            var ember = NewEmber("Client");
            ember.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            // Awake가 불리지 않아 무기가 스스로 붙지 않는다.
            typeof(PlayerWeapon).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(ember.GetComponent<PlayerWeapon>(), null);
            return ember;
        }

        private void Send()
        {
            client.ApplySnapshot(server.CaptureSnapshot());
            client.ApplySkills(server.CaptureSkills());
        }

        private void FillGauge()
        {
            server.Kit.Hero.Gauge.Charge(new DamageInfo(100000, DamageKind.NormalAttack, server.PlayerUnit));
        }

        private void Request(SkillAction action, Vector3 vector = default)
        {
            serverKit.ReceiveReport(new SkillReport(action, new System.Numerics.Vector3(vector.x, vector.y, vector.z), default, ++number,
                server.CaptureSnapshot().UnitSerial), null);
        }

        [Test]
        public void Values_AreSmallAndPlain()
        {
            // 네트워크 직렬화는 공개 필드만 본다.
            foreach (var type in new[] { typeof(EmberKitSnapshot), typeof(AbilitySnapshot), typeof(SkillReport), typeof(SkillEvent) })
            {
                var all = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Assert.That(all.Select(field => field.IsPublic), Has.All.True, type.Name);
            }
        }

        // 내 PC가 보낸 요청과 보고. Deliver로 서버에 전한다.
        private List<SkillReport> Listen()
        {
            var sent = new List<SkillReport>();
            clientKit.Reported += (report, _) => sent.Add(report);
            return sent;
        }

        private void Deliver(List<SkillReport> sent)
        {
            foreach (var report in sent)
            {
                serverKit.ReceiveReport(report, null);
            }

            sent.Clear();
        }

        // 내 PC의 드라이버 한 프레임. 시간을 정해서 흘린다.
        private void StepClient(float deltaTime)
        {
            typeof(EmberKitDriver).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(clientKit, new object[] { deltaTime });
        }

        private static AbilitySlotState Hud(AbilitySlot slot)
        {
            return MatchViews.LocalAbilities.Get(slot);
        }

        [Test]
        public void MyKeys_StartHere_AndAskTheServer()
        {
            FillGauge();
            var sent = Listen();
            Assert.That(clientKit.UseSkill2(), Is.False);
            Assert.That(sent, Is.Empty, "아직 붙지 않았다");

            Send();
            Assert.That(clientKit.UseSkill1(new Vector3(float.NaN, 0f, 1f)), Is.False);
            Assert.That(clientKit.UseSkill1(Vector3.up), Is.False);
            Assert.That(clientKit.UseSkill1(new Vector3(2f, 3f, 0f)), Is.True);
            Assert.That(clientKit.UseSkill2(), Is.True);
            Assert.That(clientKit.UseUltimate(), Is.True);

            Assert.That(sent.Select(report => (report.Action, report.Number)), Is.EqualTo(new[]
            {
                (SkillAction.UseSkill1, 1), (SkillAction.ChargeBegan, 0), (SkillAction.UseSkill2, 2), (SkillAction.UseUltimate, 3),
            }));
            Assert.That(sent[0].Vector, Is.EqualTo(System.Numerics.Vector3.UnitX));
            Assert.That(client.Kit, Is.Null);
            var view = clientKit.View;
            Assert.That((view.IsCharging, view.IsHornCallCasting, view.IsFrenzyActive), Is.EqualTo((true, true, true)));
            Assert.That(view.ChargeDirection, Is.EqualTo(Vector3.right));
            Assert.That(view.IsHornCallOnSelf, Is.False);
            Assert.That(MatchViews.LocalAbilities.GaugeCurrent, Is.Zero);
            foreach (var slot in new[] { AbilitySlot.Skill1, AbilitySlot.Skill2, AbilitySlot.Ultimate })
            {
                Assert.That(Hud(slot).IsActive, Is.True);
                Assert.That(Hud(slot).CanUse, Is.False);
            }

            // 연타는 새 요청이 되지 않는다.
            var count = sent.Count;
            Assert.That(clientKit.UseSkill1(Vector3.right), Is.False);
            Assert.That(clientKit.UseSkill2(), Is.False);
            Assert.That(clientKit.UseUltimate(), Is.False);
            Assert.That(sent, Has.Count.EqualTo(count));
        }

        [Test]
        public void NotMine_OrDowned_OrEmptyGauge_SendsNothing()
        {
            var sent = Listen();
            Send();
            Assert.That(clientKit.UseUltimate(), Is.False, "게이지가 비었다");
            client.GetComponent<PlayerLocality>().IsLocalPlayer = false;
            Assert.That(clientKit.UseSkill2(), Is.False);
            client.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            server.PlayerUnit.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack));
            Send();
            Assert.That(clientKit.UseSkill1(Vector3.right), Is.False);
            Assert.That(clientKit.UseSkill2(), Is.False);
            Assert.That(sent, Is.Empty);
        }

        // 늦게 온 서버 값(요청 전, 처리 중, 끝)이 내 시간을 되감거나 다시 켜지 않는다.
        [Test]
        public void LateServerValues_DoNotRewindWhatIStarted()
        {
            var sent = Listen();
            var definition = server.Kit.Definition;
            Send();
            clientKit.UseSkill2();
            var view = clientKit.View;
            StepClient(0.3f);
            Send();
            Assert.That(view.IsHornCallCasting, Is.True, "요청 전의 값");
            Deliver(sent);
            Send();
            Assert.That(Hud(AbilitySlot.Skill2).ActiveRemaining, Is.EqualTo(definition.HornCall.Duration - 0.3f).Within(1e-4f));

            // 내 화면에서는 팔을 내리치면 범위가 뜨고, 서버의 효과가 와도 다시 뜨지 않는다.
            StepClient(definition.HornCallWindUp - 0.3f + 1e-3f);
            server.Kit.Tick(definition.HornCallWindUp - 0.1f);
            Send();
            Assert.That((view.IsHornCallCasting, view.IsHornCallActive, view.HornCallApplyCount), Is.EqualTo((false, true, 1)));
            Assert.That(view.IsHornCallOnSelf, Is.False, "누구에게 걸렸는지는 서버가 정한다");
            server.Kit.Tick(0.11f);
            Send();
            Assert.That((view.IsHornCallCasting, view.IsHornCallActive, view.HornCallApplyCount), Is.EqualTo((false, true, 1)));
            Assert.That(view.IsHornCallOnSelf, Is.True);

            // 내 시간으로 끝난 뒤에도 서버의 "사용 중"이 다시 켜지 않는다.
            StepClient(definition.HornCall.Duration - definition.HornCallWindUp);
            Assert.That(Hud(AbilitySlot.Skill2).IsActive, Is.False);
            Send();
            Assert.That(Hud(AbilitySlot.Skill2).IsActive, Is.False);
            Assert.That(Hud(AbilitySlot.Skill2).CooldownRemaining, Is.GreaterThan(definition.HornCall.Cooldown - 0.1f));
            server.Kit.Tick(definition.HornCall.Duration);
            Send();
            Assert.That(Hud(AbilitySlot.Skill2).CooldownRemaining, Is.EqualTo(definition.HornCall.Cooldown));
        }

        // 폭주의 연사와 탄은 내 시간으로 켜고 끈다.
        [Test]
        public void Frenzy_WeaponFollowsMyTime()
        {
            var sent = Listen();
            var definition = server.Kit.Definition;
            FillGauge();
            Send();
            var attack = client.GetComponent<PlayerWeapon>().Attack;
            clientKit.UseUltimate();
            client.ApplySkills(server.CaptureSkills());
            Assert.That((attack.FireRateMultiplier, attack.AmmoFreeCount), Is.EqualTo((definition.FrenzyFireRateMultiplier, 1)));
            Deliver(sent);
            Send();
            StepClient(definition.Frenzy.Duration);
            Send();
            Assert.That(server.Kit.Hero.Attack.AmmoFreeCount, Is.EqualTo(1));
            Assert.That((attack.FireRateMultiplier, attack.AmmoFreeCount), Is.EqualTo((1f, 0)));
            server.Kit.Tick(definition.Frenzy.Duration);
            Send();
            Assert.That((attack.FireRateMultiplier, attack.AmmoFreeCount), Is.EqualTo((1f, 0)));
        }

        [Test]
        public void Rejected_EverythingGoesBack()
        {
            var sent = Listen();
            FillGauge();
            Send();
            clientKit.UseSkill1(Vector3.right);
            clientKit.UseSkill2();
            clientKit.UseUltimate();
            server.PlayerUnit.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack));
            Deliver(sent);
            // 쓰러졌다는 값 없이 스킬 값만 와도 되돌아간다.
            client.ApplySkills(server.CaptureSkills());
            StepClient(0.02f);
            var view = clientKit.View;
            Assert.That((view.IsCharging, view.IsHornCallCasting, view.IsHornCallActive, view.IsFrenzyActive),
                Is.EqualTo((false, false, false, false)));
            var motor = client.GetComponent<UnitMotorDriver>();
            Assert.That((motor.JumpBlocked, motor.CrouchBlocked, motor.SpeedMultiplier), Is.EqualTo((false, false, 1f)));
            Assert.That(client.GetComponent<PlayerWeapon>().Attack.AmmoFreeCount, Is.Zero);
            Assert.That(Hud(AbilitySlot.Skill1).CanUse, Is.True);
        }

        // 하나만 거절되면 그것만 되돌아간다.
        [Test]
        public void OneRejected_TheOtherStays()
        {
            var sent = Listen();
            Send();
            Assert.That(serverKit.UseSkill1(Vector3.right), Is.True);
            clientKit.UseSkill1(Vector3.right);
            clientKit.UseSkill2();
            server.Kit.EndRemoteCharge();
            Deliver(sent);
            Send();
            StepClient(0.02f);
            Assert.That(clientKit.View.IsCharging, Is.False);
            Assert.That(clientKit.View.IsHornCallCasting, Is.True);
        }

        [Test]
        public void Predictions_DoNotSurvive_Down_Disable_Restart_OrSilence()
        {
            var sent = Listen();
            void Use()
            {
                Assert.That(clientKit.UseSkill1(Vector3.right), Is.True);
                Assert.That(clientKit.UseSkill2(), Is.True);
            }

            void AssertClean(string when)
            {
                var view = clientKit.View;
                Assert.That((view.IsCharging, view.IsHornCallCasting, view.IsHornCallActive), Is.EqualTo((false, false, false)), when);
                Assert.That(Hud(AbilitySlot.Skill2).IsActive, Is.False, when);
                var motor = client.GetComponent<UnitMotorDriver>();
                Assert.That(motor.JumpBlocked || motor.CrouchBlocked, Is.False, when);
            }

            Send();
            Use();
            StepClient(0.1f);
            for (var i = 0; i < 32; i++)
            {
                StepClient(0.1f);
            }

            AssertClean("답이 오지 않음");
            sent.Clear();

            Use();
            clientKit.enabled = false;
            clientKit.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(clientKit, null);
            clientKit.enabled = true;
            StepClient(0.02f);
            AssertClean("꺼짐");
            sent.Clear();

            Use();
            StepClient(0.02f);
            server.PlayerUnit.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack));
            client.ApplySnapshot(server.CaptureSnapshot());
            StepClient(0.02f);
            AssertClean("쓰러짐");
            sent.Clear();

            runner.Restart();
            Send();
            Use();
            StepClient(0.02f);
            runner.Restart();
            Send();
            StepClient(0.02f);
            AssertClean("재시작");

            // 재시작 전에 떠난 요청은 새 유닛이 실행하지 않는다.
            Deliver(sent);
            Assert.That(server.Kit.IsCharging || server.Kit.IsHornCallCasting, Is.False);
            Use();
            Deliver(sent);
            Send();
            StepClient(0.02f);
            Assert.That(server.Kit.IsCharging && clientKit.View.IsCharging, Is.True);
        }

        // 다시 접속한 PC의 첫 요청이 이미 처리된 번호로 보이지 않는다.
        [Test]
        public void Reconnected_NumbersContinue()
        {
            var sent = Listen();
            Send();
            clientKit.UseSkill1(Vector3.right);
            clientKit.UseSkill2();
            Deliver(sent);
            serverKit.ReceiveReport(new SkillReport(SkillAction.ChargeEnded, unitSerial: server.CaptureSnapshot().UnitSerial), null);
            server.Kit.Tick(server.Kit.Definition.Charge.Cooldown);

            client.GetComponent<PlayerLocality>().IsLocalPlayer = false;
            client = NewClient();
            clientKit = client.GetComponent<EmberKitDriver>();
            sent = Listen();
            Send();
            Assert.That(clientKit.UseSkill1(Vector3.right), Is.True);
            Assert.That(sent[0].Number, Is.EqualTo(3));
            Send();
            StepClient(0.02f);
            Assert.That(clientKit.View.IsCharging, Is.True);
        }

        [Test]
        public void Requests_AreJudgedByTheServerOnly()
        {
            Request(SkillAction.UseSkill1, new Vector3(float.NaN, 0f, 1f));
            Request(SkillAction.UseSkill1, Vector3.zero);
            Request(SkillAction.UseSkill1, Vector3.up);
            Request((SkillAction)99);
            Request(SkillAction.UseUltimate);
            Assert.That(server.Kit.IsCharging, Is.False);
            Assert.That(server.CaptureSkills().Ultimate.Active, Is.False, "게이지가 비었다");

            Request(SkillAction.UseSkill1, new Vector3(0f, 5f, 2f));
            Assert.That(server.Kit.IsCharging, Is.True);
            Assert.That(server.Kit.ChargeDirection, Is.EqualTo(System.Numerics.Vector3.UnitZ));
            Request(SkillAction.UseSkill1, Vector3.right);
            Assert.That(server.Kit.ChargeCount, Is.EqualTo(1), "돌진 중");
            Assert.That(server.Kit.ChargeDirection, Is.EqualTo(System.Numerics.Vector3.UnitZ));
            Request(SkillAction.ChargeEnded);
            Request(SkillAction.UseSkill1, Vector3.right);
            Assert.That(server.Kit.IsCharging, Is.False, "재사용 대기");

            FillGauge();
            server.PlayerUnit.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack));
            Request(SkillAction.UseSkill2);
            Request(SkillAction.UseUltimate);
            Assert.That(server.Kit.IsHornCallCasting, Is.False, "쓰러짐");
            Assert.That(server.CaptureSkills().Ultimate.Active, Is.False);
        }

        [Test]
        public void MatchNotInProgress_IgnoresRequests()
        {
            var match = runner.Current;
            match.Base.TakeDamage(new DamageInfo(match.Base.CurrentDurability, DamageKind.NormalAttack));
            Request(SkillAction.UseSkill2);
            Assert.That(server.Kit.IsHornCallCasting, Is.False);
        }

        [Test]
        public void ReportedBeginning_FarFromTheServersPosition_IsNotTrusted()
        {
            Request(SkillAction.UseSkill1, Vector3.forward);
            Request(SkillAction.ChargeBegan, new Vector3(0f, 0f, 50f));
            Assert.That(server.Kit.IsChargeBegun, Is.True);
            Assert.That(server.Kit.ChargeStart, Is.EqualTo(server.PlayerUnit.Position));
        }

        [Test]
        public void ReportedCrate_MustBeOnTheChargePath_AndDuringACharge()
        {
            DestructibleLink Crate(Vector3 position)
            {
                var crate = objects.NewGameObject("Crate").AddComponent<BoxCollider>().gameObject.AddComponent<DestructibleLink>();
                crate.transform.position = position;
                crate.ResetNew();
                return crate;
            }

            var origin = server.transform.position;
            var near = Crate(origin + new Vector3(0f, 1f, 6f));
            var far = Crate(origin + new Vector3(0f, 1f, 30f));
            var behind = Crate(origin + new Vector3(0f, 1f, -8f));
            Physics.SyncTransforms();
            void Report(DestructibleLink crate) => serverKit.ReceiveReport(new SkillReport(SkillAction.ChargeHitCrate, unitSerial: server.CaptureSnapshot().UnitSerial), crate);

            Report(near);
            Request(SkillAction.UseSkill1, Vector3.forward);
            Report(near);
            Assert.That(near.Destructible.IsBroken, Is.False, "아직 돌진 이동이 시작되지 않았다");
            Request(SkillAction.ChargeBegan, origin);
            serverKit.ReceiveReport(new SkillReport(SkillAction.ChargeHitCrate), null);
            Report(far);
            Report(behind);
            Report(near);

            Assert.That(near.Destructible.IsBroken, Is.True);
            Assert.That(far.Destructible.IsBroken, Is.False);
            Assert.That(behind.Destructible.IsBroken, Is.False);
            Assert.That(server.Kit.IsCharging, Is.True, "상자는 돌진을 끝내지 않는다");
        }

        [Test]
        public void ReportedWall_EndsTheChargeOnlyWhenHeadOn()
        {
            Request(SkillAction.UseSkill1, Vector3.forward);
            Request(SkillAction.ChargeBegan, server.transform.position);
            var point = server.PlayerUnit.Position + System.Numerics.Vector3.UnitZ * 3f;
            serverKit.ReceiveReport(new SkillReport(SkillAction.ChargeHitWall, point, System.Numerics.Vector3.UnitX,
                unitSerial: server.CaptureSnapshot().UnitSerial), null);
            Assert.That(server.Kit.IsCharging, Is.True, "스치는 벽");

            var effects = new List<SkillEffect>();
            serverKit.Happened += (happened, _) => effects.Add(happened.Effect);
            serverKit.ReceiveReport(new SkillReport(SkillAction.ChargeHitWall, point, -System.Numerics.Vector3.UnitZ,
                unitSerial: server.CaptureSnapshot().UnitSerial), null);
            Assert.That(server.Kit.IsCharging, Is.False);
            Assert.That(effects, Is.EqualTo(new[] { SkillEffect.EmberHitWall }));

            // 내 PC는 이미 보였고, 남의 PC는 받아서 보인다.
            Send();
            var shown = 0;
            clientKit.View.ChargeWallHit += (_, _) => shown++;
            clientKit.ApplyEvent(new SkillEvent(SkillEffect.EmberHitWall), null);
            Assert.That(shown, Is.Zero);
            client.GetComponent<PlayerLocality>().IsLocalPlayer = false;
            clientKit.ApplyEvent(new SkillEvent(SkillEffect.EmberHitWall), null);
            clientKit.ApplyEvent(new SkillEvent(SkillEffect.EnemyHitWall), null);
            Assert.That(shown, Is.EqualTo(2));
        }

        // 여럿이 건 호령과 폭주가 겹친 배율이 값 그대로 온다. 끝난 뒤에도 곱하고 나눈 오차가 쌓이지 않는다.
        [Test]
        public void Multipliers_AreCopied_EvenWhenHornCallsStack()
        {
            var hero = server.Kit.Hero;
            var definition = server.Kit.Definition;
            Send();
            var attack = client.GetComponent<PlayerWeapon>().Attack;

            void AssertCopied()
            {
                Send();
                Assert.That(attack.ReloadSpeedMultiplier, Is.EqualTo(hero.Attack.ReloadSpeedMultiplier));
                Assert.That(attack.FireRateMultiplier, Is.EqualTo(hero.Attack.FireRateMultiplier));
                Assert.That(attack.DamageMultiplier, Is.EqualTo(hero.Attack.DamageMultiplier));
                Assert.That(attack.AmmoFreeCount, Is.EqualTo(hero.Attack.AmmoFreeCount));
                Assert.That(server.CaptureSkills().MoveSpeedMultiplier, Is.EqualTo(hero.MoveSpeedMultiplier));
            }

            foreach (var caster in new[] { second, third })
            {
                Assert.That(caster.GetComponent<EmberKitDriver>().UseSkill2(), Is.True);
                caster.Kit.Tick(definition.HornCallWindUp);
                AssertCopied();
            }

            Assert.That(attack.ReloadSpeedMultiplier,
                Is.EqualTo(definition.HornCallReloadSpeedMultiplier * definition.HornCallReloadSpeedMultiplier).Within(1e-4f));
            Assert.That(clientKit.View.IsHornCallOnSelf, Is.False, "내가 쓴 호령이 아니다");

            FillGauge();
            Request(SkillAction.UseUltimate);
            AssertCopied();
            Assert.That(attack.AmmoFreeCount, Is.EqualTo(1));
            Assert.That(clientKit.View.IsFrenzyActive, Is.True);

            second.Kit.Tick(definition.HornCall.Duration);
            third.Kit.Tick(definition.HornCall.Duration);
            server.Kit.Tick(definition.Frenzy.Duration);
            AssertCopied();
            Assert.That(attack.AmmoFreeCount, Is.Zero);
            Assert.That(attack.ReloadSpeedMultiplier, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void HudSlots_ShowTheSameAsTheServers()
        {
            var names = AssetDatabase.LoadAssetAtPath<Game.Data.EmberKitAsset>("Assets/Game/Data/Heroes/EmberKit.asset").Names;
            var real = new CoreAbilitiesView(server.Kit.Hero, names);

            void AssertSame(string when)
            {
                Send();
                foreach (var slot in new[] { AbilitySlot.Skill1, AbilitySlot.Skill2, AbilitySlot.Ultimate })
                {
                    var a = real.Get(slot);
                    var b = MatchViews.LocalAbilities.Get(slot);
                    var info = when + " " + slot;
                    Assert.That(b.Name, Is.EqualTo(a.Name), info);
                    Assert.That(b.IsActive, Is.EqualTo(a.IsActive), info);
                    Assert.That(b.CooldownRemaining, Is.EqualTo(a.CooldownRemaining), info);
                    Assert.That(b.Cooldown, Is.EqualTo(a.Cooldown), info);
                    Assert.That(b.Duration, Is.EqualTo(a.Duration), info);
                    Assert.That(b.CanUse, Is.EqualTo(a.CanUse), info);
                }
            }

            AssertSame("처음");
            Request(SkillAction.UseSkill1, Vector3.forward);
            Request(SkillAction.UseSkill2);
            AssertSame("쓴 뒤");
            Request(SkillAction.ChargeEnded);
            server.Kit.Tick(3f);
            AssertSame("대기 중");
            FillGauge();
            AssertSame("게이지 가득");
            Request(SkillAction.UseUltimate);
            AssertSame("폭주");
            server.Kit.Tick(8f);
            server.Kit.Tick(20f);
            AssertSame("모두 끝남");
        }

        [Test]
        public void EqualsExceptTime_IsFalseOnlyWhenSomethingHappened()
        {
            var sent = server.CaptureSkills();
            void AssertChanged(bool changed, string when)
            {
                var now = server.CaptureSkills();
                Assert.That(now.EqualsExceptTime(sent), Is.EqualTo(!changed), when);
                sent = now;
            }

            server.Kit.Tick(0.1f);
            AssertChanged(false, "아무 일 없음");
            Request(SkillAction.UseSkill2);
            AssertChanged(true, "시전");
            server.Kit.Tick(0.1f);
            AssertChanged(false, "시전이 흐름");
            server.Kit.Tick(server.Kit.Definition.HornCallWindUp);
            AssertChanged(true, "효과가 걸림");
            Request(SkillAction.UseSkill1, Vector3.forward);
            AssertChanged(true, "돌진 허락");
            Request(SkillAction.ChargeBegan, server.transform.position);
            AssertChanged(true, "돌진 시작");
            Request(SkillAction.ChargeEnded);
            AssertChanged(true, "돌진 끝");
            server.Kit.Tick(0.1f);
            AssertChanged(false, "대기가 흐름");
            server.Kit.Tick(5.5f);
            AssertChanged(true, "호령이 끝남");
            runner.Restart();
            AssertChanged(true, "새 유닛");
        }

        [Test]
        public void SkillsBeforeTheUnit_AndSkillsOfAnOldUnit()
        {
            Request(SkillAction.UseSkill2);
            client.ApplySkills(server.CaptureSkills());
            Assert.That(clientKit.View, Is.Null);
            client.ApplySnapshot(server.CaptureSnapshot());
            Assert.That(clientKit.View.IsHornCallCasting, Is.True);

            var old = server.CaptureSkills();
            runner.Restart();
            client.ApplySnapshot(server.CaptureSnapshot());
            Assert.That(clientKit.View, Is.Null, "앞 유닛의 스킬은 남지 않는다");
            client.ApplySkills(old);
            Assert.That(clientKit.View, Is.Null);
            client.ApplySkills(server.CaptureSkills());
            Assert.That(clientKit.View.IsHornCallCasting, Is.False);

            server.ApplySkills(old);
            Assert.That(serverKit.Kit, Is.SameAs(server.Kit), "진짜 유닛은 받은 값을 무시한다");

            // 완전히 나가면 스킬도 놓는다.
            runner.RemovePlayer(server.PlayerUnit);
            Send();
            Assert.That(clientKit.View, Is.Null);
        }

        // 도중에 돌아온 PC: 처음 받은 값에 켜져 있던 것이 뷰가 알려질 때 이미 들어 있어, 표시가 시작을 다시 틀지 않는다.
        [Test]
        public void Reconnect_TheFirstViewAlreadyHasWhatIsOn()
        {
            Request(SkillAction.UseSkill2);
            server.Kit.Tick(server.Kit.Definition.HornCallWindUp);
            FillGauge();
            Request(SkillAction.UseUltimate);
            var seen = new List<(bool Horn, int Count, bool Frenzy)>();
            clientKit.KitChanged += driver => seen.Add((driver.View.IsHornCallActive, driver.View.HornCallApplyCount,
                driver.View.IsFrenzyActive));
            Send();
            Send();
            Assert.That(seen, Is.EqualTo(new[] { (true, 1, true) }));
        }

        [Test]
        public void Knockback_GoesToThePcThatMovesThePlayer()
        {
            Send();
            var received = new List<(Vector3, float)>();
            server.GetComponent<UnitMotorDriver>().KnockedBack += (displacement, duration) => received.Add((displacement, duration));

            Assert.That(Knockback.Apply(server.PlayerUnit, new Vector3(2f, 1f, 0f), 0.25f), Is.True);
            Assert.That(received, Is.EqualTo(new[] { (new Vector3(2f, 0f, 0f), 0.25f) }));
            Assert.That(server.GetComponent<Knockback>(), Is.Null, "서버에서는 밀지 않는다");
            Assert.That(Knockback.Apply(server.PlayerUnit, new Vector3(float.NaN, 0f, 0f), 0.25f), Is.False);

            Assert.That(Knockback.Apply(client.PlayerUnit, Vector3.right, 0.25f), Is.False, "복제는 받은 것만 밀린다");
            Assert.That(Knockback.ApplyReceived(client.PlayerUnit, received[0].Item1, received[0].Item2), Is.True);
            Assert.That(client.GetComponent<Knockback>(), Is.Not.Null);

            server.GetComponent<UnitMotorDriver>().MovedRemotely = false;
            Assert.That(Knockback.Apply(server.PlayerUnit, Vector3.right, 0.25f), Is.True);
            Assert.That(server.GetComponent<Knockback>(), Is.Not.Null, "끊긴 캐릭터는 서버에서 밀린다");
            Assert.That(received, Has.Count.EqualTo(1));
        }
    }
}
