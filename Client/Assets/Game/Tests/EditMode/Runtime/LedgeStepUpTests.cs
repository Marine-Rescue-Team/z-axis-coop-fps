using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 턱 오르기 한도(#165). 걸어서 오를 수 있는 턱은 stepOffset(0.3m)까지이고, 이동 방향(정면, 대각선)과 프레임률과 상관없이 같아야 한다.
    /// 고치기 전에는 한도보다 높은 턱(0.4m, 0.6m)의 옆면을 대각선으로 밀어 미끄러지다가 상자의 세로 모서리 근처에 오면
    /// 캡슐 아래 반구가 턱 윗모서리에 얹혀 올라갔다(정면으로 밀면 막혔다). 시험 씬에서는 같은 높이 상자 사이의 이음매 근처에서도 올라갔는데,
    /// 여기서는 이음매로는 다시 나오지 않아 그 시험은 지키는 용도다. 실제 PhysX로 CharacterController를 움직인다.
    /// 컨트롤러 수치는 엠버 프리팹과 같다(반지름 0.35, 높이 1.8, stepOffset 0.3, skinWidth 0.08).
    /// </summary>
    public class LedgeStepUpTests
    {
        // 컨트롤러의 접촉 여유. 캡슐은 바닥에서 이만큼 떠서 멈추고, 드라이버가 캡슐을 이만큼 올려 두어 원점은 바닥에 선다(#224).
        private const float Skin = 0.08f;

        // 바닥(y=0) 위에 서 있을 때 유닛(원점)의 높이.
        private const float RestY = 0f;

        // 엠버 캡슐 반지름(기획서 지름 70cm, #235).
        private const float Radius = 0.35f;

        // 턱 앞면의 z. 유닛은 원점에서 +Z 쪽의 턱으로 간다.
        private const float LedgeFrontZ = 1f;

        private static readonly System.Numerics.Vector3 Forward = new System.Numerics.Vector3(0f, 0f, 1f);

        private static readonly System.Numerics.Vector3 Diagonal =
            new System.Numerics.Vector3(1f, 0f, 1f) / Mathf.Sqrt(2f);

        private FeedbackTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        // ---- 한도보다 높은 턱: 어느 방향으로 밀어도 걸어서는 오르지 못한다 ----

        [Test]
        public void HighLedge_Straight_NotClimbed([Values(0.4f, 0.6f)] float height, [Values(20, 60)] int fps)
        {
            CreateFloor();
            CreateLedge(-10f, 10f, height);
            var motor = CreateUnit();
            var maxY = Walk(motor, Forward, fps, 1.5f);
            AssertStayedOnFloor(motor, maxY, "straight " + height + "m " + fps + "fps");
            Assert.That(motor.transform.position.z, Is.LessThan(LedgeFrontZ - Radius + 0.01f));
        }

        // 턱 앞면을 따라 +X로 미끄러지다가 턱의 세로 모서리(x=1.5)를 지난다.
        [Test]
        public void HighLedge_DiagonalPastCorner_NotClimbed([Values(0.4f, 0.6f)] float height,
            [Values(20, 60)] int fps)
        {
            CreateFloor();
            CreateLedge(-1.5f, 1.5f, height);
            var motor = CreateUnit();
            var maxY = Walk(motor, Diagonal, fps, 1.5f);
            AssertStayedOnFloor(motor, maxY, "corner " + height + "m " + fps + "fps");

            // 모서리를 돌아 턱 옆을 지나갔다(막혀 서 있지 않았다).
            Assert.That(motor.transform.position.x, Is.GreaterThan(1.5f + Radius));
        }

        // 같은 높이의 상자 둘이 붙은 턱(시험 씬의 Step3과 Platform_0_6m처럼). 앞면을 따라 미끄러지며 이음매(x=1.0)를 지난다.
        [Test]
        public void HighLedge_DiagonalAcrossSeam_NotClimbed([Values(0.4f, 0.6f)] float height,
            [Values(20, 60)] int fps)
        {
            CreateFloor();
            CreateLedge(-1.5f, 1f, height);
            CreateLedge(1f, 6f, height);
            var motor = CreateUnit();
            var maxY = Walk(motor, Diagonal, fps, 0.8f);
            AssertStayedOnFloor(motor, maxY, "seam " + height + "m " + fps + "fps");

            // 이음매를 지나 계속 미끄러졌다.
            Assert.That(motor.transform.position.x, Is.GreaterThan(1.5f));
            Assert.That(motor.transform.position.z, Is.LessThan(LedgeFrontZ - Radius + 0.01f));
        }

        // ---- 한도 이하의 턱: 정면으로도 대각선으로도 오른다 ----

        [Test]
        public void LowLedge_StraightOrDiagonal_Climbed([Values(0.2f, 0.25f)] float height,
            [Values(20, 60)] int fps, [Values(false, true)] bool diagonal)
        {
            CreateFloor();
            CreateLedge(-10f, 10f, height);
            var motor = CreateUnit();
            Walk(motor, diagonal ? Diagonal : Forward, fps, 0.6f);
            var position = motor.transform.position;
            var info = "low " + height + "m " + fps + "fps diagonal=" + diagonal + ": " + position.ToString("F3");
            TestContext.WriteLine(info);
            Assert.That(position.z, Is.GreaterThan(LedgeFrontZ + Radius), info);
            Assert.That(position.y, Is.EqualTo(height + RestY).Within(0.01f), info);
            Assert.That(motor.IsGrounded, Is.True, info);
        }

        // ---- 한도보다 높은 턱도 점프로는 오른다 ----

        [Test]
        public void HighLedge_Jump_Climbed([Values(20, 60)] int fps)
        {
            const float height = 0.6f;
            CreateFloor();
            CreateLedge(-10f, 10f, height);
            var motor = CreateUnit();
            var dt = 1f / fps;
            motor.SetIntent(new MoveIntent(Forward, true));
            motor.Step(dt);
            motor.SetIntent(new MoveIntent(Forward, false));
            for (var i = 1; i < fps; i++)
            {
                motor.Step(dt);
            }

            var position = motor.transform.position;
            var info = "jump " + fps + "fps: " + position.ToString("F3");
            TestContext.WriteLine(info);
            Assert.That(position.z, Is.GreaterThan(LedgeFrontZ + Radius), info);
            Assert.That(position.y, Is.EqualTo(height + RestY).Within(0.01f), info);
            Assert.That(motor.IsGrounded, Is.True, info);
        }

        // 점프가 조금 모자라 턱 윗모서리에 캡슐 아래 반구가 걸쳐 내려앉아도(공중에서 얹힌 것) 그대로 밀고 올라간다.
        [Test]
        public void HighLedge_LandedOnEdge_KeepsClimbing([Values(20, 60)] int fps)
        {
            const float height = 0.6f;
            CreateFloor();
            CreateLedge(-10f, 10f, height);

            // 캡슐 중심이 턱 앞면보다 0.3m 앞, 캡슐 바닥은 턱 윗면보다 조금 위. 떨어지면 반구가 윗모서리에 얹힌다.
            var motor = CreateUnit(new Vector3(0f, height + 0.2f - Skin, LedgeFrontZ - 0.3f), false);
            Walk(motor, Forward, fps, 1f);
            var position = motor.transform.position;
            var info = "edge " + fps + "fps: " + position.ToString("F3");
            TestContext.WriteLine(info);
            Assert.That(position.z, Is.GreaterThan(LedgeFrontZ + Radius), info);
            Assert.That(position.y, Is.EqualTo(height + RestY).Within(0.01f), info);
        }

        // ---- 도우미 ----

        // seconds 동안 direction으로 걷는다. 그동안 가장 높았던 유닛 높이를 돌려준다.
        private static float Walk(UnitMotorDriver motor, System.Numerics.Vector3 direction, int fps, float seconds)
        {
            motor.SetIntent(new MoveIntent(direction, false));
            var dt = 1f / fps;
            var frames = Mathf.RoundToInt(seconds * fps);
            var maxY = motor.transform.position.y;
            for (var i = 0; i < frames; i++)
            {
                motor.Step(dt);
                maxY = Mathf.Max(maxY, motor.transform.position.y);
            }

            return maxY;
        }

        private static void AssertStayedOnFloor(UnitMotorDriver motor, float maxY, string label)
        {
            var info = label + ": maxY=" + maxY.ToString("F3") + " end=" + motor.transform.position.ToString("F3");
            TestContext.WriteLine(info);
            Assert.That(maxY, Is.LessThan(RestY + 0.01f), info);
            Assert.That(motor.IsGrounded, Is.True, info);
        }

        private void CreateFloor()
        {
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
        }

        // 앞면이 z=LedgeFrontZ이고 x가 minX~maxX인 턱(깊이 6m).
        private void CreateLedge(float minX, float maxX, float height)
        {
            CreateBox("Ledge", new Vector3((minX + maxX) * 0.5f, height * 0.5f, LedgeFrontZ + 3f),
                new Vector3(maxX - minX, height, 6f));
        }

        private void CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = objects.NewGameObject(name);
            box.AddComponent<BoxCollider>();
            box.transform.position = position;
            box.transform.localScale = size;
        }

        private UnitMotorDriver CreateUnit()
        {
            // 캡슐 바닥이 땅보다 조금 위(0.05)에 오게 둔다.
            return CreateUnit(new Vector3(0f, 0.05f - Skin, 0f), true);
        }

        // settle이면 몇 스텝 돌려 땅에 붙인다.
        private UnitMotorDriver CreateUnit(Vector3 position, bool settle)
        {
            var gameObject = objects.NewGameObject("Unit");
            gameObject.transform.position = position;
            var controller = gameObject.AddComponent<CharacterController>();
            controller.radius = Radius;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.3f;
            controller.skinWidth = Skin;
            controller.slopeLimit = 45f;
            var motor = gameObject.AddComponent<UnitMotorDriver>();
            motor.Initialize(MotorSettings.Default);
            Physics.SyncTransforms();
            if (settle)
            {
                for (var i = 0; i < 3; i++)
                {
                    motor.Step(1f / 60f);
                }

                Assert.That(motor.IsGrounded, Is.True);
            }

            return motor;
        }
    }
}
