using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 큰 이동을 작게 나눠 옮기기(#104). 빠른 이동(돌진 20m/s)이 낮은 프레임에서도 계단을 끝까지 오르는지,
    /// 보통 속도의 이동(걷기, 점프, 밀려남, 경사, 벽, 천장)은 나누기 전과 같은지 본다. 실제 PhysX로 CharacterController를 움직인다.
    /// 컨트롤러 수치는 엠버 프리팹과 같다(반지름 0.35, 높이 1.8, stepOffset 0.3, skinWidth 0.08).
    /// </summary>
    public class UnitMotorSubstepTests
    {
        private const float ChargeSpeed = 20f;
        private const float ChargeDistance = 8f;
        private const float FirstRiserZ = 1f;

        // 엠버 캡슐 반지름(기획서 지름 70cm, #235).
        private const float Radius = 0.35f;

        // 컨트롤러의 접촉 여유. 캡슐은 바닥에서 이만큼 떠서 멈추고, 드라이버가 캡슐을 이만큼 올려 두어 원점은 바닥에 선다(#224).
        private const float Skin = 0.08f;

        // 바닥(y=0) 위에 서 있을 때 유닛(원점)의 높이.
        private const float RestY = 0f;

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

        // ---- 원점이 바닥에 선다(#224) ----

        // 드라이버는 캡슐을 접촉 여유만큼 올려 원점(보이는 몸, 머리 판정, 눈높이의 기준)을 바닥에 세운다. 그 전제는 프리팹의
        // 캡슐 바닥이 원점에 있다는 것이다. 새 캐릭터 프리팹도 여기서 잡힌다.
        [Test]
        public void CharacterPrefabs_HaveMotorDriver_AndCapsuleBottomAtOrigin()
        {
            var checkedCount = 0;
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Game" }))
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var controller in prefab.GetComponentsInChildren<CharacterController>(true))
                {
                    checkedCount++;
                    Assert.That(controller.GetComponent<UnitMotorDriver>(), Is.Not.Null, path);
                    Assert.That(controller.center.y - controller.height * 0.5f, Is.EqualTo(0f).Within(1e-4f), path);
                }
            }

            Assert.That(checkedCount, Is.GreaterThanOrEqualTo(6), "엠버와 적 다섯 종");
        }

        [Test]
        public void Standing_CapsuleBottomRaisedBySkinWidth_TopAtPrefabHeight_OriginOnFloor()
        {
            CreateFloor();
            var motor = CreateUnit(MotorSettings.Default);
            var controller = motor.GetComponent<CharacterController>();

            // 캡슐 바닥은 원점에서 접촉 여유 위(#224), 꼭대기는 프리팹 높이 1.8 그대로다(#233).
            AssertStandingShape(controller);

            // 원점을 바닥에 놓으면(스폰·부활 자리) 캡슐은 접촉 여유만큼 뜬 서 있는 자리에 있고, 그대로 선다.
            controller.enabled = false;
            motor.transform.position = Vector3.zero;
            controller.enabled = true;
            Physics.SyncTransforms();
            for (var i = 0; i < 30; i++)
            {
                motor.Step(1f / 60f);
            }

            Assert.That(motor.transform.position.y, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(motor.IsGrounded, Is.True);

            // 한 번만 바꾼다.
            motor.Step(1f / 60f);
            AssertStandingShape(controller);
        }

        private static void AssertStandingShape(CharacterController controller)
        {
            Assert.That(controller.center.y - controller.height * 0.5f, Is.EqualTo(Skin).Within(1e-4f), "캡슐 바닥");
            Assert.That(controller.center.y + controller.height * 0.5f, Is.EqualTo(1.8f).Within(1e-4f), "캡슐 꼭대기");
        }

        // ---- 계단: 돌진처럼 바깥 이동으로, 또는 자기 속도로 20m/s ----

        [TestCase(0.2f, 0.35f, 30)]
        [TestCase(0.2f, 0.35f, 60)]
        [TestCase(0.15f, 0.3f, 30)]
        [TestCase(0.15f, 0.3f, 60)]
        [TestCase(0.2f, 0.25f, 30)]
        [TestCase(0.2f, 0.25f, 60)]
        [TestCase(0.25f, 0.3f, 30)]
        [TestCase(0.25f, 0.3f, 60)]
        public void Stairs_ExternalDisplacement20mps_ClimbsFullDistance(float rise, float run, int fps)
        {
            CreateFloor();
            CreateStairs(rise, run);
            var motor = CreateUnit(MotorSettings.Default);
            var dt = 1f / fps;
            var frames = Mathf.RoundToInt(ChargeDistance / ChargeSpeed / dt);
            for (var i = 0; i < frames; i++)
            {
                motor.AddDisplacement(Vector3.forward * (ChargeSpeed * dt));
                motor.Step(dt);
            }

            AssertOnStairsAtEnd(motor, rise, run, "external " + fps + "fps " + rise + "x" + run);
        }

        [TestCase(0.2f, 0.35f, 30)]
        [TestCase(0.2f, 0.35f, 60)]
        [TestCase(0.15f, 0.3f, 30)]
        [TestCase(0.15f, 0.3f, 60)]
        [TestCase(0.2f, 0.25f, 30)]
        [TestCase(0.2f, 0.25f, 60)]
        [TestCase(0.25f, 0.3f, 30)]
        [TestCase(0.25f, 0.3f, 60)]
        public void Stairs_OwnVelocity20mps_ClimbsFullDistance(float rise, float run, int fps)
        {
            CreateFloor();
            CreateStairs(rise, run);

            // 첫 스텝부터 20m/s가 되도록 가속을 아주 크게 둔다.
            var motor = CreateUnit(new MotorSettings(ChargeSpeed, 100000f, 40f, 1f, 20f, 7f, 30f));
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), false));
            var dt = 1f / fps;
            var frames = Mathf.RoundToInt(ChargeDistance / ChargeSpeed / dt);
            for (var i = 0; i < frames; i++)
            {
                motor.Step(dt);
            }

            AssertOnStairsAtEnd(motor, rise, run, "own " + fps + "fps " + rise + "x" + run);
        }

        // ---- 보통 속도는 나누기 전과 같다(값은 나누기 전 코드로 잰 것) ----

        [TestCase(30, false, 5.28333f)]
        [TestCase(60, false, 5.24167f)]
        [TestCase(30, true, 2.71389f)]
        [TestCase(60, true, 2.69583f)]
        public void Walk_OneSecond_SameDistanceAsBefore(int fps, bool crouch, float expectedZ)
        {
            CreateFloor();
            var motor = CreateUnit(MotorSettings.Default);
            var start = motor.transform.position;
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), false, crouch));
            var dt = 1f / fps;
            for (var i = 0; i < fps; i++)
            {
                motor.Step(dt);
                Assert.That(motor.IsGrounded, Is.True, "frame " + i);
            }

            var moved = motor.transform.position - start;
            TestContext.WriteLine("walk " + fps + "fps crouch=" + crouch + ": z=" + moved.z.ToString("F5") + " y="
                + moved.y.ToString("F5") + " v=" + motor.Velocity.z.ToString("F5"));
            Assert.That(moved.z, Is.EqualTo(expectedZ).Within(1e-4f));
            Assert.That(motor.transform.position.y, Is.EqualTo(RestY).Within(1e-4f));
            Assert.That(motor.Velocity.z, Is.EqualTo(5.5f * (crouch ? 0.5f : 1f)).Within(1e-4f));
        }

        [TestCase(30, 1.22222f)]
        [TestCase(60, 1.22500f)]
        public void Jump_ApexHeight_SameAsBefore(int fps, float expectedApex)
        {
            CreateFloor();
            var motor = CreateUnit(MotorSettings.Default);
            var startY = motor.transform.position.y;
            var dt = 1f / fps;
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), true));
            motor.Step(dt);
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), false));
            var apex = 0f;
            var landed = false;
            for (var i = 0; i < fps * 2; i++)
            {
                motor.Step(dt);
                apex = Mathf.Max(apex, motor.transform.position.y - startY);
                if (motor.IsGrounded)
                {
                    landed = true;
                    break;
                }
            }

            TestContext.WriteLine("jump " + fps + "fps apex=" + apex.ToString("F5"));
            Assert.That(landed, Is.True);
            Assert.That(apex, Is.EqualTo(expectedApex).Within(1e-4f));
        }

        [TestCase(30)]
        [TestCase(60)]
        public void Knockback_OverDuration_MovesFullDistance(int fps)
        {
            CreateFloor();
            var motor = CreateUnit(MotorSettings.Default);
            var start = motor.transform.position;
            var dt = 1f / fps;

            // 엠버의 밀어내기처럼 2m를 0.2초 동안 나눠 넣는다(10m/s).
            var frames = Mathf.RoundToInt(0.2f / dt);
            for (var i = 0; i < frames; i++)
            {
                motor.AddDisplacement(new Vector3(2f, 0f, 0f) / frames);
                motor.Step(dt);
            }

            motor.Step(dt);
            var moved = motor.transform.position - start;
            TestContext.WriteLine("knockback " + fps + "fps: x=" + moved.x.ToString("F5") + " y=" + moved.y.ToString("F5"));
            Assert.That(moved.x, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(motor.transform.position.y, Is.EqualTo(RestY).Within(1e-4f));
            Assert.That(motor.IsGrounded, Is.True);
        }

        [Test]
        public void HugeDisplacementInOneFrame_MovesFullDistance_StaysGrounded()
        {
            CreateFloor();
            var motor = CreateUnit(MotorSettings.Default);
            var start = motor.transform.position;

            // 나눌 수 있는 횟수(기본 8)를 넘는 이동도 거리는 그대로다.
            motor.AddDisplacement(new Vector3(0f, 0f, 6f));
            motor.Step(1f / 30f);

            var moved = motor.transform.position - start;
            TestContext.WriteLine("huge: z=" + moved.z.ToString("F5") + " y=" + moved.y.ToString("F5"));
            Assert.That(moved.z, Is.EqualTo(6f).Within(1e-3f));
            Assert.That(motor.transform.position.y, Is.EqualTo(RestY).Within(1e-3f));
            Assert.That(motor.IsGrounded, Is.True);
        }

        [TestCase(30f, 5.5f, 30, true)]
        [TestCase(30f, 5.5f, 30, false)]
        [TestCase(30f, 5.5f, 60, true)]
        [TestCase(30f, 5.5f, 60, false)]
        [TestCase(30f, 20f, 30, true)]
        [TestCase(30f, 20f, 30, false)]
        [TestCase(40f, 5.5f, 30, false)]
        [TestCase(40f, 20f, 30, false)]
        public void Slope_UpOrDown_StaysGrounded(float angle, float speed, int fps, bool up)
        {
            // 앞쪽(+Z)으로 angle만큼 올라가는 큰 경사. 원점에서 윗면이 y=0을 지난다.
            var slope = objects.NewGameObject("Slope");
            slope.AddComponent<BoxCollider>();
            slope.transform.localScale = new Vector3(10f, 1f, 60f);
            slope.transform.rotation = Quaternion.Euler(-angle, 0f, 0f);
            var normal = slope.transform.up;
            slope.transform.position = -normal * 0.5f;
            Physics.SyncTransforms();

            var motor = CreateUnit(new MotorSettings(speed, 100000f, 40f, 1f, 20f, 7f, 30f));
            var dir = up ? 1f : -1f;
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, dir), false));
            var dt = 1f / fps;
            var start = motor.transform.position;
            var frames = Mathf.RoundToInt(0.5f * fps);
            for (var i = 0; i < frames; i++)
            {
                motor.Step(dt);
                Assert.That(motor.IsGrounded, Is.True, "frame " + i + " pos " + motor.transform.position);
            }

            var moved = motor.transform.position - start;
            TestContext.WriteLine("slope " + angle + " speed " + speed + " " + fps + "fps up=" + up + ": z="
                + moved.z.ToString("F5") + " y=" + moved.y.ToString("F5"));

            // 경사를 따라 간다(높이가 경사와 맞는다).
            Assert.That(moved.y, Is.EqualTo(moved.z * Mathf.Tan(angle * Mathf.Deg2Rad)).Within(0.1f));
            Assert.That(Mathf.Abs(moved.z), Is.GreaterThan(speed * 0.5f * Mathf.Cos(angle * Mathf.Deg2Rad) * 0.7f));
        }

        // 벽 법선으로 속도를 깎는 것(OnControllerColliderHit)은 에디트 모드에서 불리지 않아 여기서는 위치만 본다.
        [TestCase(5.5f, 30, 1.9446f)]
        [TestCase(5.5f, 60, 1.9446f)]
        [TestCase(20f, 30, 7.0711f)]
        [TestCase(20f, 60, 7.0710f)]
        public void DiagonalIntoWall_StopsAtWall_SlidesAlong(float speed, int fps, float expectedX)
        {
            CreateFloor();

            // 앞면 z=1.0인 높은 벽.
            CreateBox("Wall", new Vector3(0f, 2f, 1.5f), new Vector3(40f, 4f, 1f));
            var motor = CreateUnit(new MotorSettings(speed, 100000f, 40f, 1f, 20f, 7f, 30f));
            var direction = new System.Numerics.Vector3(1f, 0f, 1f) / Mathf.Sqrt(2f);
            motor.SetIntent(new MoveIntent(direction, false));
            var dt = 1f / fps;
            for (var i = 0; i < fps / 2; i++)
            {
                motor.Step(dt);
            }

            var position = motor.transform.position;
            var info = "wall speed " + speed + " " + fps + "fps: x=" + position.x.ToString("F4")
                + " z=" + position.z.ToString("F4") + " v=" + motor.Velocity.ToString("F3");
            TestContext.WriteLine(info);

            // 벽 앞에 멈추고(반지름만큼 앞), 벽을 따라 미끄러진다.
            Assert.That(position.z, Is.LessThan(1f - Radius + 0.01f), info);
            Assert.That(position.z, Is.GreaterThan(1f - Radius - 0.1f), info);
            Assert.That(motor.Velocity.x, Is.GreaterThan(0f), info);
            Assert.That(motor.IsGrounded, Is.True, info);

            // 미끄러진 거리는 나누기 전과 같다(값은 나누기 전 코드로 잰 것).
            Assert.That(position.x, Is.EqualTo(expectedX).Within(2e-3f), info);
        }

        [TestCase(0f, 30)]
        [TestCase(0f, 60)]
        [TestCase(20f, 30)]
        [TestCase(20f, 60)]
        public void JumpIntoCeiling_StopsRising(float speed, int fps)
        {
            CreateFloor();

            // 바닥이 y=2.3인 천장. 선 키 1.8에 점프 높이(약 1.2)로 닿는다.
            CreateBox("Ceiling", new Vector3(0f, 2.8f, 0f), new Vector3(60f, 1f, 60f));
            var motor = CreateUnit(new MotorSettings(Mathf.Max(speed, 0.01f), 100000f, 40f, 1f, 20f, 7f, 30f));
            var direction = speed > 0f ? new System.Numerics.Vector3(0f, 0f, 1f) : System.Numerics.Vector3.Zero;
            var dt = 1f / fps;
            motor.SetIntent(new MoveIntent(direction, true));
            motor.Step(dt);
            motor.SetIntent(new MoveIntent(direction, false));
            var hit = false;
            var maxTop = 0f;
            for (var i = 0; i < fps && !motor.IsGrounded; i++)
            {
                var vyBefore = motor.Velocity.y;
                motor.Step(dt);
                // 캡슐 꼭대기는 원점에서 프리팹 높이(1.8)다(#233).
                maxTop = Mathf.Max(maxTop, motor.transform.position.y + 1.8f);
                if (vyBefore > 0f && motor.Velocity.y == 0f)
                {
                    hit = true;
                }
            }

            TestContext.WriteLine("ceiling speed " + speed + " " + fps + "fps: hit=" + hit + " top=" + maxTop);
            Assert.That(hit, Is.True, "올라가던 중 천장에 닿으면 위쪽 속도가 0이 된다");
            Assert.That(maxTop, Is.LessThan(2.3f + 0.01f));
            Assert.That(motor.IsGrounded, Is.True, "다시 내려선다");
        }

        // ---- 도우미 ----

        private void AssertOnStairsAtEnd(UnitMotorDriver motor, float rise, float run, string label)
        {
            var position = motor.transform.position;
            var info = label + ": z=" + position.z.ToString("F3") + " y=" + position.y.ToString("F3") + " grounded="
                + motor.IsGrounded;
            TestContext.WriteLine(info);
            Assert.That(position.z, Is.GreaterThan(ChargeDistance - 0.1f), info);

            // 계단 위에 서 있다. 가파른 계단에서는 캡슐 아래 반구가 앞 계단 모서리에 걸쳐 서므로,
            // 발밑 계단 높이부터 캡슐 앞끝 아래 계단 높이(접촉 여유만큼 더)까지를 본다.
            var under = (Mathf.FloorToInt((position.z - FirstRiserZ) / run) + 1) * rise;
            var front = (Mathf.FloorToInt((position.z + Radius - FirstRiserZ) / run) + 1) * rise;
            Assert.That(position.y + Skin, Is.InRange(under - 0.05f, front + 0.1f), info);
            Assert.That(motor.IsGrounded, Is.True, info);
        }

        private void CreateFloor()
        {
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
        }

        // 첫 계단 앞면 z=1.0. 8m를 다 가도 남도록 z=11까지 쌓는다.
        private void CreateStairs(float rise, float run)
        {
            var count = Mathf.CeilToInt(10f / run);
            for (var i = 0; i < count; i++)
            {
                var height = (i + 1) * rise;
                CreateBox("Stair" + i, new Vector3(0f, height * 0.5f, FirstRiserZ + (i + 0.5f) * run),
                    new Vector3(6f, height, run));
            }
        }

        private void CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = objects.NewGameObject(name);
            box.AddComponent<BoxCollider>();
            box.transform.position = position;
            box.transform.localScale = size;
        }

        // 땅에 선 유닛. 몇 스텝 돌려 땅에 붙인다.
        private UnitMotorDriver CreateUnit(MotorSettings settings)
        {
            var gameObject = objects.NewGameObject("Unit");
            // 캡슐 바닥이 땅보다 조금 위(0.05)에 오게 둔다. 원점은 캡슐 바닥보다 접촉 여유만큼 아래다.
            gameObject.transform.position = new Vector3(0f, 0.05f - Skin, 0f);
            var controller = gameObject.AddComponent<CharacterController>();
            controller.radius = Radius;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.3f;
            controller.skinWidth = Skin;
            controller.slopeLimit = 45f;
            var motor = gameObject.AddComponent<UnitMotorDriver>();
            motor.Initialize(settings);
            Physics.SyncTransforms();
            for (var i = 0; i < 3; i++)
            {
                motor.Step(1f / 60f);
            }

            Assert.That(motor.IsGrounded, Is.True);
            return motor;
        }
    }
}
