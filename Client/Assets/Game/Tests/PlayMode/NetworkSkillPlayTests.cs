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
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 스킬 요청과 상태 복제(#195)를 지연과 지터가 있는 통로로 확인한다. 개발용 ExtraEmbers의 loopback과 showReplicas로 연다:
    /// 내 PC(client, 복제), 서버의 진짜 엠버(server, 위치도 늦게 따라온다), 남의 PC에서 보는 내 엠버(watcher, 옆자리의 복제).
    /// 적과 상자는 서버의 것 하나를 함께 본다.
    /// </summary>
    public class NetworkSkillPlayTests : PlayTestFixture
    {
        private const float Delay = 0.1f;
        private const float Jitter = 0.1f;
        private const float MaxRoundTrip = (Delay + Jitter) * 2f + 0.1f;

        private MatchRunner runner;
        private ExtraEmbers extras;
        private EmberPlayer client;
        private EmberPlayer server;
        private EmberPlayer watcher;
        private EmberKitDriver clientKit;
        private EmberKitDefinition definition;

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
            // 배치 실행에서는 커서가 잠기지 않을 수 있어, 커서와 상관없이 쓰게 한다.
            Field(ember.GetComponent<PlayerWeapon>(), "look").SetValue(ember.GetComponent<PlayerWeapon>(), null);
            Field(ember.GetComponent<PlayerSkillInput>(), "look").SetValue(ember.GetComponent<PlayerSkillInput>(), null);
            clientKit = ember.GetComponent<EmberKitDriver>();
            return ember;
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
        public IEnumerator Charge_StartsAfterTheServerAllows_MovesTheFullDistance_AndEveryoneSeesIt()
        {
            yield return Open();
            var start = client.transform.position;
            var watcherView = watcher.GetComponent<EmberKitDriver>().View;
            yield return Tap(Key.LeftShift);
            var startedAfter = -1f;
            var watcherCharged = false;
            var watcherMovedBeforeCharging = 0f;
            var watcherStart = watcher.transform.position;
            for (var i = 0; i < FramesFor(1.5f); i++)
            {
                if (startedAfter < 0f && clientKit.View.IsCharging)
                {
                    startedAfter = i * Time.captureDeltaTime;
                    Assert.That(TestStage.Flat(client.transform.position - start), Is.LessThan(0.5f), "허락받기 전에는 움직이지 않는다");
                    Assert.That(MatchViews.LocalAbilities.Get(AbilitySlot.Skill1).IsActive, Is.True);
                }

                if (!watcherCharged)
                {
                    watcherMovedBeforeCharging = TestStage.Flat(watcher.transform.position - watcherStart);
                    watcherCharged = watcherView.IsCharging;
                }

                yield return null;
            }

            var moved = client.transform.position - start;
            var distance = definition.ChargeSpeed * definition.Charge.Duration;
            TestContext.WriteLine("started after " + startedAfter + " moved " + moved.ToString("F2"));
            Assert.That(startedAfter, Is.GreaterThanOrEqualTo(Delay * 2f - 0.05f).And.LessThan(MaxRoundTrip));
            Assert.That(moved.z, Is.EqualTo(distance).Within(0.1f));
            Assert.That(watcherCharged, Is.True);
            Assert.That(watcherMovedBeforeCharging, Is.LessThan(2.5f), "남의 화면에서 동작과 이동이 함께 시작한다");
            Assert.That(watcherView.IsCharging, Is.False);
            yield return AssertSettledTogether();

            // 대기 중에는 거절되고 아무 일도 일어나지 않는다.
            yield return Tap(Key.LeftShift);
            yield return WaitSeconds(MaxRoundTrip + 0.5f);
            Assert.That(server.Kit.ChargeCount, Is.EqualTo(1));
            Assert.That(client.transform.position.z, Is.EqualTo(start.z + distance).Within(0.1f));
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
            Assert.That(server.GetComponent<EmberKitDriver>().UseSkill1(Vector3.forward), Is.True);
            client.ApplySkills(server.CaptureSkills());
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
        public IEnumerator Charge_WithACrateAndAnEnemy_EndsLikeAlone([Values(5.2f, 1.6f)] float enemyZ, [Values(60f, 15f)] float frameRate)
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

        private static void AssertFinite(System.Numerics.Vector3 step)
        {
            Assert.That(float.IsNaN(step.LengthSquared()) || float.IsInfinity(step.LengthSquared()), Is.False, "ChargeStep=" + step);
        }

        [UnityTest]
        public IEnumerator Charge_BreaksCratesOnTheServer_AndPassesThem()
        {
            yield return Open();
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
        public IEnumerator Charge_IntoAWall_StopsThere_AndEveryoneSeesTheHitOnce()
        {
            const float wallZ = 4f;
            yield return Open();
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
        public IEnumerator Disconnect_DuringACharge_TheServerFinishesIt([Values(true, false)] bool beforeItBegan)
        {
            yield return Open();
            var enemy = TestStage.Enemy(runner, new Vector3(0f, 0f, 2.5f));
            yield return Settle(enemy.transform, enemy.GetComponent<UnitMotorDriver>());
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => beforeItBegan ? server.Kit.IsCharging : enemy.Unit.IsHeld, 1f, "돌진 중");
            Assert.That(server.Kit.IsChargeBegun, Is.EqualTo(!beforeItBegan));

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
            yield return WaitUntil(() => clientKit.View.IsHornCallActive, definition.HornCallWindUp + Jitter + 0.1f, "효과");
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
            yield return WaitUntil(() => clientKit.View.IsFrenzyActive, MaxRoundTrip, "폭주");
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
