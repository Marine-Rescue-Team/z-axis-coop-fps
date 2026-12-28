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
    /// 스킬 요청과 상태 복제(#195), 내 PC의 예측(#298)을 지연과 지터가 있는 통로로 확인한다. 개발용 ExtraEmbers의 loopback과 showReplicas로 연다:
    /// 내 PC(client, 복제), 서버의 진짜 엠버(server, 위치도 늦게 따라온다), 남의 PC에서 보는 내 엠버(watcher, 옆자리의 복제).
    /// 적과 상자는 서버의 것 하나를 함께 본다.
    /// </summary>
    public partial class NetworkSkillPlayTests : PlayTestFixture
    {
        private float Delay;
        private float Jitter;
        private float MaxRoundTrip => (Delay + Jitter) * 2f + 0.1f;

        private MatchRunner runner;
        private ExtraEmbers extras;
        private EmberPlayer client;
        private EmberPlayer server;
        private EmberPlayer watcher;
        private EmberKitDriver clientKit;
        private EmberKitDefinition definition;

        // 테스트가 바꾼 지연이 다음 테스트에 남지 않게 한다.
        public override void Setup()
        {
            base.Setup();
            Delay = 0.1f;
            Jitter = 0.1f;
        }

        private static FieldInfo Field(object target, string name)
        {
            return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        }

        private IEnumerator Open(int extraCount = 0)
        {
            TestStage.Floor();
            var match = new GameObject("Match");
            match.SetActive(false);
            runner = match.AddComponent<MatchRunner>();
            Field(runner, "playerSpawnPosition").SetValue(runner, Vector3.up * TestStage.DropHeight);
            extras = match.AddComponent<ExtraEmbers>();
            Field(extras, "extraCount").SetValue(extras, extraCount);
            Field(extras, "showReplicas").SetValue(extras, true);
            Field(extras, "replicaOffset").SetValue(extras, new Vector3(-20f, 0f, 0f));
            Field(extras, "loopback").SetValue(extras, true);
            Field(extras, "loopbackDelay").SetValue(extras, Delay);
            Field(extras, "loopbackJitter").SetValue(extras, Jitter);
            Field(extras, "emberPrefab").SetValue(extras, LoadPrefab(EmberPrefabPath).GetComponent<EmberPlayer>());
            match.SetActive(true);
            client = NewClient();
            yield return WaitUntil(() => clientKit.View != null, 2f, "내 엠버가 스킬 상태를 받는다");
            yield return Settle(client.transform, client.GetComponent<UnitMotorDriver>());
            server = (EmberPlayer)Field(extras, "loopbackServer").GetValue(extras);
            watcher = extras.Replicas.First();
            definition = server.Kit.Definition;
            yield return WaitSeconds(MaxRoundTrip);
        }

        private EmberPlayer NewClient()
        {
            var ember = Object.Instantiate(LoadPrefab(EmberPrefabPath), Vector3.up * TestStage.DropHeight, Quaternion.identity)
                .GetComponent<EmberPlayer>();
            ember.name = "Client";
            ember.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            IgnoreCursor(ember);
            clientKit = ember.GetComponent<EmberKitDriver>();
            return ember;
        }

        // 배치 실행에서는 커서가 잠기지 않을 수 있어, 커서와 상관없이 쓰게 한다.
        private static void IgnoreCursor(EmberPlayer ember)
        {
            Field(ember.GetComponent<PlayerWeapon>(), "look").SetValue(ember.GetComponent<PlayerWeapon>(), null);
            Field(ember.GetComponent<PlayerSkillInput>(), "look").SetValue(ember.GetComponent<PlayerSkillInput>(), null);
        }

        private static List<PlayerShot> RecordShots(EmberPlayer ember)
        {
            var shots = new List<PlayerShot>();
            ember.GetComponent<PlayerWeapon>().Shot += (_, shot) => shots.Add(shot);
            return shots;
        }

        private static void HoldFire()
        {
            InputSystem.QueueStateEvent(InputSystem.AddDevice<Mouse>(), new MouseState().WithButton(MouseButton.Left));
        }

        // E를 누른 바로 다음에 부른다. 그 프레임부터 시전이 끝날 때까지 한 발도 쏘지 않는지 본다. 끝나면 shots는 끝난 프레임부터 센 것이다.
        private IEnumerator AssertNoShotsWhileCasting(EmberKitDriver kit, List<PlayerShot> shots)
        {
            shots.Clear();
            yield return null;
            Assert.That(kit.View.IsHornCallCasting, Is.True, "누른 프레임에 시전을 시작한다");
            var frames = 0;
            while (kit.View.IsHornCallCasting)
            {
                Assert.That(shots.Count, Is.Zero, "시전 " + frames + "번째 프레임");
                Assert.That(++frames, Is.LessThan(FramesFor(2f)));
                yield return null;
            }

            TestContext.WriteLine("blocked " + frames * Time.captureDeltaTime);
            Assert.That(frames * Time.captureDeltaTime, Is.EqualTo(kit.Kit != null
                ? kit.Kit.Definition.HornCallWindUp
                : definition.HornCallWindUp).Within(0.04f));
        }

        private NetworkLoopback Disconnect(bool destroyClient = false)
        {
            var link = (NetworkLoopback)Field(extras, "loopbackLink").GetValue(extras);
            link.Dispose();
            Field(extras, "loopbackLink").SetValue(extras, null);
            if (destroyClient)
            {
                Object.Destroy(client.gameObject);
            }

            return link;
        }

        private void FillGauge()
        {
            server.Kit.Hero.Gauge.Charge(new DamageInfo(100000, DamageKind.NormalAttack, server.PlayerUnit));
        }

        private string Info()
        {
            return "client=" + client.transform.position.ToString("F2") + " server=" + server.transform.position.ToString("F2") +
                   " watcher=" + (watcher.transform.position + new Vector3(20f, 0f, 0f)).ToString("F2");
        }

        // 값과 위치가 모두 도착한 뒤에는 셋이 같다.
        private IEnumerator AssertSettledTogether()
        {
            yield return WaitSeconds(MaxRoundTrip);
            Assert.That(TestStage.Flat(server.transform.position - client.transform.position), Is.LessThan(0.02f), Info());
            Assert.That(TestStage.Flat(watcher.transform.position + new Vector3(20f, 0f, 0f) - client.transform.position),
                Is.LessThan(0.02f), Info());
            Assert.That(client.GetComponent<UnitMotorDriver>().SpeedMultiplier, Is.EqualTo(server.Kit.Hero.MoveSpeedMultiplier));
            foreach (var ember in new[] { client, watcher })
            {
                var view = ember.GetComponent<EmberKitDriver>().View;
                Assert.That(view.IsCharging, Is.EqualTo(server.Kit.IsCharging));
                Assert.That(view.IsHornCallCasting, Is.EqualTo(server.Kit.IsHornCallCasting));
                Assert.That(view.IsHornCallActive, Is.EqualTo(server.Kit.IsHornCallActive));
                Assert.That(view.HornCallApplyCount, Is.EqualTo(server.Kit.HornCallApplyCount));
                var attack = ember.GetComponent<PlayerWeapon>().Attack;
                var real = server.Kit.Hero.Attack;
                Assert.That(attack.ReloadSpeedMultiplier, Is.EqualTo(real.ReloadSpeedMultiplier));
                Assert.That(attack.FireRateMultiplier, Is.EqualTo(real.FireRateMultiplier));
                Assert.That(attack.DamageMultiplier, Is.EqualTo(real.DamageMultiplier));
                Assert.That(attack.AmmoFreeCount, Is.EqualTo(real.AmmoFreeCount));
            }

            var skill1 = MatchViews.LocalAbilities.Get(AbilitySlot.Skill1);
            Assert.That(skill1.CooldownRemaining,
                Is.EqualTo(server.Kit.Hero.Abilities.Get(AbilitySlot.Skill1).CooldownRemaining).Within(Delay + Jitter + 0.05f));
        }

        // ---- 뿔 들이받기 ----

        [UnityTest]
        public IEnumerator Charge_MovesInThePressedFrame_TheFullDistance_Once(
            [Values(0f, 0.15f)] float delay, [Values(0f, 0.1f)] float jitter, [Values(60f, 15f)] float frameRate)
        {
            Delay = delay;
            Jitter = jitter;
            yield return Open();
            SetFrameRate(frameRate);
            yield return null;
            var start = client.transform.position;
            var watcherView = watcher.GetComponent<EmberKitDriver>().View;
            var watcherStart = watcher.transform.position;
            var watcherMovedBeforeCharging = -1f;
            var starts = 0;
            var was = false;
            var last = start.z;
            var back = 0f;

            // 키는 이 프레임의 Update가 읽는다. 다음 yield 뒤에는 그 프레임의 이동까지 끝나 있다.
            HoldKeys(Key.LeftShift);
            yield return null;
            var firstStep = client.transform.position.z - start.z;
            Assert.That(clientKit.View.IsCharging, Is.True);
            Assert.That(firstStep, Is.EqualTo(definition.ChargeSpeed / frameRate).Within(0.05f), "누른 프레임에 움직인다");
            Assert.That(MatchViews.LocalAbilities.Get(AbilitySlot.Skill1).IsActive, Is.True);
            ReleaseAllKeys();
            for (var i = 0; i < FramesFor(2f); i++)
            {
                starts += clientKit.View.IsCharging && !was ? 1 : 0;
                was = clientKit.View.IsCharging;
                back = Mathf.Max(back, last - client.transform.position.z);
                last = client.transform.position.z;
                if (watcherMovedBeforeCharging < 0f && watcherView.IsCharging)
                {
                    watcherMovedBeforeCharging = TestStage.Flat(watcher.transform.position - watcherStart);
                }

                yield return null;
            }

            var distance = definition.ChargeSpeed * definition.Charge.Duration;
            Assert.That(client.transform.position.z - start.z, Is.EqualTo(distance).Within(0.1f));
            Assert.That(back, Is.LessThan(0.01f), "뒤로 튀지 않는다");
            Assert.That(starts, Is.EqualTo(1));
            Assert.That(server.Kit.ChargeCount, Is.EqualTo(1));
            Assert.That(watcherMovedBeforeCharging, Is.InRange(0f, 3f), "남의 화면에서 동작과 이동이 함께 시작한다");
            yield return AssertSettledTogether();

            // 대기 중에는 아무 일도 일어나지 않는다.
            yield return Tap(Key.LeftShift);
            yield return WaitSeconds(MaxRoundTrip + 0.5f);
            Assert.That(server.Kit.ChargeCount, Is.EqualTo(1));
            Assert.That(client.transform.position.z, Is.EqualTo(start.z + distance).Within(0.1f));
        }

        // 서버가 거절하면(여기서는 내 PC가 아직 모르는 재사용 대기) 그 자리에서 멈추고 막힘과 표시가 풀린다.
        [UnityTest]
        public IEnumerator Rejected_TheChargeStopsWhereItIs()
        {
            Delay = 0.1f;
            Jitter = 0f;
            yield return Open();
            Assert.That(server.GetComponent<EmberKitDriver>().UseSkill1(Vector3.forward), Is.True);
            server.Kit.EndRemoteCharge();
            yield return Tap(Key.LeftShift);
            yield return Tap(Key.E);
            Assert.That(clientKit.View.IsCharging, Is.True);
            var last = client.transform.position.z;
            var stoppedAt = -1f;
            for (var i = 0; i < FramesFor(1f); i++)
            {
                Assert.That(client.transform.position.z, Is.GreaterThanOrEqualTo(last - 0.01f));
                last = client.transform.position.z;
                if (stoppedAt < 0f && !clientKit.View.IsCharging)
                {
                    stoppedAt = last;
                }

                yield return null;
            }

            var motor = client.GetComponent<UnitMotorDriver>();
            Assert.That(stoppedAt, Is.InRange(1f, 6f), "답이 온 때 멈춘다");
            Assert.That(last, Is.EqualTo(stoppedAt).Within(0.4f));
            Assert.That(motor.JumpBlocked || motor.CrouchBlocked, Is.False);
            Assert.That(server.Kit.ChargeCount, Is.EqualTo(1));
            Assert.That(server.Kit.IsHornCallCasting || server.Kit.IsHornCallActive, Is.True, "호령은 받아들여졌다");
            yield return AssertSettledTogether();
        }

        // 돌진하면서 호령과 폭주를 모두 쓴다. 답이 오기 전에도 함께 돌고, 끝에는 서버와 같다.
        [UnityTest]
        public IEnumerator AllThreeAtOnce_ThenDownedAndRevived_LeavesNothing()
        {
            yield return Open();
            FillGauge();
            yield return WaitSeconds(MaxRoundTrip);
            yield return Tap(Key.LeftShift);
            yield return Tap(Key.E);
            yield return Tap(Key.Q);
            var view = clientKit.View;
            Assert.That((view.IsCharging, view.IsHornCallCasting, view.IsFrenzyActive), Is.EqualTo((true, true, true)));
            Assert.That(server.Kit.IsCharging, Is.False, "서버는 아직 모른다");
            yield return WaitUntil(() => server.Kit.IsCharging && server.Kit.IsHornCallCasting, MaxRoundTrip, "서버도 쓴다");
            server.PlayerUnit.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack));
            yield return WaitSeconds(MaxRoundTrip);
            Assert.That(client.PlayerUnit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That((view.IsCharging, view.IsHornCallCasting, view.IsHornCallActive, view.IsFrenzyActive),
                Is.EqualTo((false, false, false, false)));
            var motor = client.GetComponent<UnitMotorDriver>();
            Assert.That(motor.JumpBlocked || motor.CrouchBlocked, Is.False);
        }

        [UnityTest]
        public IEnumerator HornCall_MyGestureAndAreaStartWithoutWaiting_AndOnlyOnce()
        {
            Delay = 0.15f;
            Jitter = 0f;
            yield return Open();
            var arms = client.GetComponent<FirstPersonAnimationDriver>();
            var body = client.GetComponent<CharacterAnimationDriver>();
            var motor = client.GetComponent<UnitMotorDriver>();
            HoldKeys(Key.E);
            yield return null;
            Assert.That(arms.IsHornCallGesturePlaying, Is.True, "누른 프레임에 동작을 시작한다");
            ReleaseAllKeys();
            var areaAt = -1f;
            var buffAt = -1f;
            var counts = 0;
            var lastCount = clientKit.View.HornCallApplyCount;
            for (var i = 1; i < FramesFor(3f); i++)
            {
                yield return null;
                counts += clientKit.View.HornCallApplyCount != lastCount ? 1 : 0;
                lastCount = clientKit.View.HornCallApplyCount;
                areaAt = areaAt < 0f && clientKit.View.IsHornCallActive ? i * Time.captureDeltaTime : areaAt;
                buffAt = buffAt < 0f && motor.SpeedMultiplier > 1f ? i * Time.captureDeltaTime : buffAt;
            }

            TestContext.WriteLine("area " + areaAt + " buff " + buffAt);
            Assert.That(areaAt, Is.EqualTo(definition.HornCallWindUp).Within(0.04f), "내 화면에서 팔을 내리칠 때 범위가 뜬다");
            Assert.That(buffAt, Is.EqualTo(definition.HornCallWindUp + Delay * 2f).Within(0.07f), "버프는 서버 값이 올 때 걸린다");
            Assert.That(counts, Is.EqualTo(1));
            Assert.That(body.HornCallCount, Is.EqualTo(1));
            yield return AssertSettledTogether();
        }

        // 시전하는 동안(내 화면 기준) 쏘지 않고, 발사 버튼을 누른 채였으면 끝난 뒤 이어서 쏜다(#321).
        [UnityTest]
        public IEnumerator HornCall_BlocksFireWhileCasting_ThenKeepsFiring()
        {
            yield return Open();
            var shots = RecordShots(client);
            HoldFire();
            yield return WaitSeconds(0.5f);
            Assert.That(shots.Count, Is.GreaterThan(0));

            HoldKeys(Key.E);
            yield return AssertNoShotsWhileCasting(clientKit, shots);
            yield return WaitSeconds(0.3f);
            Assert.That(shots.Count, Is.GreaterThan(0), "다시 누르지 않아도 이어서 쏜다");
            InputSystem.QueueStateEvent(Mouse.current, new MouseState());
            yield return AssertSettledTogether();
            Assert.That(client.GetComponent<PlayerWeapon>().Attack.Ammo, Is.EqualTo(server.Kit.Hero.Attack.Ammo));
        }

        // 서버가 거절하면(여기서는 내 PC가 아직 모르는 재사용 대기) 시전 시간이 남았어도 바로 다시 쏜다(#321).
        [UnityTest]
        public IEnumerator HornCall_Rejected_FiresAgainRightAway()
        {
            Delay = 0.1f;
            Jitter = 0f;
            yield return Open();
            // 서버에서는 이미 쓰고 시전도 끝나 대기 중인데, 내 PC에는 그 값이 아직 오지 않았다.
            Assert.That(server.Kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            server.Kit.Tick(definition.HornCallWindUp);
            Assert.That(server.Kit.IsHornCallCasting, Is.False);
            var shots = RecordShots(client);
            HoldFire();
            HoldKeys(Key.E);
            yield return null;
            Assert.That(clientKit.View.IsHornCallCasting, Is.True);
            Assert.That(shots.Count, Is.Zero);
            var frames = 0;
            while (shots.Count == 0 && frames < FramesFor(1.5f))
            {
                yield return null;
                frames++;
                Assert.That(shots.Count == 0 || !clientKit.View.IsHornCallCasting, Is.True);
            }

            TestContext.WriteLine("fired again after " + frames * Time.captureDeltaTime);
            Assert.That(frames * Time.captureDeltaTime, Is.LessThan(MaxRoundTrip).And.LessThan(definition.HornCallWindUp));
        }

        // 시전하다 쓰러져도 막힌 채로 남지 않는다(#321).
        [UnityTest]
        public IEnumerator HornCall_DownedWhileCasting_DoesNotKeepFireBlocked()
        {
            yield return Open();
            var weapon = client.GetComponent<PlayerWeapon>();
            yield return Tap(Key.E);
            Assert.That(weapon.FireBlocked, Is.True);
            yield return WaitUntil(() => server.Kit.IsHornCallCasting, MaxRoundTrip, "서버도 시전한다");
            server.PlayerUnit.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack));
            yield return WaitUntil(() => client.PlayerUnit.State == UnitLifeState.Downed, MaxRoundTrip, "쓰러짐");
            yield return null;
            Assert.That(weapon.FireBlocked, Is.False);
        }

        [UnityTest]
        public IEnumerator Charge_CarriesAndPushesEnemies_ByTheSyncedPosition()
        {
            yield return Open();
            var enemy = TestStage.Enemy(runner, new Vector3(0f, 0f, 2.5f));
            var side = TestStage.Enemy(runner, new Vector3(0.4f, 0f, 5f));
            yield return Settle(enemy.transform, enemy.GetComponent<UnitMotorDriver>());
            var pushedOnClient = 0;
            var pushedOnWatcher = 0;
            clientKit.View.ChargePushed += _ => pushedOnClient++;
            watcher.GetComponent<EmberKitDriver>().View.ChargePushed += _ => pushedOnWatcher++;
            var start = client.transform.position;

            yield return Tap(Key.LeftShift);
            var held = false;
            var worst = 0f;
            for (var i = 0; i < FramesFor(2.5f); i++)
            {
                held |= enemy.Unit.IsHeld;
                if (enemy.Unit.IsHeld)
                {
                    worst = Mathf.Max(worst, server.transform.position.z - enemy.transform.position.z);
                }

                yield return null;
            }

            var end = client.transform.position;
            TestContext.WriteLine(Info() + " enemy=" + enemy.transform.position.ToString("F2") + " side=" +
                                  side.transform.position.ToString("F2") + " worst=" + worst);
            Assert.That(end.z - start.z, Is.GreaterThan(definition.ChargeSpeed * definition.Charge.Duration - 0.5f), "적에 막히지 않는다");
            Assert.That(held, Is.True);
            foreach (var link in new[] { enemy, side })
            {
                Assert.That(link.Unit.IsHeld, Is.False);
                Assert.That(link.Unit.MaxHealth - link.Unit.CurrentHealth, Is.EqualTo(definition.ChargeDamage));
                Assert.That(link.transform.position.z, Is.GreaterThan(end.z + 0.5f), "엠버 앞으로 밀려났다");
            }

            Assert.That(pushedOnClient, Is.EqualTo(2));
            Assert.That(pushedOnWatcher, Is.EqualTo(2));
            yield return AssertSettledTogether();
        }

        // 돌진하는 동안만 적을 지나가고, 끝나 떨어지면 다시 막힌다. 통로가 끄는 충돌과 섞이지 않게 통로를 끊고 값만 넣어 본다.
        [UnityTest]
        public IEnumerator Charge_PassesEnemiesOnlyWhileCharging()
        {
            yield return Open();
            Disconnect();
            var enemy = TestStage.Enemy(runner, new Vector3(6f, 0f, 2f)).GetComponent<CharacterController>();
            var body = client.GetComponent<CharacterController>();
            Assert.That(clientKit.UseSkill1(Vector3.forward), Is.True);
            yield return null;
            yield return null;
            Assert.That(clientKit.View.IsCharging, Is.True);
            Assert.That(Physics.GetIgnoreCollision(body, enemy), Is.True);
            yield return WaitSeconds(definition.Charge.Duration + 0.2f);
            Assert.That(clientKit.View.IsCharging, Is.False);
            Assert.That(Physics.GetIgnoreCollision(body, enemy), Is.False);
        }

        // 상자와 적이 함께 있는 길. 서버의 적은 혼자 하는 판과 같은 피해를 받고 같은 자리까지 끌려가 밀린다.
        [UnityTest]
        public IEnumerator Charge_WithACrateAndAnEnemy_EndsLikeAlone([Values(5.2f, 1.6f)] float enemyZ, [Values(60f, 15f)] float frameRate,
            [Values(0f, 0.15f)] float delay)
        {
            const float crateZ = 3f;
            DestructibleLink Crate()
            {
                var crate = TestStage.Box("Crate", new Vector3(0f, 1f, crateZ), new Vector3(2f, 2f, 1f)).AddComponent<DestructibleLink>();
                crate.ResetNew();
                Physics.SyncTransforms();
                return crate;
            }

            // 혼자 하는 판.
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var alone = TestStage.Enemy(Runner, new Vector3(0f, 0f, enemyZ));
            yield return Settle(alone.transform, alone.GetComponent<UnitMotorDriver>());
            Crate();
            SetFrameRate(frameRate);
            yield return null;
            Assert.That(Ember.GetComponent<EmberKitDriver>().UseSkill1(Vector3.forward), Is.True);
            yield return WaitSeconds(2.5f);
            var expected = alone.transform.position;
            var expectedDamage = alone.Unit.MaxHealth - alone.Unit.CurrentHealth;
            SetFrameRate(DefaultFrameRate);
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.GetComponentInChildren<EmberPlayer>() != null || root.GetComponentInChildren<MatchRunner>() != null
                    || root.GetComponentInChildren<UnitLink>() != null || root.GetComponentInChildren<DestructibleLink>() != null
                    || root.name == "Floor")
                {
                    Object.Destroy(root);
                }
            }

            yield return null;
            Delay = delay;
            yield return Open();
            var enemy = TestStage.Enemy(runner, new Vector3(0f, 0f, enemyZ));
            yield return Settle(enemy.transform, enemy.GetComponent<UnitMotorDriver>());
            var crate = Crate();
            SetFrameRate(frameRate);
            yield return null;
            yield return Tap(Key.LeftShift);
            for (var i = 0; i < FramesFor(3f); i++)
            {
                AssertFinite(server.Kit.ChargeStep);
                yield return null;
            }

            var damage = enemy.Unit.MaxHealth - enemy.Unit.CurrentHealth;
            TestContext.WriteLine("alone=" + expected.ToString("F2") + " -" + expectedDamage + " net=" +
                                  enemy.transform.position.ToString("F2") + " -" + damage + " " + Info());
            Assert.That(crate.Destructible.IsBroken, Is.True);
            Assert.That(damage, Is.EqualTo(expectedDamage));
            // 15fps에서는 돌진 한 프레임이 1.33m라, 위치가 몰려 오는 때에 따라 자리 보정이 조금 다르다.
            Assert.That(enemy.transform.position.z, Is.EqualTo(expected.z).Within(frameRate < 30f ? 0.7f : 0.3f));
            Assert.That(enemy.Unit.IsHeld, Is.False);
        }

        [UnityTest]
        public IEnumerator Disconnect_RightAfterACrate_TheServerFinishesTheRest()
        {
            yield return Open();
            var crate = TestStage.Box("Crate", new Vector3(0f, 1f, 2f), new Vector3(2f, 2f, 1f)).AddComponent<DestructibleLink>();
            crate.ResetNew();
            Physics.SyncTransforms();
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => server.transform.position.z > 2f, 2f, "상자를 지남");
            Assert.That(crate.Destructible.IsBroken, Is.True);
            Assert.That(server.Kit.IsCharging, Is.True);
            Disconnect(destroyClient: true);
            for (var i = 0; i < FramesFor(1f); i++)
            {
                AssertFinite(server.Kit.ChargeStep);
                yield return null;
            }

            TestContext.WriteLine("server=" + server.transform.position.ToString("F2"));
            Assert.That(server.Kit.IsCharging, Is.False);
            // 위치가 몰려 온 만큼 서버의 돌진 시간은 조금 어긋날 수 있다.
            Assert.That(server.transform.position.z, Is.EqualTo(definition.ChargeSpeed * definition.Charge.Duration).Within(2f));
        }

        // 내 화면의 상자와 서버의 상자를 따로 두고 MapSync처럼 잇는다(#200). 서버의 것은 내 PC의 살핌과 충돌에 걸리지 않게 한다.
        private (DestructibleLink Mine, DestructibleLink Real, List<string> Events) SplitCrate(float z)
        {
            var real = TestStage.Box("ServerCrate", new Vector3(0f, 1f, z), Vector3.one * 2f).AddComponent<DestructibleLink>();
            real.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            Physics.IgnoreCollision(client.GetComponent<CharacterController>(), real.GetComponent<Collider>());
            real.ResetNew();
            var mine = TestStage.Box("ClientCrate", new Vector3(0f, 1f, z), Vector3.one * 2f).AddComponent<DestructibleLink>();
            mine.BindReplica(real.Destructible.MaxHealth, real.Destructible.CurrentHealth);
            Physics.SyncTransforms();
            var events = new List<string>();
            mine.View.Broken += () => events.Add("Broken");
            var link = (NetworkLoopback)Field(extras, "loopbackLink").GetValue(extras);
            link.ToServerTarget = target => ReferenceEquals(target, mine) ? real : target;
            real.Destructible.Damaged += (crate, _) =>
            {
                var health = crate.CurrentHealth;
                link.SendToClient(() => mine.ApplyHealth(health));
            };
            real.Destructible.Broken += _ => link.SendToClient(mine.ApplyBroken);
            return (mine, real, events);
        }

        // 내 화면에서는 닿자마자 부서지고, 서버도 부수면 표시는 한 번이다.
        [UnityTest]
        public IEnumerator Charge_BreaksMyCrateRightAway_AndOnlyOnce([Values(60f, 15f)] float frameRate)
        {
            Delay = 0.15f;
            yield return Open();
            SetFrameRate(frameRate);
            var (mine, real, events) = SplitCrate(4f);
            var start = client.transform.position;
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => mine.Destructible.IsBroken, 0.5f, "내 화면에서 부서진다");
            Assert.That(real.Destructible.IsBroken, Is.False, "서버는 아직 모른다");
            Assert.That(client.transform.position.z, Is.LessThan(3f), "상자에 닿기 전이나 닿은 자리");
            Assert.That(mine.GetComponent<Renderer>().enabled, Is.False);
            yield return WaitSeconds(1.5f);

            Assert.That(real.Destructible.IsBroken, Is.True);
            Assert.That(mine.Destructible.IsBroken, Is.True);
            Assert.That(events, Is.EqualTo(new[] { "Broken" }));
            Assert.That(client.transform.position.z - start.z, Is.EqualTo(definition.ChargeSpeed
                * (definition.Charge.Duration - definition.ChargeCrateHitPause)).Within(0.15f));
        }

        // 서버가 돌진을 거절하면 상자가 서버의 체력으로 돌아온다. 그 자리에 서 있으면 비켜난 뒤에 막는다.
        [UnityTest]
        public IEnumerator Charge_Rejected_MyCrateComesBack_AndDoesNotTrapMe()
        {
            Delay = 0.1f;
            Jitter = 0f;
            yield return Open();
            var (mine, real, _) = SplitCrate(4f);
            real.Destructible.TakeDamage(new DamageInfo(20, DamageKind.NormalAttack));
            yield return WaitSeconds(MaxRoundTrip);
            Assert.That(server.GetComponent<EmberKitDriver>().UseSkill1(Vector3.forward), Is.True);
            server.Kit.EndRemoteCharge();
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => mine.Destructible.IsBroken, 0.5f, "내 화면에서 부서진다");
            yield return WaitUntil(() => !mine.Destructible.IsBroken, MaxRoundTrip, "돌아온다");
            Assert.That(real.Destructible.IsBroken, Is.False);
            Assert.That(mine.Destructible.CurrentHealth, Is.EqualTo(30));
            Assert.That(mine.GetComponent<Renderer>().enabled, Is.True);

            yield return WaitSeconds(0.3f);
            var body = client.GetComponent<CharacterController>();
            var crate = mine.GetComponent<Collider>();
            TestContext.WriteLine("stopped z=" + client.transform.position.z.ToString("F2") + " collider=" + crate.enabled);
            Assert.That(client.transform.position.z, Is.InRange(2.7f, 5.3f), "상자 안에서 멈춘 때를 본다");
            Assert.That(crate.enabled, Is.False);
            HoldKeys(Key.W);
            yield return WaitUntil(() => crate.enabled, 2f, "걸어 나오면 다시 막는다");
            ReleaseAllKeys();
            Assert.That(client.transform.position.z, Is.GreaterThan(5.3f));
            Assert.That(Physics.ComputePenetration(body, client.transform.position, Quaternion.identity, crate,
                crate.transform.position, crate.transform.rotation, out _, out var depth) && depth > 0.1f, Is.False);
        }

        private static void AssertFinite(System.Numerics.Vector3 step)
        {
            Assert.That(float.IsNaN(step.LengthSquared()) || float.IsInfinity(step.LengthSquared()), Is.False, "ChargeStep=" + step);
        }

        [UnityTest]
        public IEnumerator Charge_BreaksCratesOnTheServer_AndPassesThem(
            [Values(0f, 0.15f)] float delay, [Values(0f, 0.1f)] float jitter, [Values(60f, 15f)] float frameRate)
        {
            Delay = delay;
            Jitter = jitter;
            yield return Open();
            SetFrameRate(frameRate);
            var crate = TestStage.Box("Crate", new Vector3(0f, 1f, 4f), Vector3.one * 2f).AddComponent<DestructibleLink>();
            var beside = TestStage.Box("Beside", new Vector3(5f, 1f, 4f), Vector3.one * 2f).AddComponent<DestructibleLink>();
            crate.ResetNew();
            beside.ResetNew();
            Physics.SyncTransforms();
            var start = client.transform.position;

            yield return Tap(Key.LeftShift);
            yield return WaitSeconds(1.5f);

            var moved = client.transform.position.z - start.z;
            var expected = definition.ChargeSpeed * (definition.Charge.Duration - definition.ChargeCrateHitPause);
            Assert.That(crate.Destructible.IsBroken, Is.True);
            Assert.That(beside.Destructible.IsBroken, Is.False);
            Assert.That(moved, Is.EqualTo(expected).Within(0.15f), "닿은 자리에서 잠깐 멈췄다가 지나간다");
            yield return AssertSettledTogether();
        }

        [UnityTest]
        public IEnumerator Charge_IntoAWall_StopsThere_AndEveryoneSeesTheHitOnce(
            [Values(0f, 0.15f)] float delay, [Values(0f, 0.1f)] float jitter, [Values(60f, 15f)] float frameRate)
        {
            const float wallZ = 4f;
            Delay = delay;
            Jitter = jitter;
            yield return Open();
            SetFrameRate(frameRate);
            TestStage.Block("Wall", -5f, 5f, wallZ, wallZ + 0.5f, 3f);
            TestStage.Block("WatcherWall", -25f, -15f, wallZ, wallZ + 0.5f, 3f);
            Physics.SyncTransforms();
            var mine = 0;
            var others = 0;
            clientKit.View.ChargeWallHit += (_, _) => mine++;
            watcher.GetComponent<EmberKitDriver>().View.ChargeWallHit += (_, _) => others++;

            yield return Tap(Key.LeftShift);
            yield return WaitSeconds(1.5f);

            Assert.That(client.transform.position.z, Is.InRange(wallZ - 0.6f, wallZ - 0.3f), Info());
            Assert.That(server.Kit.IsCharging, Is.False);
            Assert.That(mine, Is.EqualTo(1));
            Assert.That(others, Is.EqualTo(1));
            yield return AssertSettledTogether();
        }

        // 끊기면 옮길 PC가 없다. 서버가 남은 돌진을 직접 하고 제때 끝내며 적을 놓는다.
        [UnityTest]
        public IEnumerator Disconnect_DuringACharge_TheServerFinishesIt([Values(true, false)] bool atTheStart)
        {
            yield return Open();
            var enemy = TestStage.Enemy(runner, new Vector3(0f, 0f, 2.5f));
            yield return Settle(enemy.transform, enemy.GetComponent<UnitMotorDriver>());
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => atTheStart ? server.Kit.IsCharging : enemy.Unit.IsHeld, 1f, "돌진 중");

            Disconnect(destroyClient: true);
            yield return WaitSeconds(definition.Charge.Duration + 0.05f);
            Assert.That(server.Kit.IsCharging, Is.False);
            Assert.That(server.Kit.Carried, Is.Empty);
            yield return WaitSeconds(1f);
            Assert.That(enemy.Unit.IsHeld, Is.False, "띄워 민 적도 착지하면 풀린다");
            var end = server.transform.position;
            TestContext.WriteLine("server=" + end.ToString("F2") + " enemy=" + enemy.transform.position.ToString("F2"));
            Assert.That(end.z, Is.GreaterThan(3f));
            Assert.That(end.y, Is.EqualTo(0f).Within(0.05f));
            Assert.That(enemy.transform.position.z, Is.GreaterThan(end.z + 0.5f));

            // 끊긴 캐릭터도 넉백을 받는다.
            Assert.That(Knockback.Apply(server.PlayerUnit, Vector3.back * 2f, 0.2f), Is.True);
            yield return WaitSeconds(0.5f);
            Assert.That(server.transform.position.z, Is.EqualTo(end.z - 2f).Within(0.1f));
        }

        // ---- 방울 호령, 붉은 코 폭주 ----

        [UnityTest]
        public IEnumerator HornCalls_FromMeAndAnother_StackOnMyMovement_AndEnd()
        {
            yield return Open(extraCount: 1);
            var other = extras.Extras[0];
            var animation = watcher.GetComponent<CharacterAnimationDriver>();
            var gestures = animation.HornCallCount;

            // 남이 건 호령이 내 이동에 걸린다.
            Assert.That(other.GetComponent<EmberKitDriver>().UseSkill2(), Is.True);
            yield return WaitSeconds(definition.HornCallWindUp + 0.05f);
            yield return AssertSettledTogether();
            var one = definition.HornCallMoveSpeedMultiplier;
            var motor = client.GetComponent<UnitMotorDriver>();
            Assert.That(motor.SpeedMultiplier, Is.EqualTo(one).Within(1e-4f));

            yield return Tap(Key.E);
            yield return WaitUntil(() => clientKit.View.IsHornCallCasting, MaxRoundTrip, "시전");
            Assert.That(motor.SpeedMultiplier, Is.EqualTo(one).Within(1e-4f), "시전 중에는 아직 걸리지 않는다");
            var body = animation.Animator;
            var gestureLayer = body.GetLayerIndex(animation.GestureLayer);
            yield return WaitUntil(() => body.GetCurrentAnimatorStateInfo(gestureLayer).IsName("HornCall") && body.GetLayerWeight(gestureLayer) > 0.5f,
                Jitter + 0.4f, "옆의 복제의 몸이 호령 동작을 한다");
            yield return WaitUntil(() => clientKit.View.IsHornCallOnSelf, definition.HornCallWindUp + MaxRoundTrip, "효과");
            yield return AssertSettledTogether();
            Assert.That(motor.SpeedMultiplier, Is.EqualTo(one * one).Within(1e-4f));
            Assert.That(clientKit.View.IsHornCallOnSelf, Is.True);
            Assert.That(animation.HornCallCount, Is.EqualTo(gestures + 1), "옆의 복제가 호령 동작을 한 번 한다");

            yield return WaitSeconds(definition.HornCall.Duration);
            yield return AssertSettledTogether();
            Assert.That(motor.SpeedMultiplier, Is.EqualTo(1f).Within(1e-4f));
        }

        [UnityTest]
        public IEnumerator Frenzy_FiresFasterWithoutAmmo_OnMyPcAndTheServer()
        {
            yield return Open();
            var mouse = InputSystem.AddDevice<Mouse>();
            FillGauge();
            yield return WaitSeconds(MaxRoundTrip);
            Assert.That(MatchViews.LocalAbilities.Get(AbilitySlot.Ultimate).CanUse, Is.True);
            yield return Tap(Key.Q);
            Assert.That(clientKit.View.IsFrenzyActive, Is.True, "바로 시작한다");
            Assert.That(MatchViews.LocalAbilities.GaugeCurrent, Is.Zero);
            var weapon = client.GetComponent<PlayerWeapon>();
            var rejected = 0;
            server.GetComponent<PlayerWeapon>().Judged += verdict => rejected += verdict.IsRejected ? 1 : 0;
            var ammo = weapon.Attack.Ammo;
            var before = weapon.View.ShotCount;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return WaitSeconds(3f);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            var shots = weapon.View.ShotCount - before;
            Assert.That(shots, Is.EqualTo(3f / weapon.Attack.Definition.FireInterval * definition.FrenzyFireRateMultiplier).Within(2f));
            yield return AssertSettledTogether();
            Assert.That(weapon.Attack.Ammo, Is.EqualTo(ammo));
            Assert.That(server.GetComponent<PlayerWeapon>().Attack.Ammo, Is.EqualTo(ammo));
            Assert.That(rejected, Is.Zero);

            yield return WaitSeconds(definition.Frenzy.Duration);
            yield return AssertSettledTogether();
            Assert.That(weapon.Attack.AmmoFreeCount, Is.Zero);
        }

        // 폭주의 시작과 끝에 걸쳐 계속 쏴도 내 탄 수가 서버 값에 끌려 되돌아가지 않는다.
        [UnityTest]
        public IEnumerator Frenzy_WhileFiring_AmmoDoesNotJump()
        {
            Delay = 0.15f;
            Jitter = 0f;
            yield return Open();
            var mouse = InputSystem.AddDevice<Mouse>();
            FillGauge();
            yield return WaitSeconds(MaxRoundTrip);
            var attack = client.GetComponent<PlayerWeapon>().Attack;
            var rejected = 0;
            server.GetComponent<PlayerWeapon>().Judged += verdict => rejected += verdict.IsRejected ? 1 : 0;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return WaitSeconds(0.5f);
            yield return Tap(Key.Q);
            var last = attack.Ammo;
            var up = 0;
            var worstDrop = 0;
            for (var i = 0; i < FramesFor(definition.Frenzy.Duration + 1f); i++)
            {
                yield return null;
                up += attack.Ammo > last ? 1 : 0;
                worstDrop = Mathf.Max(worstDrop, last - attack.Ammo);
                last = attack.Ammo;
            }

            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return WaitSeconds(MaxRoundTrip + 0.5f);
            TestContext.WriteLine("up=" + up + " worstDrop=" + worstDrop + " rejected=" + rejected + " ammo=" + attack.Ammo + "/" +
                                  server.GetComponent<PlayerWeapon>().Attack.Ammo);
            Assert.That(up, Is.LessThanOrEqualTo(1));
            Assert.That(worstDrop, Is.LessThanOrEqualTo(2));
            Assert.That(rejected, Is.Zero);
            Assert.That(attack.Ammo, Is.EqualTo(server.GetComponent<PlayerWeapon>().Attack.Ammo));
        }

        // ---- 넉백과 재접속 ----

        [UnityTest]
        public IEnumerator Knockback_OnTheServer_MovesMyPc_AndComesBackAsPosition()
        {
            yield return Open();
            var start = client.transform.position;
            Assert.That(Knockback.Apply(server.PlayerUnit, Vector3.right * 3f, 0.2f), Is.True);
            yield return WaitSeconds(Delay * 0.5f);
            Assert.That(TestStage.Flat(server.transform.position - start), Is.LessThan(0.01f), "서버는 직접 밀지 않는다");
            yield return WaitSeconds(0.6f);
            Assert.That(client.transform.position.x - start.x, Is.EqualTo(3f).Within(0.05f));
            yield return AssertSettledTogether();
        }

        [UnityTest]
        public IEnumerator Reconnect_InTheMiddleOfAHornCall_DoesNotReplayTheStart()
        {
            yield return Open();
            yield return Tap(Key.E);
            yield return WaitUntil(() => server.Kit.IsHornCallActive, 2f, "호령");
            Disconnect(destroyClient: true);
            yield return WaitSeconds(1f);
            Assert.That(server.Kit.IsHornCallActive, Is.True, "끊겨도 이어진다");

            client = NewClient();
            client.transform.position = server.transform.position;
            var link = new NetworkLoopback(client, server, Delay, Jitter) { SyncPosition = true };
            for (var i = 0; i < FramesFor(1f); i++)
            {
                link.Tick(Time.deltaTime);
                yield return null;
            }

            Assert.That(clientKit.View.IsHornCallActive, Is.True);
            Assert.That(client.GetComponent<CharacterAnimationDriver>().HornCallCount, Is.Zero);
            Assert.That(client.GetComponent<UnitMotorDriver>().SpeedMultiplier, Is.EqualTo(server.Kit.Hero.MoveSpeedMultiplier));
            Assert.That(MatchViews.LocalAbilities.Get(AbilitySlot.Skill2).IsActive, Is.True);

            // 돌아온 PC에서 다시 쓸 수 있다.
            var start = client.transform.position;
            yield return Tap(Key.LeftShift);
            for (var i = 0; i < FramesFor(1.5f); i++)
            {
                link.Tick(Time.deltaTime);
                yield return null;
            }

            Assert.That(client.transform.position.z - start.z,
                Is.EqualTo(definition.ChargeSpeed * definition.Charge.Duration).Within(0.1f));
            link.Dispose();
        }

        // ---- 혼자 하는 판 ----

        // 시전하는 동안만 막고 돌진과 폭주는 막지 않는다(#321).
        [UnityTest]
        public IEnumerator Alone_HornCall_BlocksFireWhileCasting_ThenKeepsFiring()
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            IgnoreCursor(Ember);
            yield return null;
            var kit = Ember.GetComponent<EmberKitDriver>();
            var shots = RecordShots(Ember);
            HoldFire();
            yield return WaitSeconds(0.5f);
            Assert.That(shots.Count, Is.GreaterThan(0));

            HoldKeys(Key.E);
            yield return AssertNoShotsWhileCasting(kit, shots);
            yield return WaitSeconds(0.3f);
            Assert.That(shots.Count, Is.GreaterThan(0), "다시 누르지 않아도 이어서 쏜다");
            ReleaseAllKeys();

            Ember.Kit.Hero.Gauge.Charge(new DamageInfo(100000, DamageKind.NormalAttack, Ember.PlayerUnit));
            yield return Tap(Key.Q);
            yield return Tap(Key.LeftShift);
            Assert.That((kit.View.IsCharging, kit.View.IsFrenzyActive), Is.EqualTo((true, true)));
            shots.Clear();
            yield return WaitSeconds(0.2f);
            Assert.That(Ember.Kit.IsCharging, Is.True);
            Assert.That(shots.Count, Is.GreaterThan(0));
        }

        // 빈 탄창으로 누르고 있어도 시전하는 동안에는 자동 재장전을 시작하지 않는다. 손으로 하는 재장전은 된다(#321).
        [UnityTest]
        public IEnumerator Alone_HornCall_WithAnEmptyMagazine_ReloadsByHandOrAfterCasting([Values] bool byHand)
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            IgnoreCursor(Ember);
            yield return null;
            var attack = Ember.Kit.Hero.Attack;
            while (attack.Ammo > 0)
            {
                attack.Tick(1f);
                Assert.That(attack.TryFire(), Is.True);
            }

            HoldFire();
            HoldKeys(Key.E);
            yield return WaitFrames(5);
            Assert.That(Ember.Kit.IsHornCallCasting, Is.True);
            Assert.That(attack.IsReloading, Is.False, "자동 재장전도 시작하지 않는다");
            if (byHand)
            {
                yield return Tap(Key.R);
                Assert.That(Ember.Kit.IsHornCallCasting && attack.IsReloading, Is.True, "수동 재장전은 된다");
                yield break;
            }

            yield return WaitUntil(() => !Ember.Kit.IsHornCallCasting, 1f, "시전이 끝난다");
            Assert.That(attack.IsReloading, Is.True, "끝나면 자동 재장전을 시작한다");
        }

        // 효과는 코어의 시간이 걸지만, 화면에서 팔이 내려오는 순간(1인칭 클립의 이벤트 시각)과 두 프레임 넘게 다르지 않다.
        [UnityTest]
        public IEnumerator Alone_HornCallTakesEffect_WhenTheArmComesDown()
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var arms = Ember.GetComponent<FirstPersonAnimationDriver>();
            var layer = arms.Animator.GetLayerIndex(arms.HornCallLayer);
            var windUp = Ember.Kit.Definition.HornCallWindUp;
            Assert.That(Ember.GetComponent<EmberKitDriver>().UseSkill2(), Is.True, "혼자면 그 자리에서 바로 쓴다");
            Assert.That(Ember.Kit.IsHornCallCasting, Is.True);
            var effect = -1;
            var strike = -1;
            for (var i = 0; i < FramesFor(1.2f); i++)
            {
                yield return null;
                var state = arms.Animator.GetCurrentAnimatorStateInfo(layer);
                if (effect < 0 && Ember.Kit.IsHornCallActive)
                {
                    effect = i;
                }

                if (strike < 0 && state.IsName("HornCall") && state.normalizedTime * state.length >= windUp - 1e-3f)
                {
                    strike = i;
                }
            }

            TestContext.WriteLine("effect frame " + effect + " strike frame " + strike);
            Assert.That(effect, Is.GreaterThan(0));
            Assert.That(strike, Is.GreaterThan(0));
            Assert.That(effect, Is.EqualTo(strike).Within(2));
        }
    }
}
