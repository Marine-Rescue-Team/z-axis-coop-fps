using System.Collections;
using System.Collections.Generic;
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
    /// 돌진이 끌고 가는 적이 내 화면에서 어떻게 보이는지(#195). 적의 위치 전송(EnemySync)은 통로에 없으므로, 서버의 적마다 그 위치와 상태를 늦게 따라가는
    /// 복제 적(EnemyEcho)을 겹쳐 놓고 그것을 본다. 둘은 서로와 상대 쪽 엠버에 부딪히지 않는다.
    /// </summary>
    public partial class NetworkSkillPlayTests
    {
        private EnemyEcho Echo(Vector3 position, int health = 1000)
        {
            var link = TestStage.Enemy(runner, position, health);
            var echo = new GameObject("Echo").AddComponent<EnemyEcho>();
            echo.Open(link, Delay + Jitter);
            foreach (var other in Object.FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
            {
                var mine = other.gameObject == client.gameObject || other.GetComponent<EnemyEcho>() != null;
                var realBody = link.GetComponent<CharacterController>();
                if (mine)
                {
                    Physics.IgnoreCollision(other, realBody);
                }
                else if (other.gameObject != echo.gameObject)
                {
                    Physics.IgnoreCollision(other, echo.GetComponent<CharacterController>());
                }
            }

            var loopback = (NetworkLoopback)Field(extras, "loopbackLink").GetValue(extras);
            loopback.ToClientTarget = target =>
            {
                foreach (var other in Object.FindObjectsByType<EnemyEcho>(FindObjectsSortMode.None))
                {
                    if (target != null && other.Real == target.GetComponent<UnitLink>())
                    {
                        return other.Link;
                    }
                }

                return target;
            };
            return echo;
        }

        // 닿은 때부터 앞에 붙어 가고, 끝나면 앞으로 날아가고, 되돌아오지 않고 서버의 자리에 이어진다.
        [UnityTest]
        public IEnumerator Carried_StaysInFrontOnMyScreen_ThenJoinsTheServer(
            [Values(0.04f, 0.15f)] float delay, [Values(0f, 0.05f)] float jitter, [Values(60f, 20f)] float frameRate)
        {
            Delay = delay;
            Jitter = jitter;
            yield return Open();
            var echoes = new[] { Echo(new Vector3(0f, 0f, 2.5f)), Echo(new Vector3(0.5f, 0f, 5f)) };
            yield return WaitSeconds(1f);
            SetFrameRate(frameRate);
            yield return null;
            var pushed = 0;
            clientKit.View.ChargePushed += _ => pushed++;

            yield return Tap(Key.LeftShift);
            var behind = float.PositiveInfinity;
            var back = 0f;
            var step = 0f;
            var last = new[] { echoes[0].transform.position, echoes[1].transform.position };
            var landed = new float[2];
            for (var i = 0; i < FramesFor(2.5f); i++)
            {
                for (var k = 0; k < 2; k++)
                {
                    var position = echoes[k].transform.position;
                    behind = Mathf.Min(behind, position.z - client.transform.position.z);
                    back = Mathf.Max(back, last[k].z - position.z);
                    step = Mathf.Max(step, TestStage.Flat(position - last[k]) / Time.captureDeltaTime);
                    last[k] = position;
                    if (i == FramesFor(0.75f))
                    {
                        landed[k] = position.z;
                    }
                }

                yield return null;
            }

            TestContext.WriteLine("CARRY behind=" + behind + " back=" + back + " speed=" + step + " landed=" + landed[0] + "," + landed[1] +
                                  " end=" + last[0] + last[1] + " " + Info());
            Assert.That(behind, Is.GreaterThan(0.5f), "늘 내 앞에 있다");
            Assert.That(back, Is.LessThan(0.05f), "뒤로 가지 않는다");
            Assert.That(step, Is.LessThan(40f), "튀지 않는다");
            Assert.That(pushed, Is.EqualTo(2));
            for (var k = 0; k < 2; k++)
            {
                Assert.That(landed[k], Is.EqualTo(last[k].z).Within(0.4f), "내 화면에서 내린 자리가 서버의 자리다");
                AssertFollowing(echoes[k]);
            }
        }

        [UnityTest]
        public IEnumerator Carried_WhenRejected_ComesBack()
        {
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            server.GetComponent<EmberKitDriver>().UseSkill1(Vector3.back);
            server.Kit.EndRemoteCharge();
            yield return Tap(Key.LeftShift);
            yield return WaitSeconds(0.1f);
            Assert.That(echo.transform.position.z, Is.GreaterThan(3f));
            yield return WaitSeconds(MaxRoundTrip + 0.7f);
            Assert.That(echo.transform.position.z, Is.EqualTo(2.5f).Within(0.01f));
            AssertFollowing(echo);
        }

        // 서버의 적은 내 화면의 자리에 없었다. 끌고 간 것으로 보였어도 서버의 자리로 돌아온다.
        [UnityTest]
        public IEnumerator Carried_WhenTheServerDidNotTouch_ComesBack()
        {
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            echo.Real.transform.position = new Vector3(6f, 0f, 2.5f);
            Physics.SyncTransforms();
            yield return Tap(Key.LeftShift);
            yield return WaitSeconds(0.2f);
            Assert.That(echo.transform.position.z, Is.GreaterThan(3f));
            yield return WaitSeconds(MaxRoundTrip + 1.5f);
            Assert.That(echo.transform.position.x, Is.EqualTo(6f).Within(0.01f));
            AssertFollowing(echo);
        }

        // 돌진이 끝나기를 기다리지 않는다. 닿은 알림이 올 때가 지나면 바로 놓는다.
        [UnityTest]
        public IEnumerator Carried_WhenTheServerDidNotTouch_IsLetGoAtOnce()
        {
            Delay = 0.04f;
            Jitter = 0f;
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            echo.Real.transform.position = new Vector3(6f, 0f, 2.5f);
            Physics.SyncTransforms();
            yield return Tap(Key.LeftShift);
            var motor = echo.GetComponent<UnitMotorDriver>();
            yield return WaitUntil(() => motor.enabled, 0.2f, "내 화면에서는 닿는다");
            yield return WaitUntil(() => !motor.enabled, 0.35f, "바로 놓는다");
            Assert.That(clientKit.View.IsCharging, Is.True);
            yield return WaitSeconds(1.5f);
            AssertFollowing(echo);
        }

        // 옆으로 빠져나가는 적. 늦게 보이는 자리로는 닿지만 서버에서는 이미 벗어났다.
        [UnityTest]
        public IEnumerator Carried_NotAnEnemyWalkingOutOfTheWay([Values(0.04f, 0.125f)] float delay)
        {
            const float speed = 2.5f;
            Delay = delay;
            Jitter = 0f;
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            var real = echo.Real.transform;
            real.GetComponent<UnitMotorDriver>().enabled = false;
            var touch = Time.time + 1f;
            var used = false;
            while (Time.time < touch + 1f)
            {
                // 내 화면에서는 닿을 때 옆으로 1.35m(닿는 반경 1.5m)에 있다.
                real.position = new Vector3(1.35f + speed * (Time.time - touch + delay + 0.1f), 0f, 2.5f);
                if (!used && Time.time >= touch - 0.1f)
                {
                    used = clientKit.UseSkill1(Vector3.forward);
                    Assert.That(used, Is.True);
                }

                yield return null;
                Assert.That(echo.GetComponent<UnitMotorDriver>().enabled, Is.False);
            }

            Assert.That(echo.Real.Unit.CurrentHealth, Is.EqualTo(echo.Real.Unit.MaxHealth), "서버에서는 닿지 않았다");
        }

        // 판이 끝나면 서버의 돌진은 끝나지 않는다. 그래도 서버의 자리로 돌아온다.
        [UnityTest]
        public IEnumerator Carried_WhenTheMatchIsLost_ComesBack()
        {
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => echo.Real.Unit.IsHeld, 1f, "서버도 끈다");
            runner.Current.Base.TakeDamage(new DamageInfo(100000000, DamageKind.NormalAttack));
            yield return WaitSeconds(MaxRoundTrip + 1.5f);
            Assert.That(server.Kit.IsCharging, Is.True);
            AssertFollowing(echo);
        }

        [UnityTest]
        public IEnumerator Carried_WhenIAmDowned_IsLeftToTheServer()
        {
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => echo.Real.Unit.IsHeld, 1f, "서버도 끈다");
            server.PlayerUnit.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack));
            yield return WaitSeconds(MaxRoundTrip + 1.5f);
            Assert.That(client.PlayerUnit.State, Is.EqualTo(UnitLifeState.Downed));
            AssertFollowing(echo);
        }

        // 끌던 적이 사라지고 같은 오브젝트가 바로 다른 적으로 나온다.
        [UnityTest]
        public IEnumerator Carried_WhenTheBodyBecomesAnotherEnemy_LeavesNothing()
        {
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            yield return Tap(Key.LeftShift);
            yield return WaitSeconds(0.15f);
            Assert.That(echo.Link.Unit.IsHeld, Is.True);
            echo.Reuse(new Vector3(8f, 0f, 9f));
            for (var i = 0; i < FramesFor(1.5f); i++)
            {
                yield return null;
                Assert.That(echo.transform.position, Is.EqualTo(new Vector3(8f, 0f, 9f)));
            }

            AssertFollowing(echo);
        }

        [UnityTest]
        public IEnumerator Carried_IntoAWall_StaysThere()
        {
            Delay = 0.15f;
            Jitter = 0f;
            yield return Open();
            TestStage.Block("Wall", -5f, 5f, 6f, 6.5f, 3f);
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            yield return Tap(Key.LeftShift);
            var most = 0f;
            var back = 0f;
            var last = 0f;
            for (var i = 0; i < FramesFor(2f); i++)
            {
                var z = echo.transform.position.z;
                most = Mathf.Max(most, z);
                back = Mathf.Max(back, last - z);
                last = z;
                yield return null;
            }

            TestContext.WriteLine("CARRY wall most=" + most + " back=" + back + " end=" + last);
            Assert.That(most, Is.InRange(5.3f, 5.7f));
            Assert.That(back, Is.LessThan(0.1f));
            AssertFollowing(echo);
        }

        [UnityTest]
        public IEnumerator Carried_WhenKilledByAnother_IsLeftToTheServer()
        {
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => echo.Real.Unit.IsHeld, 1f, "서버도 끈다");
            echo.Real.Unit.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack));
            yield return WaitUntil(() => echo.Link.Unit.State != UnitLifeState.Alive, 1f, "내 PC도 안다");
            Assert.That(echo.GetComponent<UnitMotorDriver>().enabled, Is.False);
            yield return WaitSeconds(1f);
            AssertFollowing(echo);
        }

        // 밀리지 않는 적(보스)은 끌고 가지 않는다. 받은 자리에 그대로 있다.
        [UnityTest]
        public IEnumerator Carried_NotAnEnemyImmuneToPush()
        {
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            var from = echo.Link.Unit;
            echo.Link.Unbind();
            echo.Link.Bind(Unit.CreateReplica(new UnitDefinition(from.MaxHealth, true, false, 0f,
                RevivePointRule.DownedPosition, 1f, immuneToPush: true), Team.Enemy, from.Position,
                from.CaptureSnapshot()));
            yield return WaitSeconds(1f);
            yield return Tap(Key.LeftShift);
            for (var i = 0; i < FramesFor(1f); i++)
            {
                Assert.That(echo.GetComponent<UnitMotorDriver>().enabled, Is.False);
                Assert.That(echo.Link.Unit.IsHeld, Is.False);
                yield return null;
            }
        }

        // 상자를 부수는 것은 서버다. 내 화면의 적은 상자를 지나 계속 끌려간다.
        [UnityTest]
        public IEnumerator Carried_PassesACrate_WithoutBreakingIt()
        {
            Delay = 0.15f;
            Jitter = 0f;
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f));
            yield return WaitSeconds(1f);
            var crate = TestStage.Box("Crate", new Vector3(0f, 1f, 5f), new Vector3(2f, 2f, 1f)).AddComponent<DestructibleLink>();
            crate.ResetNew();
            Physics.SyncTransforms();
            yield return Tap(Key.LeftShift);
            yield return WaitUntil(() => echo.transform.position.z > 5f, Delay * 2f, "상자를 지난다");
            Assert.That(crate.Destructible.IsBroken, Is.False);
            var behind = float.PositiveInfinity;
            for (var i = 0; i < FramesFor(2f); i++)
            {
                behind = Mathf.Min(behind, echo.transform.position.z - client.transform.position.z);
                yield return null;
            }

            Assert.That(behind, Is.GreaterThan(0.5f));
            Assert.That(crate.Destructible.IsBroken, Is.True);
            AssertFollowing(echo);
        }

        // 이 피해로 쓰러질 적은 서버에서 그 자리에 쓰러지므로 끌고 가지 않는다.
        [UnityTest]
        public IEnumerator Carried_NotAnEnemyThatDiesFromTheHit()
        {
            yield return Open();
            var echo = Echo(new Vector3(0f, 0f, 2.5f), definition.ChargeDamage);
            yield return WaitSeconds(1f);
            yield return Tap(Key.LeftShift);
            for (var i = 0; i < FramesFor(1.5f); i++)
            {
                Assert.That(echo.transform.position.z, Is.EqualTo(2.5f).Within(0.01f));
                yield return null;
            }

            Assert.That(echo.Link.Unit.State, Is.EqualTo(UnitLifeState.Downed));
        }

        private static void AssertFollowing(EnemyEcho echo)
        {
            Assert.That(echo.transform.position, Is.EqualTo(echo.Received).Using(Vector3Within(0.001f)));
            Assert.That(echo.Link.Unit.IsHeld, Is.False);
            Assert.That(echo.GetComponent<UnitMotorDriver>().enabled, Is.False);
        }

        private static IEqualityComparer<Vector3> Vector3Within(float distance)
        {
            return new UnityEngine.TestTools.Utils.Vector3EqualityComparer(distance);
        }
    }

    /// <summary>
    /// 서버의 적을 늦게 따라가는 복제 적. EnemySync가 하듯 Update에서 받은 자리로 옮긴다. 상태는 delay초 뒤에 바로, 위치는 이어 그리느라 더 늦게 온다.
    /// </summary>
    public sealed class EnemyEcho : MonoBehaviour
    {
        private const int IgnoreRaycastLayer = 2;

        // 위치를 이어 그리느라 더 늦는 시간, 초.
        private const float FollowDelay = 0.1f;

        private readonly Queue<(float At, Vector3 Position)> moves = new Queue<(float, Vector3)>();
        private readonly Queue<(float At, UnitSnapshot State)> states = new Queue<(float, UnitSnapshot)>();
        private float delay;

        public UnitLink Real { get; private set; }

        public UnitLink Link { get; private set; }

        /// <summary>지금 받은 자리.</summary>
        public Vector3 Received { get; private set; }

        public void Open(UnitLink real, float seconds)
        {
            Real = real;
            delay = seconds;
            transform.position = Received = real.transform.position;
            var source = real.GetComponent<CharacterController>();
            var body = gameObject.AddComponent<CharacterController>();
            body.radius = source.radius;
            body.height = 1.8f;
            body.center = new Vector3(0f, 0.9f, 0f);
            body.stepOffset = source.stepOffset;
            body.skinWidth = source.skinWidth;
            gameObject.AddComponent<UnitMotorDriver>().enabled = false;
            Link = gameObject.AddComponent<UnitLink>();
            Link.Bind(Unit.CreateReplica(real.Unit.Definition, Team.Enemy, real.Unit.Position, real.Unit.CaptureSnapshot()));

            // 이어 닿기와 앞 살핌이 겹쳐 선 상대 쪽 적을 잡지 않게 한다.
            gameObject.layer = real.gameObject.layer = IgnoreRaycastLayer;
        }

        /// <summary>적을 치우고 같은 오브젝트로 다른 적을 낸다. EnemyReplicas의 Remove와 Spawn 순서다.</summary>
        public void Reuse(Vector3 position)
        {
            var old = Link.Unit;
            var motor = GetComponent<UnitMotorDriver>();
            Link.Unbind();
            old.Remove();
            motor.enabled = true;
            gameObject.SetActive(false);
            motor.ResetMotion();
            transform.position = position;
            gameObject.SetActive(true);
            motor.enabled = false;
            Link.Bind(Unit.CreateReplica(old.Definition, Team.Enemy, new System.Numerics.Vector3(position.x, position.y, position.z),
                new UnitSnapshot(100, 100, UnitLifeState.Alive)));
            Real = null;
            moves.Clear();
            states.Clear();
            Received = position;
        }

        private void Update()
        {
            while (states.Count > 0 && states.Peek().At <= Time.time - delay)
            {
                Link.ApplySnapshot(states.Dequeue().State);
            }

            while (moves.Count > 0 && moves.Peek().At <= Time.time - delay - FollowDelay)
            {
                Received = moves.Dequeue().Position;
            }

            transform.position = Received;
        }

        private void LateUpdate()
        {
            if (Real != null)
            {
                states.Enqueue((Time.time, Real.Unit.CaptureSnapshot()));
                moves.Enqueue((Time.time, Real.transform.position));
            }
        }
    }
}
