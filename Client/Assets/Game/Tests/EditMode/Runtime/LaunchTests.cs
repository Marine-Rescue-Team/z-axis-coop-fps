using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 띄워서 밀어내기(#159, Launch). 바닥 위의 유닛을 실제 컨트롤러로 돌린다.
    /// 프레임마다 Unity 순서대로 돌린다(Knockback → 이동 → 위치를 Unit에 옮김).
    /// </summary>
    public class LaunchTests
    {
        private sealed class Body
        {
            public Unit Unit;
            public GameObject Object;
            public UnitMotorDriver Motor;
            public UnitLink Link;
            public Vector3 Position => Object.transform.position;
        }

        private static readonly LaunchArc Arc = new LaunchArc(2.5f, 0.5f, 0.3f);

        private FeedbackTestObjects objects;
        private UnitRegistry registry;
        private readonly List<Body> bodies = new List<Body>();

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
            bodies.Clear();
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var body in bodies)
            {
                body.Link.Unbind();
            }

            objects.DestroyAll();
        }

        // 평지: 설정한 거리·높이·시간이 프레임 길이와 상관없이 그대로 나온다. 뜬 동안 붙잡혀 있고 착지하면 풀린다.
        [TestCase(60)]
        [TestCase(30)]
        [TestCase(20)]
        public void Flat_GoesSetDistanceHeightAndTime_HeldUntilLanding(int fps)
        {
            var body = Spawn(Vector3.zero);
            var start = body.Position;
            var dt = 1f / fps;

            Assert.That(Launch.Apply(body.Unit, Vector3.forward * 7f, Arc), Is.True);
            Assert.That(body.Unit.IsHeld, Is.True);

            var maxHeight = 0f;
            var landedAt = -1f;
            var steps = Mathf.CeilToInt(1f / dt);
            for (var i = 1; i <= steps; i++)
            {
                RunFrame(dt);
                var time = i * dt;
                var height = body.Position.y - start.y;
                maxHeight = Mathf.Max(maxHeight, height);
                if (time < Arc.Duration - dt * 1.01f)
                {
                    Assert.That(body.Unit.IsHeld, Is.True, "t=" + time);
                    Assert.That(height, Is.EqualTo(Arc.HeightAt(time)).Within(0.02f), "t=" + time);
                    Assert.That(body.Position.z - start.z, Is.EqualTo(Arc.HorizontalSpeed * time).Within(0.02f), "t=" + time);
                }

                if (landedAt < 0f && !body.Motor.IsLaunched)
                {
                    landedAt = time;
                }
            }

            var info = fps + "fps maxHeight=" + maxHeight + " landedAt=" + landedAt + " end=" + body.Position;
            TestContext.WriteLine(info);
            Assert.That(maxHeight, Is.EqualTo(Arc.Height).Within(0.03f), info);
            Assert.That(landedAt, Is.InRange(Arc.Duration - 1e-3f, Arc.Duration + dt * 1.01f), info);
            Assert.That(body.Position.z - start.z, Is.EqualTo(Arc.Distance).Within(0.02f), info);
            Assert.That(body.Position.x, Is.EqualTo(start.x).Within(0.01f), info);
            Assert.That(body.Position.y, Is.EqualTo(start.y).Within(0.02f), info);
            Assert.That(body.Unit.IsHeld, Is.False, info);
            Assert.That(body.Unit.EffectCount, Is.EqualTo(0), info);
            Assert.That(body.Motor.IsGrounded, Is.True, info);
        }

        // 높이가 0이면(또는 시간이 0이면) 지금까지의 수평 밀림과 같다: 뜨지 않고 붙잡지도 않는다.
        [TestCase(0f, 0.3f)]
        [TestCase(0.5f, 0f)]
        public void NoLift_IsPlainHorizontalPush(float height, float duration)
        {
            var body = Spawn(Vector3.zero);
            var start = body.Position;

            Assert.That(Launch.Apply(body.Unit, Vector3.right, new LaunchArc(2f, height, duration)), Is.True);
            Assert.That(body.Unit.IsHeld, Is.False);
            Assert.That(body.Motor.IsLaunched, Is.False);

            var maxHeight = 0f;
            for (var i = 0; i < 30; i++)
            {
                RunFrame(1f / 60f);
                maxHeight = Mathf.Max(maxHeight, body.Position.y - start.y);
            }

            Assert.That(maxHeight, Is.LessThan(0.01f));
            Assert.That(body.Position.x - start.x, Is.EqualTo(2f).Within(0.02f));
        }

        // 날아가다 벽에 막히면 한 번 알리고, 수평 이동이 멈춰 그 자리에 떨어진다. 벽은 넘지 않는다.
        [TestCase(60, 0.5f)]
        [TestCase(20, 0.5f)]
        [TestCase(60, 0.05f)]
        [TestCase(20, 0.05f)]
        public void Wall_BlocksOnce_DropsInPlace(int fps, float thickness)
        {
            var body = Spawn(Vector3.zero);
            CreateBox("Wall", new Vector3(0f, 1.5f, 1.5f + thickness * 0.5f), new Vector3(6f, 3f, thickness));
            Physics.SyncTransforms();
            var blocked = new List<Collider>();
            var dt = 1f / fps;

            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc, blocked.Add), Is.True);
            var maxZ = 0f;
            var maxHeight = 0f;
            for (var i = 0; i < Mathf.CeilToInt(1f / dt); i++)
            {
                RunFrame(dt);
                maxZ = Mathf.Max(maxZ, body.Position.z);
                maxHeight = Mathf.Max(maxHeight, body.Position.y);
            }

            var info = "end=" + body.Position + " maxZ=" + maxZ + " maxHeight=" + maxHeight;
            TestContext.WriteLine(info);
            Assert.That(blocked.Count, Is.EqualTo(1), info);
            Assert.That(blocked[0].name, Is.EqualTo("Wall"), info);
            Assert.That(maxZ, Is.LessThan(1.5f - 0.4f + 0.01f), info);
            Assert.That(body.Position.z, Is.GreaterThan(1.5f - 0.4f - 0.15f), info);
            Assert.That(maxHeight, Is.GreaterThan(0.3f), info);
            Assert.That(body.Position.y, Is.LessThan(0.15f), info);
            Assert.That(body.Motor.IsLaunched, Is.False, info);
            Assert.That(body.Unit.IsHeld, Is.False, info);
        }

        // 천장이 낮으면 머리가 닿아 일찍 내려온다. 남는 상태가 없다.
        [Test]
        public void LowCeiling_LandsEarly_NothingLeft()
        {
            var body = Spawn(Vector3.zero);
            CreateBox("Ceiling", new Vector3(0f, 2.5f, 0f), new Vector3(20f, 1f, 20f));
            Physics.SyncTransforms();

            Assert.That(Launch.Apply(body.Unit, Vector3.forward, new LaunchArc(2f, 1.5f, 0.5f)), Is.True);
            var maxY = 0f;
            for (var i = 0; i < 90; i++)
            {
                RunFrame(1f / 60f);
                maxY = Mathf.Max(maxY, body.Position.y);
            }

            // 캡슐 높이 1.8, 천장 아랫면 2.0.
            Assert.That(maxY, Is.LessThan(0.25f));
            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Unit.IsHeld, Is.False);
            Assert.That(body.Position.z, Is.EqualTo(2f).Within(0.05f));
            Assert.That(body.Position.y, Is.LessThan(0.15f));
        }

        // 낭떠러지 밖으로 날아가면 시간이 지나도 계속 떨어져 아래에 착지한다. 그때까지 붙잡혀 있다.
        [Test]
        public void OffLedge_KeepsFalling_LandsBelow()
        {
            CreateBox("Ledge", new Vector3(0f, 1.5f, -10f), new Vector3(4f, 3f, 20.8f));
            Physics.SyncTransforms();
            var body = Spawn(new Vector3(0f, 3f, 0f));
            Assert.That(body.Position.y, Is.GreaterThan(2.9f));

            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);
            RunFrames(1f / 60f, 24);
            Assert.That(body.Motor.IsLaunched, Is.True, "시간(0.3초)이 지나도 공중이면 띄움이 이어진다");
            Assert.That(body.Unit.IsHeld, Is.True);
            var velocityAfterArc = body.Motor.Velocity.y;

            // 시간이 지난 뒤에는 유닛의 중력(20)으로 떨어진다. 한 프레임에 20 ÷ 60 m/s씩.
            RunFrames(1f / 60f, 1);
            Assert.That(body.Motor.Velocity.y - velocityAfterArc, Is.EqualTo(-20f / 60f).Within(1e-3f));

            RunFrames(1f / 60f, 90);
            Assert.That(body.Position.y, Is.LessThan(0.15f));
            Assert.That(body.Position.z, Is.EqualTo(Arc.Distance).Within(0.05f));
            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Unit.IsHeld, Is.False);
        }

        // 턱 위로 날아가 올라앉아도 착지로 끝난다.
        [Test]
        public void OntoHigherStep_Lands()
        {
            var body = Spawn(Vector3.zero);
            CreateBox("Step", new Vector3(0f, 0.15f, 3f), new Vector3(4f, 0.3f, 3f));
            Physics.SyncTransforms();

            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);
            RunFrames(1f / 60f, 60);

            Assert.That(body.Position.y, Is.EqualTo(0.3f).Within(0.15f));
            Assert.That(body.Position.z, Is.EqualTo(Arc.Distance).Within(0.05f));
            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Unit.IsHeld, Is.False);
        }

        // 이미 공중인 유닛도, 띄워진 중에 다시 띄워도 붙잡힘이 겹쳐 남지 않는다.
        [Test]
        public void AlreadyAirborne_AndRelaunchedMidAir_OneHold_ReleasedOnLanding()
        {
            var body = Spawn(Vector3.zero);
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);
            RunFrames(1f / 60f, 6);
            Assert.That(body.Motor.IsGrounded, Is.False);

            Assert.That(Launch.Apply(body.Unit, Vector3.right, Arc), Is.True);
            Assert.That(body.Unit.IsHeld, Is.True);

            RunFrames(1f / 60f, 6);
            Assert.That(body.Unit.EffectCount, Is.EqualTo(1), "이전 띄움의 붙잡힘은 새 띄움이 시작할 때 풀린다");
            Assert.That(body.Unit.IsHeld, Is.True);
            RunFrames(1f / 60f, 90);

            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Unit.IsHeld, Is.False);
            Assert.That(body.Unit.EffectCount, Is.EqualTo(0));
            Assert.That(body.Position.y, Is.LessThan(0.15f));
            Assert.That(body.Position.x, Is.EqualTo(Arc.Distance).Within(0.05f));
        }

        // 수평 밀어내기의 첫 조각이 다음 프레임으로 밀려도(Knockback이 이번에 새로 붙은 경우) 세로 움직임은 그 조각과 함께 시작한다.
        // 그동안에도 붙잡혀 있다.
        [Test]
        public void VerticalStartsWithFirstHorizontalPiece()
        {
            var body = Spawn(Vector3.zero);
            var start = body.Position;
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);

            // Knockback이 돌지 않은 프레임.
            body.Motor.Step(1f / 60f);
            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Unit.IsHeld, Is.True);
            Assert.That(Vector3.Distance(body.Position, start), Is.LessThan(1e-3f));

            RunFrame(1f / 60f);
            Assert.That(body.Motor.IsLaunched, Is.True);
            Assert.That(body.Position.y - start.y, Is.EqualTo(Arc.HeightAt(1f / 60f)).Within(0.01f));
            Assert.That(body.Position.z - start.z, Is.EqualTo(Arc.HorizontalSpeed / 60f).Within(0.01f));
        }

        // 세로 움직임을 시작하기 전에 수평 밀어내기가 버려지면(연결 해제 등) 붙잡힘이 남지 않고 뜨지도 않는다.
        [Test]
        public void PushDiscardedBeforeStart_HoldReleased_NoLift()
        {
            var body = Spawn(Vector3.zero);
            var start = body.Position;
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);
            Assert.That(body.Unit.IsHeld, Is.True);

            body.Object.GetComponent<Knockback>().ClearPushes();

            Assert.That(body.Unit.IsHeld, Is.False);
            Assert.That(body.Unit.EffectCount, Is.EqualTo(0));
            RunFrames(1f / 60f, 20);
            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(Vector3.Distance(body.Position, start), Is.LessThan(0.01f));
        }

        // 프레임 길이가 들쭉날쭉해도 정점 높이와 착지 시점이 그대로다.
        [Test]
        public void UnevenFrames_SameHeightAndLandingTime()
        {
            var body = Spawn(Vector3.zero);
            var start = body.Position;
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);

            var time = 0f;
            foreach (var dt in new[] { 0.016f, 0.05f, 0.008f, 0.06f, 0.016f })
            {
                RunFrame(dt);
                time += dt;
                Assert.That(body.Position.y - start.y, Is.EqualTo(Arc.HeightAt(time)).Within(0.01f), "t=" + time);
            }

            Assert.That(time, Is.EqualTo(0.15f).Within(1e-4f));
            Assert.That(body.Position.y - start.y, Is.EqualTo(Arc.Height).Within(0.01f));
            foreach (var dt in new[] { 0.033f, 0.017f, 0.05f, 0.04f })
            {
                Assert.That(body.Motor.IsLaunched, Is.True, "t=" + time);
                RunFrame(dt);
                time += dt;
            }

            RunFrame(0.016f);
            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Position.z - start.z, Is.EqualTo(Arc.Distance).Within(0.02f));
        }

        // 기절·다른 붙잡힘(끌려감)과 따로 센다. 착지해도 그것들은 남는다.
        [Test]
        public void StunAndOtherHold_AreIndependent()
        {
            var body = Spawn(Vector3.zero);
            var carried = body.Unit.Hold();
            body.Unit.Stun(5f);

            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);
            RunFrames(1f / 60f, 60);

            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Unit.IsStunned, Is.True);
            Assert.That(body.Unit.IsHeld, Is.True);
            Assert.That(body.Unit.EffectCount, Is.EqualTo(1));
            carried.End();
            Assert.That(body.Unit.IsHeld, Is.False);
        }

        // 띄워진 중 쓰러지면 붙잡힘이 그 즉시 풀리고, 수평 이동이 멈춘다. 몸을 다시 쓸 때(ResetMotion) 띄움도 끝난다.
        [Test]
        public void DownedMidAir_HoldEnds_ResetMotionEndsLaunch()
        {
            var body = Spawn(Vector3.zero);
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);
            RunFrames(1f / 60f, 6);

            body.Unit.TakeDamage(new DamageInfo(body.Unit.MaxHealth, DamageKind.Skill));
            Assert.That(body.Unit.IsHeld, Is.False);
            Assert.That(body.Unit.EffectCount, Is.EqualTo(0));
            Assert.That(body.Object.GetComponent<Knockback>().enabled, Is.True);

            Assert.DoesNotThrow(() => RunFrames(1f / 60f, 30));

            body.Motor.ResetMotion();
            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Motor.Velocity, Is.EqualTo(Vector3.zero));
        }

        // 풀 반환·판 재시작: 유닛이 빠지고 몸의 움직임을 버리면 아무것도 남지 않고, 그 몸에 새 유닛을 이어도 띄움이 이어지지 않는다.
        [Test]
        public void RemovedAndReused_NothingCarriesOver()
        {
            var body = Spawn(Vector3.zero);
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);
            RunFrames(1f / 60f, 3);
            var old = body.Unit;

            old.Remove();
            body.Link.Unbind();
            body.Motor.ResetMotion();
            Assert.That(old.IsHeld, Is.False);
            Assert.That(body.Motor.IsLaunched, Is.False);

            var next = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy, body.Position.ToNumerics());
            body.Link.Bind(next);
            body.Unit = next;
            var z = body.Position.z;
            RunFrames(1f / 60f, 60);

            Assert.That(next.IsHeld, Is.False);
            Assert.That(next.EffectCount, Is.EqualTo(0));
            Assert.That(body.Position.z, Is.EqualTo(z).Within(0.01f));
            Assert.That(body.Position.y, Is.LessThan(0.15f));
        }

        // 컨트롤러가 꺼지면(쓰러진 적의 몸을 판정에서 뺄 때) 다음 스텝에 띄움이 끝난다.
        [Test]
        public void ControllerDisabledMidAir_EndsLaunch()
        {
            var body = Spawn(Vector3.zero);
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.True);
            RunFrames(1f / 60f, 3);

            body.Object.GetComponent<CharacterController>().enabled = false;
            RunFrames(1f / 60f, 1);

            Assert.That(body.Motor.IsLaunched, Is.False);
            Assert.That(body.Unit.IsHeld, Is.False);
        }

        [Test]
        public void Apply_Invalid_ReturnsFalse_LeavesNothing()
        {
            var body = Spawn(Vector3.zero);

            Assert.That(Launch.Apply(null, Vector3.forward, Arc), Is.False);
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, new LaunchArc(0f, 0f, 0.3f)), Is.False);
            Assert.That(Launch.Apply(body.Unit, Vector3.zero, new LaunchArc(2f, 0f, 0.3f)), Is.False);
            Assert.That(Launch.Apply(body.Unit, new Vector3(float.NaN, 0f, 0f), new LaunchArc(2f, 0f, 0.3f)), Is.False);
            body.Motor.enabled = false;
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.False);
            body.Motor.enabled = true;
            Assert.That(body.Unit.EffectCount, Is.EqualTo(0));
            Assert.That(body.Motor.IsLaunched, Is.False);

            body.Unit.TakeDamage(new DamageInfo(body.Unit.MaxHealth, DamageKind.Skill));
            Assert.That(Launch.Apply(body.Unit, Vector3.forward, Arc), Is.False);
            Assert.That(body.Motor.IsLaunched, Is.False);
        }

        // 방향이 없어도 뜨는 포물선이면 제자리에서 위로만 뜬다.
        [Test]
        public void ZeroDirection_WithLift_PopsStraightUp()
        {
            var body = Spawn(Vector3.zero);
            var start = body.Position;

            Assert.That(Launch.Apply(body.Unit, Vector3.zero, Arc), Is.True);
            var maxHeight = 0f;
            for (var i = 0; i < 40; i++)
            {
                RunFrame(1f / 60f);
                maxHeight = Mathf.Max(maxHeight, body.Position.y - start.y);
            }

            Assert.That(maxHeight, Is.EqualTo(Arc.Height).Within(0.03f));
            Assert.That(Vector3.Distance(body.Position, start), Is.LessThan(0.02f));
            Assert.That(body.Unit.IsHeld, Is.False);
        }

        // 방사형: 중심에서 바깥쪽으로, 가까울수록 멀리·높이. 반경 밖과 쓰러진 유닛은 띄우지 않는다. 중심의 유닛은 위로만.
        [Test]
        public void Radial_PushesOutward_WeakerWithDistance()
        {
            var center = Spawn(Vector3.zero);
            var near = Spawn(new Vector3(1f, 0f, 0f));
            var far = Spawn(new Vector3(0f, 0f, -3f));
            var outside = Spawn(new Vector3(-4.5f, 0f, 0f));
            var downed = Spawn(new Vector3(-1f, 0f, 1f));
            downed.Unit.TakeDamage(new DamageInfo(downed.Unit.MaxHealth, DamageKind.Skill));
            var starts = bodies.ConvertAll(b => b.Position);
            var units = bodies.ConvertAll(b => b.Unit);
            var origin = new Vector3(0f, center.Position.y, 0f);

            var count = Launch.ApplyRadial(units, origin, 4f, new LaunchArc(4f, 1f, 0.4f), 0.2f);

            Assert.That(count, Is.EqualTo(3));
            Assert.That(outside.Unit.IsHeld, Is.False);
            var maxHeights = new float[bodies.Count];
            for (var i = 0; i < 60; i++)
            {
                RunFrame(1f / 60f);
                for (var b = 0; b < bodies.Count; b++)
                {
                    maxHeights[b] = Mathf.Max(maxHeights[b], bodies[b].Position.y - starts[b].y);
                }
            }

            // 세기: 중심 1, 1m 0.8, 3m 0.4 (반경 4m, 끝 0.2).
            Assert.That(Vector3.Distance(center.Position, starts[0]), Is.LessThan(0.02f));
            Assert.That(maxHeights[0], Is.EqualTo(1f).Within(0.03f));
            Assert.That(near.Position.x - starts[1].x, Is.EqualTo(3.2f).Within(0.03f));
            Assert.That(near.Position.z, Is.EqualTo(starts[1].z).Within(0.02f));
            Assert.That(maxHeights[1], Is.EqualTo(0.8f).Within(0.03f));
            Assert.That(far.Position.z - starts[2].z, Is.EqualTo(-1.6f).Within(0.03f));
            Assert.That(maxHeights[2], Is.EqualTo(0.4f).Within(0.03f));
            Assert.That(Vector3.Distance(outside.Position, starts[3]), Is.LessThan(0.02f));
            Assert.That(Vector3.Distance(downed.Position, starts[4]), Is.LessThan(0.02f));
            foreach (var body in bodies)
            {
                Assert.That(body.Unit.IsHeld, Is.False);
                Assert.That(body.Motor.IsLaunched, Is.False);
            }
        }

        private Body Spawn(Vector3 position)
        {
            var gameObject = objects.NewGameObject("Unit" + bodies.Count);
            // 땅 위에 서 있는 자리에 둔다. 드라이버가 캡슐을 접촉 여유(0.08)만큼 올려 두므로 원점이 땅에 선다(#224).
            gameObject.transform.position = position;
            var motor = gameObject.AddComponent<UnitMotorDriver>();
            var controller = gameObject.GetComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy, position.ToNumerics());
            var link = gameObject.AddComponent<UnitLink>();
            link.Bind(unit);
            Physics.SyncTransforms();
            for (var i = 0; i < 3; i++)
            {
                motor.Step(1f / 60f);
            }

            link.SyncPosition();
            Assert.That(motor.IsGrounded, Is.True);
            var body = new Body { Unit = unit, Object = gameObject, Motor = motor, Link = link };
            bodies.Add(body);
            return body;
        }

        private void RunFrames(float dt, int count)
        {
            for (var i = 0; i < count; i++)
            {
                RunFrame(dt);
            }
        }

        private void RunFrame(float dt)
        {
            Knockback.StepFrontFirst(dt);
            foreach (var body in bodies)
            {
                var knockback = body.Object.GetComponent<Knockback>();
                if (knockback != null)
                {
                    knockback.Step(dt);
                }
            }

            foreach (var body in bodies)
            {
                body.Motor.Step(dt);
            }

            foreach (var body in bodies)
            {
                body.Link.SyncPosition();
            }
        }

        private void CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = objects.NewGameObject(name);
            box.AddComponent<BoxCollider>();
            box.transform.position = position;
            box.transform.localScale = size;
        }
    }
}
