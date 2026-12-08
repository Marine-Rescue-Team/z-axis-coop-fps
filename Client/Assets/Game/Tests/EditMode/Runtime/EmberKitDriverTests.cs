using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    public class EmberKitDriverTests
    {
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

        [Test]
        public void Bind_RaisesKitChangedOnce_EvenWhenReplacing()
        {
            var driver = CreateDriver(out var motor);
            var raised = new List<EmberKit>();
            driver.KitChanged += d => raised.Add(d.Kit);
            var first = CreateKit();
            var second = CreateKit();

            driver.Bind(first, motor);
            driver.Bind(second, motor);

            Assert.That(raised, Is.EqualTo(new[] { first, second }));
        }

        [Test]
        public void Unbind_RaisesOnlyWhenBound_AfterKitIsNull()
        {
            var driver = CreateDriver(out var motor);
            var raised = new List<EmberKit>();
            driver.KitChanged += d => raised.Add(d.Kit);

            driver.Unbind();
            Assert.That(raised, Is.Empty);

            driver.Bind(CreateKit(), motor);
            raised.Clear();
            driver.Unbind();
            driver.Unbind();

            Assert.That(raised, Is.EqualTo(new EmberKit[] { null }));
            Assert.That(driver.Kit, Is.Null);
        }

        // ---- 돌진과 지형 (CharacterController 물리) ----
        // 시험용 돌진: 0.5초 동안 10m/s(5m), 한 프레임 0.02초에 0.2m. 끝까지 가면 25프레임 동안 돌진한다.

        private const float Frame = 0.02f;

        [Test]
        public void Charge_HeadOnWall_EndsEarly_EmberStaysInFrontOfWall()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);
            CreateBox("Wall", new Vector3(0f, 1f, 2f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit);

            // 벽 면 z=1.75. 엠버(반지름 0.4)는 약 7프레임 만에 닿고, 지속(25프레임)보다 일찍 끝난다.
            Assert.That(frames, Is.LessThan(15));
            Assert.That(motor.transform.position.z, Is.LessThan(1.75f - 0.4f + 0.01f));
            Assert.That(motor.transform.position.z, Is.GreaterThan(1f));
            // 재사용 대기는 벽에 막혀 끝난 그 순간부터 전체(5초)를 센다.
            var cooldown = kit.Hero.Abilities.Get(AbilitySlot.Skill1).CooldownRemaining;
            Assert.That(cooldown, Is.EqualTo(5f));
        }

        [Test]
        public void Charge_GlancingAlongWall_Slides_GoesFullDuration()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);

            // 오른쪽 벽 면 x=0.5. 엠버 몸(x 0.4까지)과 0.1m 떨어져 있고, 벽 쪽으로 20도 틀어 돌진해 70도로 스친다.
            CreateBox("Wall", new Vector3(1f, 1f, 3f), new Vector3(1f, 2f, 12f));
            Physics.SyncTransforms();

            var direction = new Vector3(Mathf.Sin(20f * Mathf.Deg2Rad), 0f, Mathf.Cos(20f * Mathf.Deg2Rad));
            Assert.That(driver.UseSkill1(direction), Is.True);
            var frames = RunWhileCharging(driver, motor, kit);

            Assert.That(frames, Is.GreaterThanOrEqualTo(25));
            Assert.That(motor.transform.position.x, Is.LessThan(0.15f));
            Assert.That(motor.transform.position.z, Is.GreaterThan(4f));
        }

        [Test]
        public void Charge_ClimbsStep_GoesFullDuration()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);

            // 높이 0.2m 턱(stepOffset 0.3 안). 앞면 z=1.5, 길게 이어진다.
            CreateBox("Step", new Vector3(0f, 0.1f, 4.5f), new Vector3(6f, 0.2f, 6f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit);

            Assert.That(frames, Is.GreaterThanOrEqualTo(25));
            Assert.That(motor.transform.position.y, Is.GreaterThan(0.15f));
            Assert.That(motor.transform.position.z, Is.GreaterThan(4f));
        }

        [Test]
        public void Charge_BlockedByLivingEnemy_DoesNotEnd()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);

            // 살아 있는 적의 몸(밀리지 않게 이동은 연결하지 않는다)과 그 뒤의 벽. 엠버는 적에 막히지만 벽에는 닿지 않는다.
            var enemy = objects.NewGameObject("Enemy");
            enemy.transform.position = new Vector3(0f, 0.05f, 1.5f);
            var capsule = enemy.AddComponent<CapsuleCollider>();
            capsule.radius = 0.4f;
            capsule.height = 2f;
            capsule.center = new Vector3(0f, 1f, 0f);
            enemy.AddComponent<UnitLink>().Bind(registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy,
                new System.Numerics.Vector3(0f, 0f, 1.5f)));
            CreateBox("Wall", new Vector3(0f, 1f, 2.15f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit);

            Assert.That(frames, Is.GreaterThanOrEqualTo(25));
            Assert.That(motor.transform.position.z, Is.LessThan(1.5f - 0.8f + 0.05f));
        }

        [Test]
        public void Charge_Crate_BreaksAndStopsThere_PushedEnemyKeepsSliding()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);
            var crate = objects.NewGameObject("Crate");
            crate.AddComponent<BoxCollider>();
            crate.transform.position = new Vector3(0f, 1f, 2f);
            var link = crate.AddComponent<DestructibleLink>();
            link.ResetNew();

            // 옆에 선 적(판정 반경 1m 안, 중심선에서 0.95m 오른쪽)은 첫 Tick에 공용 Knockback으로 밀린다(밀어내기 2m, 0.2초).
            // 방향은 돌진 방향(+Z)에서 오른쪽(+X)으로 기운 대각선이다(치우침 0.95, 최대 각도 30도).
            var enemy = objects.NewGameObject("Enemy");
            enemy.transform.position = new Vector3(0.95f, 0.05f, 0f);
            var enemyMotor = enemy.AddComponent<UnitMotorDriver>();
            var enemyController = enemy.GetComponent<CharacterController>();
            enemyController.radius = 0.4f;
            enemyController.height = 1.8f;
            enemyController.center = new Vector3(0f, 0.9f, 0f);
            var enemyUnit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy,
                new System.Numerics.Vector3(0.95f, 0.05f, 0f));
            enemy.AddComponent<UnitLink>().Bind(enemyUnit);
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            Knockback knockback = null;
            for (; frames < 40 && kit.IsCharging; frames++)
            {
                driver.Step(Frame);
                StepKnockback(enemy, ref knockback);
                motor.Step(Frame);
                enemyMotor.Step(Frame);
            }

            // 상자 면 z=1.5. 부서지고 엠버는 그 바로 앞에서 멈춘다.
            Assert.That(link.Destructible.IsBroken, Is.True);
            Assert.That(frames, Is.LessThan(10));
            Assert.That(motor.transform.position.z, Is.InRange(0.9f, 1.15f));

            // 멈춘 뒤에도 움직이지 않고, 먼저 밀린 적은 남은 밀어내기를 마저 간다.
            var stoppedAt = motor.transform.position.z;
            for (var i = 0; i < 20; i++)
            {
                driver.Step(Frame);
                StepKnockback(enemy, ref knockback);
                motor.Step(Frame);
                enemyMotor.Step(Frame);
            }

            Assert.That(knockback, Is.Not.Null);
            Assert.That(motor.transform.position.z, Is.EqualTo(stoppedAt).Within(0.01f));
            var expected = new Vector3(0.95f, 0f, 0f) + ExpectedPush(Vector3.forward, Vector3.right, 0.95f, 30f) * 2f;
            Assert.That(enemy.transform.position.x, Is.EqualTo(expected.x).Within(0.05f));
            Assert.That(enemy.transform.position.z, Is.EqualTo(expected.z).Within(0.05f));
            Assert.That(enemyUnit.IsStunned, Is.False);
        }

        // ---- 밀린 적이 막힐 때 (#127) ----
        // 엠버의 몸이 밀린 적에 부딪혀 결과를 흐리지 않게, 이 시험들은 엠버를 움직이지 않는다(판정은 Unit.Position 원점에서 한다).

        [Test]
        public void Push_IntoWall_ExtraDamageAndStunOnce()
        {
            var driver = CreateGroundedEmber(out _, out _, blockedDamage: 10);

            // 정면의 적(중심선 위, 0.8m 앞)은 앞으로 2m 밀리다 0.7m 앞의 벽(면 z=1.9)에 막힌다.
            CreateBox("Wall", new Vector3(0f, 1f, 2.15f), new Vector3(6f, 2f, 0.5f));
            var enemyUnit = CreateEnemy(new Vector3(0f, 0.05f, 0.8f), out var enemy, out var enemyMotor);
            Physics.SyncTransforms();
            var damaged = new List<int>();
            enemyUnit.Damaged += (_, damage) => damaged.Add(damage.Amount);

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            Knockback knockback = null;
            for (var i = 0; i < 30; i++)
            {
                driver.Step(Frame);
                StepKnockback(enemy, ref knockback);
                enemyMotor.Step(Frame);
            }

            // 돌진 피해(0)는 없고 막힌 추가 피해 10이 한 번, 기절은 아직 남아 있다(레지스트리 시간을 흘리지 않았다).
            Assert.That(damaged, Is.EqualTo(new[] { 10 }));
            Assert.That(enemyUnit.IsStunned, Is.True);
            Assert.That(enemy.transform.position.z, Is.LessThan(1.9f - 0.4f + 0.01f));
        }

        [Test]
        public void Push_IntoCrate_CrateBreaksAndEnemyStunned()
        {
            var driver = CreateGroundedEmber(out _, out _);
            var crate = objects.NewGameObject("Crate");
            crate.AddComponent<BoxCollider>();
            crate.transform.position = new Vector3(0f, 1f, 2.3f);
            crate.transform.localScale = new Vector3(1f, 2f, 0.6f);
            var link = crate.AddComponent<DestructibleLink>();
            link.ResetNew();
            var enemyUnit = CreateEnemy(new Vector3(0f, 0.05f, 0.8f), out var enemy, out var enemyMotor);
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            Knockback knockback = null;
            for (var i = 0; i < 30; i++)
            {
                driver.Step(Frame);
                StepKnockback(enemy, ref knockback);
                enemyMotor.Step(Frame);
            }

            Assert.That(link.Destructible.IsBroken, Is.True);
            Assert.That(enemyUnit.IsStunned, Is.True);
        }

        [Test]
        public void Push_Free_NotStunned_MovesOneDiagonalPush()
        {
            var driver = CreateGroundedEmber(out _, out _);
            var enemyUnit = CreateEnemy(new Vector3(-0.6f, 0.05f, 0.6f), out var enemy, out var enemyMotor);
            Physics.SyncTransforms();
            var start = enemy.transform.position;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            Knockback knockback = null;
            for (var i = 0; i < 30; i++)
            {
                driver.Step(Frame);
                StepKnockback(enemy, ref knockback);
                enemyMotor.Step(Frame);
            }

            Assert.That(enemyUnit.IsStunned, Is.False);
            var moved = enemy.transform.position - start;
            moved.y = 0f;
            var expected = ExpectedPush(Vector3.forward, Vector3.right, -0.6f, 30f) * 2f;
            Assert.That(moved.x, Is.EqualTo(expected.x).Within(0.05f));
            Assert.That(moved.z, Is.EqualTo(expected.z).Within(0.05f));
        }

        [Test]
        public void Push_IntoAnotherEnemy_NotStunned()
        {
            var driver = CreateGroundedEmber(out _, out _);

            // 밀리는 적 바로 앞에 판정 반경 밖의 다른 적(살아 있는 유닛의 몸)이 서 있다. 유닛에 막힌 것은 막힘이 아니다.
            var enemyUnit = CreateEnemy(new Vector3(0f, 0.05f, 0.8f), out var enemy, out var enemyMotor);
            var blockerUnit = CreateEnemy(new Vector3(0f, 0.05f, 1.75f), out _, out _);
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            Knockback knockback = null;
            for (var i = 0; i < 30; i++)
            {
                driver.Step(Frame);
                StepKnockback(enemy, ref knockback);
                enemyMotor.Step(Frame);
            }

            Assert.That(enemyUnit.IsStunned, Is.False);
            Assert.That(blockerUnit.IsStunned, Is.False);
        }

        // 밀린 적의 Knockback을 찾아(처음 밀릴 때 붙는다) EditMode에서 직접 Step한다.
        private static void StepKnockback(GameObject target, ref Knockback knockback)
        {
            if (knockback == null)
            {
                knockback = target.GetComponent<Knockback>();
            }

            if (knockback != null)
            {
                knockback.Step(Frame);
            }
        }

        private static Vector3 ExpectedPush(Vector3 forward, Vector3 right, float t, float maxAngle)
        {
            var radians = maxAngle * Mathf.Deg2Rad;
            return (forward * Mathf.Cos(radians) + right * (t * Mathf.Sin(radians))).normalized;
        }

        private Unit CreateEnemy(Vector3 position, out GameObject enemy, out UnitMotorDriver enemyMotor)
        {
            enemy = objects.NewGameObject("Enemy");
            enemy.transform.position = position;
            enemyMotor = enemy.AddComponent<UnitMotorDriver>();
            var enemyController = enemy.GetComponent<CharacterController>();
            enemyController.radius = 0.4f;
            enemyController.height = 1.8f;
            enemyController.center = new Vector3(0f, 0.9f, 0f);
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy, position.ToNumerics());
            enemy.AddComponent<UnitLink>().Bind(unit);
            return unit;
        }

        [Test]
        public void Jump_BlockedWhileCharging_AllowedAfter()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);
            Physics.SyncTransforms();
            motor.SetIntent(new MoveIntent(System.Numerics.Vector3.Zero, true));

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            for (var i = 0; i < 10; i++)
            {
                driver.Step(Frame);
                Assert.That(motor.JumpBlocked, Is.True);
                motor.Step(Frame);
                Assert.That(motor.Velocity.y, Is.LessThanOrEqualTo(0f), "frame " + i);
            }

            // 돌진이 끝나는 프레임에 뛰지 않도록 끝날 때까지는 누르지 않는다.
            motor.SetIntent(MoveIntent.None);
            RunWhileCharging(driver, motor, kit);
            Assert.That(kit.IsCharging, Is.False);
            Assert.That(motor.IsGrounded, Is.True);

            motor.SetIntent(new MoveIntent(System.Numerics.Vector3.Zero, true));
            driver.Step(Frame);
            Assert.That(motor.JumpBlocked, Is.False);
            motor.Step(Frame);
            Assert.That(motor.Velocity.y, Is.GreaterThan(0f));
        }

        [Test]
        public void Unbind_ClearsJumpBlocked()
        {
            var driver = CreateGroundedEmber(out var motor, out _);
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            driver.Step(Frame);
            Assert.That(motor.JumpBlocked, Is.True);

            driver.Unbind();

            Assert.That(motor.JumpBlocked, Is.False);
        }

        // ---- 실제 엠버 수치(0.4초, 20m/s)로 계단과 경사 ----

        [TestCase(0.2f, 0.35f, 60, TestName = "Stairs_Rise20_Tread35_60fps_FullCharge")]
        [TestCase(0.2f, 0.35f, 30, TestName = "Stairs_Rise20_Tread35_30fps_FullCharge")]
        [TestCase(0.15f, 0.3f, 60, TestName = "Stairs_Rise15_Tread30_60fps_FullCharge")]
        [TestCase(0.15f, 0.3f, 30, TestName = "Stairs_Rise15_Tread30_30fps_FullCharge")]
        [TestCase(0.2f, 0.25f, 60, TestName = "Stairs_Rise20_Tread25_60fps_FullCharge")]
        [TestCase(0.2f, 0.25f, 30, TestName = "Stairs_Rise20_Tread25_30fps_FullCharge")]
        [TestCase(0.25f, 0.3f, 60, TestName = "Stairs_Rise25_Tread30_60fps_FullCharge")]
        [TestCase(0.25f, 0.3f, 30, TestName = "Stairs_Rise25_Tread30_30fps_FullCharge")]
        public void Charge_UpStairs_RealSpeed_GoesFullDuration(float rise, float tread, int fps)
        {
            var driver = CreateGroundedEmber(out var motor, out var kit, 20f, 0.4f);

            // 첫 계단 앞면 z=1.0. 돌진 8m를 다 올라가도 남도록 길게 쌓는다.
            const float firstZ = 1f;
            var count = Mathf.CeilToInt(10f / tread);
            for (var i = 0; i < count; i++)
            {
                var height = (i + 1) * rise;
                CreateBox("Stair" + i, new Vector3(0f, height * 0.5f, firstZ + (i + 0.5f) * tread),
                    new Vector3(6f, height, tread));
            }

            Physics.SyncTransforms();

            var dt = 1f / fps;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit, dt);

            var position = motor.transform.position;
            var info = "z=" + position.z + " y=" + position.y;
            // 지속(0.4초) 동안 끝나지 않는다. 부동소수점 때문에 마지막 남은 아주 짧은 시간으로 한 프레임 더 갈 수 있다.
            Assert.That(frames, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(0.4f / dt)), info);

            // 30fps(한 프레임 0.67m)에서도 이동을 나눠 옮겨(#104) 돌진 거리(8m)를 다 오른다.
            // 올라간 높이는 지나간 계단 수와 맞는다(계단 위에 서 있다). 가파른 계단에서는 캡슐 아래 반구(반지름 0.4)가
            // 앞 계단 모서리에 걸쳐 서므로, 발밑 계단 높이부터 캡슐 앞끝 아래 계단 높이(접촉 여유만큼 더)까지를 본다.
            TestContext.WriteLine(fps + "fps rise " + rise + " tread " + tread + ": " + info);
            Assert.That(position.z, Is.GreaterThan(7.9f), info);
            var under = (Mathf.FloorToInt((position.z - firstZ) / tread) + 1) * rise;
            var front = (Mathf.FloorToInt((position.z + 0.4f - firstZ) / tread) + 1) * rise;
            Assert.That(position.y, Is.InRange(under - 0.05f, front + 0.1f), info);
        }

        [TestCase(0.25f, 0.03f, false, 60, TestName = "ThinCurb_25cmTall_3cmThick_ClimbsFullCharge")]
        [TestCase(0.25f, 0.3f, false, 60, TestName = "Curb_25cmTall_30cmThick_ClimbsFullCharge")]
        [TestCase(0.45f, 0.3f, true, 60, TestName = "LowWall_45cm_ChargeEnds")]
        [TestCase(1.0f, 0.03f, true, 60, TestName = "ThinRailing_1m_3cmThick_ChargeEnds")]
        [TestCase(2.0f, 0.5f, true, 60, TestName = "TallWall_ChargeEnds")]
        [TestCase(0.25f, 0.03f, false, 30, TestName = "ThinCurb_25cmTall_3cmThick_30fps_ClimbsFullCharge")]
        [TestCase(0.25f, 0.3f, false, 30, TestName = "Curb_25cmTall_30cmThick_30fps_ClimbsFullCharge")]
        [TestCase(0.45f, 0.3f, true, 30, TestName = "LowWall_45cm_30fps_ChargeEnds")]
        [TestCase(1.0f, 0.03f, true, 30, TestName = "ThinRailing_1m_3cmThick_30fps_ChargeEnds")]
        [TestCase(2.0f, 0.5f, true, 30, TestName = "TallWall_30fps_ChargeEnds")]
        public void Charge_IntoObstacle_RealSpeed(float height, float thickness, bool ends, int fps)
        {
            var driver = CreateGroundedEmber(out var motor, out var kit, 20f, 0.4f);

            // 앞면 z=1.5인 가로막이. stepOffset은 0.3m.
            CreateBox("Obstacle", new Vector3(0f, height * 0.5f, 1.5f + thickness * 0.5f),
                new Vector3(6f, height, thickness));
            Physics.SyncTransforms();

            var dt = 1f / fps;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit, dt);

            var position = motor.transform.position;
            var info = fps + "fps frames=" + frames + " z=" + position.z + " y=" + position.y;
            TestContext.WriteLine(info);
            if (ends)
            {
                // 지속(0.4초)의 절반보다 일찍 끝난다.
                Assert.That(frames, Is.LessThan(Mathf.RoundToInt(0.2f / dt)), info);
                Assert.That(position.z, Is.LessThan(1.5f), info);
            }
            else
            {
                Assert.That(frames, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(0.4f / dt)), info);
                Assert.That(position.z, Is.GreaterThan(7f), info);
            }
        }

        [TestCase(60f, true, TestName = "Slope60_HeadOn_ChargeEnds")]
        [TestCase(30f, false, TestName = "Slope30_Walkable_ClimbsFullCharge")]
        public void Charge_IntoSlope_RealSpeed(float angle, bool ends)
        {
            var driver = CreateGroundedEmber(out var motor, out var kit, 20f, 0.4f);

            // 앞쪽(+Z)으로 angle만큼 올라가는 경사. 윗면이 z=1.5에서 바닥(y=0)과 만난다.
            var normal = new Vector3(0f, Mathf.Cos(angle * Mathf.Deg2Rad), -Mathf.Sin(angle * Mathf.Deg2Rad));
            var slope = objects.NewGameObject("Slope");
            slope.AddComponent<BoxCollider>();
            slope.transform.localScale = new Vector3(6f, 1f, 30f);
            slope.transform.rotation = Quaternion.Euler(-angle, 0f, 0f);
            slope.transform.position = new Vector3(0f, 0f, 1.5f) - normal * 0.5f;
            Physics.SyncTransforms();

            var dt = 1f / 60f;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit, dt);

            var position = motor.transform.position;
            var info = "frames=" + frames + " z=" + position.z + " y=" + position.y;
            if (ends)
            {
                // 경사 앞(약 1m 남짓 가서 닿는다)에서 지속(24프레임)보다 일찍 끝난다.
                Assert.That(frames, Is.LessThan(12), info);
                Assert.That(position.z, Is.LessThan(1.5f), info);
            }
            else
            {
                Assert.That(frames, Is.GreaterThanOrEqualTo(24), info);
                Assert.That(position.y, Is.GreaterThan(2f), info);
            }
        }

        // 돌진이 끝날 때까지 프레임을 돌리고, 돌진 중이던 프레임 수를 돌려준다.
        private static int RunWhileCharging(EmberKitDriver driver, UnitMotorDriver motor, EmberKit kit,
            float dt = Frame)
        {
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                driver.Step(dt);
                motor.Step(dt);
            }

            return frames;
        }

        // 바닥 위에 선 엠버. 연결까지 마치고, 몇 프레임 돌려 땅에 붙인다.
        private EmberKitDriver CreateGroundedEmber(out UnitMotorDriver motor, out EmberKit kit,
            float chargeSpeed = 10f, float chargeDuration = 0.5f, int blockedDamage = 0)
        {
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            var driver = CreateDriver(out motor);
            var controller = motor.GetComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            motor.transform.position = new Vector3(0f, 0.05f, 0f);
            motor.Initialize(MotorSettings.Default);
            kit = CreateKit(chargeSpeed, chargeDuration, blockedDamage);
            driver.Bind(kit, motor);
            Physics.SyncTransforms();
            for (var i = 0; i < 3; i++)
            {
                motor.Step(Frame);
            }

            Assert.That(motor.IsGrounded, Is.True);
            return driver;
        }

        private void CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = objects.NewGameObject(name);
            box.AddComponent<BoxCollider>();
            box.transform.position = position;
            box.transform.localScale = size;
        }

        private EmberKitDriver CreateDriver(out UnitMotorDriver motor)
        {
            var gameObject = objects.NewGameObject("Player");
            motor = gameObject.AddComponent<UnitMotorDriver>();
            return gameObject.AddComponent<EmberKitDriver>();
        }

        private EmberKit CreateKit(float chargeSpeed = 10f, float chargeDuration = 0.5f, int blockedDamage = 0)
        {
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var definition = new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, chargeDuration), chargeSpeed, 1f, 2f, 0.2f, 0,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                new AbilityDefinition(10f, 4f), 1.3f, 1.3f, 6f, 45f, 30f, blockedDamage, 2f);
            return new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), definition,
                () => new List<Hero>());
        }
    }
}
