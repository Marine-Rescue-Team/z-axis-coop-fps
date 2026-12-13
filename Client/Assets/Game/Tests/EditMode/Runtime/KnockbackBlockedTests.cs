using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 공용 Knockback의 막힘 알림(#127). 실제 CharacterController 충돌로 확인한다.
    /// 매 프레임 Knockback.Step(조각을 넣기 전에 살핀다) → UnitMotorDriver.Step(옮긴다) 순서로 돌린다(실행 순서 -5 → 0과 같다).
    /// </summary>
    public class KnockbackBlockedTests
    {
        private const float Frame = 0.02f;

        private FeedbackTestObjects objects;
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void IntoWall_ReportsWallOnce_AndEndsPush()
        {
            var wall = CreateBox("Wall", new Vector3(0f, 1f, 1.75f), new Vector3(6f, 2f, 0.5f));
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);
            var blockers = new List<Collider>();

            Assert.That(Knockback.Apply(unit, Vector3.forward * 3f, 0.3f, blockers.Add), Is.True);
            Run(target, motor, 40);

            // 면 z=1.5. 컨트롤러 반지름 0.4만큼 앞에서 멈추고, 한 번만 알린다.
            Assert.That(blockers, Is.EqualTo(new[] { wall.GetComponent<Collider>() }));
            Assert.That(target.transform.position.z, Is.InRange(0.9f, 1.11f));
            Assert.That(target.GetComponent<Knockback>().enabled, Is.True);
        }

        [Test]
        public void IntoWall_WithoutCallback_PushesAsBefore()
        {
            CreateBox("Wall", new Vector3(0f, 1f, 1.75f), new Vector3(6f, 2f, 0.5f));
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);

            Assert.That(Knockback.Apply(unit, Vector3.forward * 3f, 0.3f), Is.True);
            Run(target, motor, 40);

            Assert.That(target.transform.position.z, Is.InRange(0.9f, 1.11f));
        }

        [Test]
        public void IntoCrate_ReportsCrateCollider()
        {
            var crate = CreateBox("Crate", new Vector3(0.3f, 1f, 1.5f), new Vector3(1f, 2f, 1f));
            var link = crate.AddComponent<DestructibleLink>();
            link.ResetNew();
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);
            Collider reported = null;

            Assert.That(Knockback.Apply(unit, Vector3.forward * 2f, 0.25f, c => reported = c), Is.True);
            Run(target, motor, 30);

            Assert.That(reported, Is.SameAs(crate.GetComponent<Collider>()));
            Assert.That(reported.GetComponentInParent<DestructibleLink>(), Is.SameAs(link));
        }

        [Test]
        public void FreePush_NoReport_FullDistance()
        {
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);
            var reports = 0;

            Assert.That(Knockback.Apply(unit, new Vector3(0.5f, 0f, 0.866f), 0.25f, _ => reports++), Is.True);
            Run(target, motor, 30);

            Assert.That(reports, Is.Zero);
            Assert.That(target.transform.position.x, Is.EqualTo(0.5f).Within(0.02f));
            Assert.That(target.transform.position.z, Is.EqualTo(0.866f).Within(0.02f));
        }

        [Test]
        public void IntoAnotherUnit_NoReport()
        {
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);
            CreateTarget(new Vector3(0f, 0f, 1f), out _, out _);
            var reports = 0;

            Assert.That(Knockback.Apply(unit, Vector3.forward * 2f, 0.25f, _ => reports++), Is.True);
            Run(target, motor, 30);

            Assert.That(reports, Is.Zero);
        }

        [Test]
        public void IntoLowCurb_ClimbsWithoutReport()
        {
            // stepOffset(0.3)보다 낮은 턱은 막힘이 아니다.
            CreateBox("Curb", new Vector3(0f, 0.1f, 1f), new Vector3(6f, 0.2f, 0.4f));
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);
            var reports = 0;

            Assert.That(Knockback.Apply(unit, Vector3.forward * 2f, 0.25f, _ => reports++), Is.True);
            Run(target, motor, 30);

            Assert.That(reports, Is.Zero);
            Assert.That(target.transform.position.z, Is.GreaterThan(1.5f));
        }

        [Test]
        public void TriggerAndDisabledColliders_NoReport()
        {
            var trigger = CreateBox("Trigger", new Vector3(0f, 1f, 1f), new Vector3(6f, 2f, 0.3f));
            trigger.GetComponent<Collider>().isTrigger = true;
            var off = CreateBox("Off", new Vector3(0f, 1f, 1.5f), new Vector3(6f, 2f, 0.3f));
            off.GetComponent<Collider>().enabled = false;
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);
            var reports = 0;

            Assert.That(Knockback.Apply(unit, Vector3.forward * 2f, 0.25f, _ => reports++), Is.True);
            Run(target, motor, 30);

            Assert.That(reports, Is.Zero);
        }

        [Test]
        public void CallbackDownsUnit_ClearsWithoutError()
        {
            CreateBox("Wall", new Vector3(0f, 1f, 1.75f), new Vector3(6f, 2f, 0.5f));
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);
            var reports = 0;
            Assert.That(Knockback.Apply(unit, Vector3.forward * 3f, 0.3f, _ =>
            {
                reports++;
                unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.Skill));
            }), Is.True);

            // 같은 대상에 막힘 알림이 없는 밀어내기도 겹쳐 둔다. 쓰러지면 함께 버려진다.
            Assert.That(Knockback.Apply(unit, Vector3.forward * 3f, 0.3f), Is.True);
            Assert.DoesNotThrow(() => Run(target, motor, 40));

            Assert.That(reports, Is.EqualTo(1));
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
        }

        [Test]
        public void CallbackStartsNewPush_NewPushRuns()
        {
            CreateBox("Wall", new Vector3(0f, 1f, 1.75f), new Vector3(6f, 2f, 0.5f));
            var unit = CreateTarget(Vector3.zero, out var target, out var motor);
            var reports = 0;
            Assert.That(Knockback.Apply(unit, Vector3.forward * 3f, 0.3f, _ =>
            {
                reports++;
                Knockback.Apply(unit, Vector3.back * 1f, 0.1f);
            }), Is.True);

            Run(target, motor, 40);

            Assert.That(reports, Is.EqualTo(1));
            Assert.That(target.transform.position.z, Is.InRange(-0.1f, 0.2f));
        }

        private static void Run(GameObject target, UnitMotorDriver motor, int frames)
        {
            var knockback = target.GetComponent<Knockback>();
            for (var i = 0; i < frames; i++)
            {
                knockback.Step(Frame);
                motor.Step(Frame);
            }
        }

        private Unit CreateTarget(Vector3 position, out GameObject target, out UnitMotorDriver motor)
        {
            target = objects.NewGameObject("Target");
            target.transform.position = position + new Vector3(0f, 0.05f, 0f);
            motor = target.AddComponent<UnitMotorDriver>();
            var controller = target.GetComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            motor.Initialize(MotorSettings.Default);
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy, position.ToNumerics());
            target.AddComponent<UnitLink>().Bind(unit);
            Physics.SyncTransforms();
            for (var i = 0; i < 3; i++)
            {
                motor.Step(Frame);
            }

            return unit;
        }

        private GameObject CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = objects.NewGameObject(name);
            box.AddComponent<BoxCollider>();
            box.transform.position = position;
            box.transform.localScale = size;
            Physics.SyncTransforms();
            return box;
        }
    }
}
