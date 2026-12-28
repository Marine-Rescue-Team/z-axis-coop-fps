using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 돌진이 땅을 따라 내려가기(#109). 돌진(스스로 하는 바깥 이동)은 계단과 걸을 수 있는 경사를 따라 땅에 붙어 내려가고,
    /// stepOffset(0.3m)보다 큰 낙차에서는 붙지 않고 그대로 나가 떨어진다. 밀려나는 이동(#24)은 바뀌지 않는다.
    /// 실제 PhysX로 CharacterController를 움직인다. 컨트롤러 수치는 엠버 프리팹과 같다(반지름 0.35, 높이 1.8, stepOffset 0.3, skinWidth 0.08).
    /// 돌진은 실제 엠버 수치(20m/s, 0.4초, 8m)다.
    /// </summary>
    public class ChargeFollowGroundTests
    {
        private const float ChargeSpeed = 20f;
        private const float ChargeDuration = 0.4f;
        private const float ChargeDistance = 8f;

        // 내리막(계단, 턱)이 시작하는 자리. 유닛은 z=0에서 출발한다.
        private const float EdgeZ = 1f;

        // 땅 위에 서 있을 때 캡슐 바닥이 땅보다 높은 만큼. 컨트롤러가 접촉 여유(skinWidth)만큼 떠 있다.
        // 드라이버가 캡슐을 이만큼 올려 두므로 원점(발)은 땅에 선다(#224).
        private const float Skin = 0.08f;

        // 엠버 캡슐 반지름(기획서 지름 70cm, #235).
        private const float Radius = 0.35f;

        private FeedbackTestObjects objects;
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        // ---- 계단 내려가기 ----

        [TestCase(0.2f, 0.35f, 30)]
        [TestCase(0.2f, 0.35f, 60)]
        [TestCase(0.15f, 0.3f, 30)]
        [TestCase(0.15f, 0.3f, 60)]
        public void DownStairs_MotorApi_StaysOnStairs_FullDistance(float rise, float run, int fps)
        {
            var top = CreateStairsDown(rise, run);
            var motor = CreateUnit(top);
            var controller = motor.GetComponent<CharacterController>();
            var dt = 1f / fps;
            var frames = Mathf.RoundToInt(ChargeDistance / ChargeSpeed / dt);
            var log = new Track(top, rise, run);
            for (var i = 0; i < frames; i++)
            {
                motor.AddSelfPropelledDisplacement(Vector3.forward * (ChargeSpeed * dt));
                motor.Step(dt);
                log.Record(motor.transform.position, controller.isGrounded);
            }

            AssertFollowedStairs(log, motor, "motor " + fps + "fps " + rise + "x" + run);
        }

        [TestCase(0.2f, 0.35f, 30)]
        [TestCase(0.2f, 0.35f, 60)]
        [TestCase(0.15f, 0.3f, 30)]
        [TestCase(0.15f, 0.3f, 60)]
        public void DownStairs_RealCharge_StaysOnStairs_FullDistance(float rise, float run, int fps)
        {
            var top = CreateStairsDown(rise, run);
            var driver = CreateEmber(top, out var motor, out var kit);
            var controller = motor.GetComponent<CharacterController>();
            var dt = 1f / fps;
            var log = new Track(top, rise, run);
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                driver.Step(dt);
                motor.Step(dt);
                log.Record(motor.transform.position, controller.isGrounded);
            }

            // 지속(0.4초) 동안 끝나지 않는다(내려가는 계단을 벽이나 상자로 잘못 보지 않는다).
            Assert.That(frames, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(ChargeDuration / dt)), log.Summary());
            AssertFollowedStairs(log, motor, "charge " + fps + "fps " + rise + "x" + run);

            // 돌진이 끝난 뒤에도 계단 위에 서 있다.
            for (var i = 0; i < 5; i++)
            {
                driver.Step(dt);
                motor.Step(dt);
            }

            Assert.That(motor.IsGrounded, Is.True);
            Assert.That(log.HeightAboveStair(motor.transform.position), Is.InRange(-0.05f, rise + 0.1f));
        }

        [TestCase(30)]
        [TestCase(60)]
        public void DownStairs_RealCharge_CrateOnStairs_Breaks(int fps)
        {
            const float rise = 0.2f;
            const float run = 0.35f;
            var top = CreateStairsDown(rise, run);
            var driver = CreateEmber(top, out var motor, out var kit);

            // 열 번째 계단(z 4.15~4.5) 위에 놓인 높이 1m, 깊이 0.3m 상자. 앞면 z=4.175.
            const int tread = 9;
            const float crateFront = 4.175f;
            var treadTop = top - (tread + 1) * rise;
            var crate = objects.NewGameObject("Crate");
            crate.AddComponent<BoxCollider>();
            crate.transform.position = new Vector3(0f, treadTop + 0.5f, EdgeZ + (tread + 0.5f) * run);
            crate.transform.localScale = new Vector3(1f, 1f, 0.3f);
            var link = crate.AddComponent<DestructibleLink>();
            link.ResetNew();
            Physics.SyncTransforms();

            var dt = 1f / fps;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            for (var frames = 0; frames < 200 && kit.IsCharging; frames++)
            {
                driver.Step(dt);
                motor.Step(dt);
            }

            var position = motor.transform.position;
            var info = fps + "fps z=" + position.z + " y=" + position.y;
            TestContext.WriteLine("crate on stairs " + info);
            Assert.That(link.Destructible.IsBroken, Is.True, info);

            // 상자를 부수고 잠깐(0.03초) 멈췄다가 이어서 계단을 내려간다(#127). 멈춘 만큼(0.6m) 덜 간다.
            Assert.That(position.z, Is.GreaterThan(crateFront + 1f), info);
            Assert.That(position.z, Is.EqualTo(ChargeDistance - ChargeSpeed * 0.03f).Within(0.3f), info);
            Assert.That(motor.IsGrounded, Is.True, info);
        }

        // ---- 걸을 수 있는 경사와 가파른 경사 ----

        [TestCase(30f, 30)]
        [TestCase(30f, 60)]
        [TestCase(40f, 30)]
        public void DownWalkableSlope_MotorApi_StaysGrounded(float angle, int fps)
        {
            var motor = CreateSlopeDown(angle, out var controller);
            var dt = 1f / fps;
            var start = motor.transform.position;
            var frames = Mathf.RoundToInt(ChargeDuration / dt);
            var airborne = 0;
            for (var i = 0; i < frames; i++)
            {
                motor.AddSelfPropelledDisplacement(Vector3.forward * (ChargeSpeed * dt));
                motor.Step(dt);
                airborne += controller.isGrounded ? 0 : 1;
            }

            var moved = motor.transform.position - start;
            var info = "slope " + angle + " " + fps + "fps airborne=" + airborne + " z=" + moved.z + " y=" + moved.y;
            TestContext.WriteLine(info);
            Assert.That(airborne, Is.Zero, info);
            Assert.That(moved.z, Is.GreaterThan(ChargeDistance - 0.1f), info);

            // 경사를 따라 내려간다. 경사는 z=1에서 시작한다. 경사 위에서는 캡슐 아래 반구가 경사면에 닿으므로
            // 발(캡슐 바닥)이 중심 아래 경사면보다 (반지름 + 접촉 여유) / cos - 반지름만큼 떠 있다(평지에서는 접촉 여유만큼).
            var cos = Mathf.Cos(angle * Mathf.Deg2Rad);
            var expected = -(moved.z - EdgeZ) * Mathf.Tan(angle * Mathf.Deg2Rad) + (Radius + Skin) / cos - Radius - Skin;
            Assert.That(moved.y, Is.EqualTo(expected).Within(0.03f), info);
        }

        [TestCase(60f, 30)]
        [TestCase(60f, 60)]
        public void DownSteepSlope_MotorApi_NotFollowed_LeavesGround(float angle, int fps)
        {
            var motor = CreateSlopeDown(angle, out var controller);
            var dt = 1f / fps;
            var frames = Mathf.RoundToInt(ChargeDuration / dt);
            var airborne = 0;
            for (var i = 0; i < frames; i++)
            {
                motor.AddSelfPropelledDisplacement(Vector3.forward * (ChargeSpeed * dt));
                motor.Step(dt);
                airborne += controller.isGrounded ? 0 : 1;
            }

            var position = motor.transform.position;
            var info = "steep " + angle + " " + fps + "fps airborne=" + airborne + " z=" + position.z + " y=" + position.y;
            TestContext.WriteLine(info);

            // 걸을 수 없는 경사는 땅으로 보지 않아 붙지 않는다. 대부분 공중으로 나간다.
            Assert.That(airborne, Is.GreaterThan(frames / 2), info);
        }

        // ---- 낙차 ----

        [TestCase(2f, 30)]
        [TestCase(2f, 60)]
        [TestCase(0.5f, 30)]
        [TestCase(0.5f, 60)]
        public void Ledge_MotorApi_BigDrop_LeavesGround_FallsNaturally(float drop, int fps)
        {
            AssertLeavesLedge(drop, fps, false);
        }

        [TestCase(2f, 30)]
        [TestCase(2f, 60)]
        public void Ledge_RealCharge_BigDrop_LeavesGround_FallsNaturally(float drop, int fps)
        {
            AssertLeavesLedge(drop, fps, true);
        }

        [TestCase(0.25f, 30)]
        [TestCase(0.25f, 60)]
        public void Ledge_MotorApi_SmallDrop_Follows(float drop, int fps)
        {
            var motor = CreateLedge(drop, out var controller);
            var dt = 1f / fps;
            var frames = Mathf.RoundToInt(ChargeDuration / dt);
            var airborne = 0;
            for (var i = 0; i < frames; i++)
            {
                motor.AddSelfPropelledDisplacement(Vector3.forward * (ChargeSpeed * dt));
                motor.Step(dt);
                airborne += controller.isGrounded ? 0 : 1;
                var position = motor.transform.position;
                if (position.z > EdgeZ + Radius)
                {
                    // 턱 모서리를 벗어나면 이미 아래 바닥에 서 있다.
                    Assert.That(position.y, Is.EqualTo(0f).Within(0.02f), "frame " + i + " " + position);
                }
            }

            var end = motor.transform.position;
            var info = "small drop " + drop + " " + fps + "fps airborne=" + airborne + " z=" + end.z;
            TestContext.WriteLine(info);
            Assert.That(airborne, Is.Zero, info);
            Assert.That(end.z, Is.GreaterThan(ChargeDistance - 0.1f), info);
        }

        [Test]
        public void ChargeStartedAirborne_IsNotSnappedDown()
        {
            var top = CreateStairsDown(0.2f, 0.35f);
            var motor = CreateUnit(top);
            var controller = motor.GetComponent<CharacterController>();

            // 꼭대기 위 0.25m에 띄운다(stepOffset 안이지만 공중에서 시작한 돌진은 붙이지 않는다).
            motor.transform.position += Vector3.up * 0.25f;
            Physics.SyncTransforms();
            motor.Step(1f / 60f);
            Assert.That(controller.isGrounded, Is.False);
            var y = motor.transform.position.y;

            motor.AddSelfPropelledDisplacement(Vector3.forward * (ChargeSpeed / 60f));
            motor.Step(1f / 60f);

            // 중력으로만 내려간다(한 프레임에 1cm 남짓).
            Assert.That(motor.transform.position.y, Is.GreaterThan(y - 0.05f));
        }

        // ---- 밀려남(#24)은 그대로 ----

        [TestCase(2f, 30)]
        [TestCase(2f, 60)]
        [TestCase(0.25f, 30)]
        [TestCase(0.25f, 60)]
        public void Pushed_OverLedge_DoesNotStick(float drop, int fps)
        {
            var motor = CreateLedge(drop, out var controller);
            var dt = 1f / fps;
            var start = motor.transform.position;

            // 엠버의 밀어내기처럼 2m를 0.2초 동안 나눠 넣는다(10m/s). 출발점에서 턱(z=1)을 넘는다.
            var frames = Mathf.RoundToInt(0.2f / dt);
            var firstAirborneY = float.NaN;
            var airborne = 0;
            for (var i = 0; i < frames; i++)
            {
                motor.AddDisplacement(new Vector3(0f, 0f, 2f) / frames);
                motor.Step(dt);
                if (!controller.isGrounded)
                {
                    airborne++;
                    if (float.IsNaN(firstAirborneY))
                    {
                        firstAirborneY = motor.transform.position.y;
                    }
                }
            }

            var moved = motor.transform.position - start;
            var info = "push drop " + drop + " " + fps + "fps airborne=" + airborne + " firstAirY=" + firstAirborneY
                + " z=" + moved.z + " y=" + motor.transform.position.y;
            TestContext.WriteLine(info);

            // 밀려서 턱을 넘으면 땅에 붙지 않고 공중으로 나간다(밀려나는 동안 한 번은 공중). 거리는 그대로다.
            Assert.That(airborne, Is.GreaterThan(0), info);
            Assert.That(firstAirborneY, Is.GreaterThan(drop - 0.15f), info);
            Assert.That(moved.z, Is.EqualTo(2f).Within(0.01f), info);
        }

        // ---- 도우미 ----

        private void AssertLeavesLedge(float drop, int fps, bool realCharge)
        {
            CharacterController controller;
            UnitMotorDriver motor;
            EmberKitDriver driver = null;
            EmberKit kit = null;
            if (realCharge)
            {
                CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
                CreateBox("Platform", new Vector3(0f, drop * 0.5f, EdgeZ - 10f), new Vector3(6f, drop, 20f));
                driver = CreateEmber(drop, out motor, out kit);
                controller = motor.GetComponent<CharacterController>();
                Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            }
            else
            {
                motor = CreateLedge(drop, out controller);
            }

            var dt = 1f / fps;
            var frames = Mathf.RoundToInt(ChargeDuration / dt);
            var airborne = 0;
            var yWhenCleared = float.NaN;
            for (var i = 0; realCharge ? i < 200 && kit.IsCharging : i < frames; i++)
            {
                if (realCharge)
                {
                    driver.Step(dt);
                }
                else
                {
                    motor.AddSelfPropelledDisplacement(Vector3.forward * (ChargeSpeed * dt));
                }

                motor.Step(dt);
                airborne += controller.isGrounded ? 0 : 1;
                if (float.IsNaN(yWhenCleared) && motor.transform.position.z > EdgeZ + Radius)
                {
                    yWhenCleared = motor.transform.position.y;
                }
            }

            var end = motor.transform.position;
            var info = (realCharge ? "charge" : "motor") + " ledge " + drop + " " + fps + "fps airborne=" + airborne
                + " yWhenCleared=" + yWhenCleared + " end z=" + end.z + " y=" + end.y;
            TestContext.WriteLine(info);

            // 모서리를 벗어난 첫 프레임에 아직 위쪽 높이 근처에 있다(아래 바닥으로 끌려 내려가지 않는다).
            Assert.That(yWhenCleared, Is.GreaterThan(drop - 0.15f), info);

            // 땅을 떠나 공중으로 나가고, 수평으로는 계속 간다.
            Assert.That(airborne, Is.GreaterThan(0), info);
            Assert.That(end.z, Is.GreaterThan(ChargeDistance - 0.1f), info);
        }

        // 꼭대기(y=top, z<EdgeZ)에서 +Z로 내려가는 계단. 마지막 계단 뒤는 y=0 바닥이다. 꼭대기 높이를 돌려준다.
        private float CreateStairsDown(float rise, float run)
        {
            var count = Mathf.CeilToInt(10f / run);
            var top = count * rise;
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
            CreateBox("Top", new Vector3(0f, top * 0.5f, EdgeZ - 5f), new Vector3(6f, top, 10f));
            for (var i = 0; i < count; i++)
            {
                var height = top - (i + 1) * rise;
                if (height > 0f)
                {
                    CreateBox("Stair" + i, new Vector3(0f, height * 0.5f, EdgeZ + (i + 0.5f) * run),
                        new Vector3(6f, height, run));
                }
            }

            return top;
        }

        // y=drop 높이의 고지대(z<EdgeZ). 끝에 난간이 없고 아래는 y=0 바닥이다.
        private UnitMotorDriver CreateLedge(float drop, out CharacterController controller)
        {
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
            CreateBox("Platform", new Vector3(0f, drop * 0.5f, EdgeZ - 10f), new Vector3(6f, drop, 20f));
            var motor = CreateUnit(drop);
            controller = motor.GetComponent<CharacterController>();
            return motor;
        }

        // z<EdgeZ는 y=0 평지, z=EdgeZ부터 +Z로 angle만큼 내려가는 경사.
        private UnitMotorDriver CreateSlopeDown(float angle, out CharacterController controller)
        {
            CreateBox("Flat", new Vector3(0f, -0.5f, EdgeZ - 10f), new Vector3(6f, 1f, 20f));
            var normal = new Vector3(0f, Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            var slope = objects.NewGameObject("Slope");
            slope.AddComponent<BoxCollider>();
            slope.transform.localScale = new Vector3(6f, 1f, 40f);
            slope.transform.rotation = Quaternion.Euler(angle, 0f, 0f);
            var along = slope.transform.forward;
            slope.transform.position = new Vector3(0f, 0f, EdgeZ) + along * 20f - normal * 0.5f;
            var motor = CreateUnit(0f);
            controller = motor.GetComponent<CharacterController>();
            return motor;
        }

        private void CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = objects.NewGameObject(name);
            box.AddComponent<BoxCollider>();
            box.transform.position = position;
            box.transform.localScale = size;
        }

        // y=groundY 땅 위 z=0에 선 유닛. 몇 스텝 돌려 땅에 붙인다.
        private UnitMotorDriver CreateUnit(float groundY)
        {
            var gameObject = objects.NewGameObject("Unit");
            ConfigureUnit(gameObject, groundY);
            var motor = gameObject.AddComponent<UnitMotorDriver>();
            motor.Initialize(MotorSettings.Default);
            Settle(motor);
            return motor;
        }

        private EmberKitDriver CreateEmber(float groundY, out UnitMotorDriver motor, out EmberKit kit)
        {
            var gameObject = objects.NewGameObject("Ember");
            ConfigureUnit(gameObject, groundY);
            motor = gameObject.AddComponent<UnitMotorDriver>();
            motor.Initialize(MotorSettings.Default);
            var driver = gameObject.AddComponent<EmberKitDriver>();
            kit = CreateKit();
            driver.Bind(kit, motor);
            Settle(motor);
            return driver;
        }

        private static void ConfigureUnit(GameObject gameObject, float groundY)
        {
            // 캡슐 바닥이 땅보다 조금 위(0.05)에 오게 둔다. 원점은 캡슐 바닥보다 접촉 여유만큼 아래다.
            gameObject.transform.position = new Vector3(0f, groundY + 0.05f - Skin, 0f);
            var controller = gameObject.AddComponent<CharacterController>();
            controller.radius = Radius;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.3f;
            controller.skinWidth = Skin;
            controller.slopeLimit = 45f;
        }

        private static void Settle(UnitMotorDriver motor)
        {
            Physics.SyncTransforms();
            for (var i = 0; i < 3; i++)
            {
                motor.Step(1f / 60f);
            }

            Assert.That(motor.IsGrounded, Is.True);
        }

        private EmberKit CreateKit()
        {
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var definition = new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, ChargeDuration), ChargeSpeed, 1f, 2f, 0.2f, 0,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                new AbilityDefinition(10f, 4f), 1.3f, 1.3f, 6f);
            return new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), definition,
                () => new List<Hero>());
        }

        private static void AssertFollowedStairs(Track log, UnitMotorDriver motor, string label)
        {
            var position = motor.transform.position;
            var info = label + ": " + log.Summary() + " end z=" + position.z.ToString("F3") + " y="
                + position.y.ToString("F3");
            TestContext.WriteLine(info);

            // 땅에 붙어 내려간다(매 프레임 접지). 계단 위로 뜨는 높이는 한 단 높이와 접촉 여유 안이다
            // (계단 모서리에 캡슐 아래 반구가 걸쳐 서므로 발밑 계단보다 한 단까지 높을 수 있다).
            Assert.That(log.Airborne, Is.Zero, info);
            Assert.That(log.MaxAbove, Is.LessThan(log.Rise + 0.1f), info);
            Assert.That(log.MinAbove, Is.GreaterThan(-0.05f), info);
            Assert.That(position.z, Is.GreaterThan(ChargeDistance - 0.1f), info);
        }

        // 프레임마다 위치와 접지를 모아 공중 프레임 수와 발밑 계단 위 높이(최대·최소)를 센다.
        private sealed class Track
        {
            private readonly float top;
            private readonly float run;
            public readonly float Rise;
            public int Frames;
            public int Airborne;
            public float MaxAbove = float.NegativeInfinity;
            public float MinAbove = float.PositiveInfinity;

            public Track(float top, float rise, float run)
            {
                this.top = top;
                Rise = rise;
                this.run = run;
            }

            public void Record(Vector3 position, bool grounded)
            {
                Frames++;
                Airborne += grounded ? 0 : 1;
                var above = HeightAboveStair(position);
                MaxAbove = Mathf.Max(MaxAbove, above);
                MinAbove = Mathf.Min(MinAbove, above);
            }

            // 발(원점. 캡슐 바닥보다 접촉 여유만큼 아래)이 발밑(캡슐 중심 아래) 계단 윗면보다 높은 만큼.
            public float HeightAboveStair(Vector3 position)
            {
                var ground = position.z < EdgeZ
                    ? top
                    : Mathf.Max(0f, top - (Mathf.FloorToInt((position.z - EdgeZ) / run) + 1) * Rise);
                return position.y - ground;
            }

            public string Summary()
            {
                return "frames=" + Frames + " airborne=" + Airborne + " maxAbove=" + MaxAbove.ToString("F3")
                    + " minAbove=" + MinAbove.ToString("F3");
            }
        }
    }
}
