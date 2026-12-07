using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    public class KnockbackTests
    {
        private static readonly Vector3 TargetPosition = new Vector3(100000f, 0f, 100000f);
        // 모터의 Update 없이 AddDisplacement로 넘긴 변위만 확인한다.
        private static readonly FieldInfo PendingDisplacement = typeof(UnitMotorDriver)
            .GetField("pendingDisplacement", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo KnockbackUnit = typeof(Knockback)
            .GetField("unit", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;
        private UnitLink link;
        private UnitMotorDriver motor;
        private Unit unit;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            var target = CreateObject("Target", TargetPosition);
            motor = target.AddComponent<UnitMotorDriver>();
            link = target.AddComponent<UnitLink>();
            unit = CreateUnit(Team.Player, TargetPosition);
            link.Bind(unit);
        }

        [TearDown]
        public void TearDown()
        {
            link.Unbind();
            for (var i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null)
                {
                    Object.DestroyImmediate(created[i]);
                }
            }

            created.Clear();
        }

        [TestCase(Team.Player)]
        [TestCase(Team.Enemy)]
        public void Apply_PushesUnitOfAnyTeam(Team team)
        {
            var target = CreateUnit(team, TargetPosition);
            link.Bind(target);

            Assert.That(Knockback.Apply(target, Vector3.left * 2f, 0.2f), Is.True);
            motor.GetComponent<Knockback>().Step(0.2f);

            AssertDisplacement(Vector3.left * 2f);
        }

        [Test]
        public void Step_SplitsHorizontalDisplacementAndStopsAfterTotalDisplacement()
        {
            Assert.That(Knockback.Apply(unit, new Vector3(1.5f, 5f, 0f), 0.2f), Is.True);
            var knockback = motor.GetComponent<Knockback>();
            Assert.That(knockback, Is.Not.Null);
            AssertDisplacement(Vector3.zero);

            knockback.Step(0.05f);
            AssertDisplacement(Vector3.right * 0.375f);

            knockback.Step(0.3f);
            AssertDisplacement(Vector3.right * 1.5f);
            Assert.That(KnockbackUnit.GetValue(knockback), Is.Null);

            knockback.Step(0.3f);
            AssertDisplacement(Vector3.right * 1.5f);
        }

        [Test]
        public void Step_WithZeroDuration_AddsAllDisplacementAtFirstStep()
        {
            Assert.That(Knockback.Apply(unit, Vector3.back * 1.5f, 0f), Is.True);
            var knockback = motor.GetComponent<Knockback>();
            AssertDisplacement(Vector3.zero);

            knockback.Step(0.05f);
            AssertDisplacement(Vector3.back * 1.5f);

            knockback.Step(0.05f);
            AssertDisplacement(Vector3.back * 1.5f);
        }

        [TestCase(0f)]
        [TestCase(0.2f)]
        public void Step_WhenUnitIsReplacedBeforeFirstStep_DoesNotPushNewUnit(float duration)
        {
            Knockback.Apply(unit, Vector3.forward * 1.5f, duration);
            var knockback = motor.GetComponent<Knockback>();
            link.Bind(CreateUnit(Team.Player, TargetPosition));

            knockback.Step(0.2f);

            AssertDisplacement(Vector3.zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Step_WhenUnitIsReplacedOrRemoved_DiscardsRemainingDisplacement(bool remove)
        {
            Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            knockback.Step(0.1f);
            AssertDisplacement(Vector3.forward * 0.75f);

            if (remove)
            {
                unit.Remove();
            }
            else
            {
                link.Bind(CreateUnit(Team.Player, TargetPosition));
            }

            knockback.Step(0.2f);

            // 이미 모터에 넘긴 첫 스텝분만 남는다.
            AssertDisplacement(Vector3.forward * 0.75f);
        }

        [Test]
        public void Apply_WhenUnitIsDowned_DoesNotQueueDisplacement()
        {
            unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));

            Assert.That(Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f), Is.False);

            Assert.That(motor.GetComponent<Knockback>(), Is.Null);
            AssertDisplacement(Vector3.zero);
        }

        [Test]
        public void Apply_WithoutMotor_ReturnsFalse()
        {
            var other = CreateUnit(Team.Enemy, TargetPosition);
            var otherObject = CreateObject("No Motor", TargetPosition);
            otherObject.AddComponent<UnitLink>().Bind(other);

            Assert.That(Knockback.Apply(other, Vector3.forward * 1.5f, 0.2f), Is.False);
            Assert.That(otherObject.GetComponent<Knockback>(), Is.Null);
            otherObject.GetComponent<UnitLink>().Unbind();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Step_WhenUnitIsDownedAndRevived_DoesNotResumePush(bool reviveDuringDamage)
        {
            Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            knockback.Step(0.1f);
            AssertDisplacement(Vector3.forward * 0.75f);

            if (reviveDuringDamage)
            {
                unit.Damaged += (target, _) => target.Revive(target.Position, target.MaxHealth);
            }

            unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
            if (!reviveDuringDamage)
            {
                Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
                knockback.Step(0.1f);
                AssertDisplacement(Vector3.forward * 0.75f);
                Assert.That(unit.Revive(unit.Position, unit.MaxHealth), Is.True);
            }

            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Alive));
            knockback.Step(0.2f);

            AssertDisplacement(Vector3.zero);
            Assert.That(KnockbackUnit.GetValue(knockback), Is.Null);
        }

        [TestCase(float.NaN, 1f)]
        [TestCase(float.PositiveInfinity, 1f)]
        [TestCase(1f, float.NegativeInfinity)]
        [TestCase(float.MaxValue, 1f)]
        [TestCase(0f, 0f)]
        public void Apply_WithInvalidOrZeroHorizontalDisplacement_IgnoresPush(float x, float z)
        {
            // Y만 있는 변위도 수평으로는 0이다. float.MaxValue는 성분은 유한해도 제곱 길이가 무한대다.
            Assert.That(Knockback.Apply(unit, new Vector3(x, 3f, z), 0f), Is.False);

            Assert.That(motor.GetComponent<Knockback>(), Is.Null);
            AssertDisplacement(Vector3.zero);
        }

        [Test]
        public void Apply_WithTinyNonZeroDisplacement_Pushes()
        {
            // Vector3의 근사 비교(==)로는 0으로 보이는 크기다.
            var tiny = new Vector3(1e-6f, 0f, 0f);
            Assert.That(tiny == Vector3.zero, Is.True);

            Assert.That(Knockback.Apply(unit, tiny, 0f), Is.True);
            motor.GetComponent<Knockback>().Step(0.05f);

            var actual = (Vector3)PendingDisplacement.GetValue(motor);
            Assert.That(actual.x, Is.EqualTo(1e-6f));
        }

        [Test]
        public void Apply_WhenObjectIsInactive_ReturnsFalseAndLeavesNothing()
        {
            link.gameObject.SetActive(false);

            Assert.That(Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f), Is.False);

            Assert.That(motor.GetComponent<Knockback>(), Is.Null);
            AssertNotSubscribed(null);
        }

        [Test]
        public void Apply_WhenMotorIsDisabled_ReturnsFalseAndLeavesNothing()
        {
            motor.enabled = false;

            Assert.That(Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f), Is.False);

            Assert.That(motor.GetComponent<Knockback>(), Is.Null);
            AssertNotSubscribed(null);
        }

        [Test]
        public void Apply_WhenKnockbackIsDisabled_ReturnsFalseAndLeavesNothing()
        {
            var knockback = link.gameObject.AddComponent<Knockback>();
            knockback.enabled = false;

            Assert.That(Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f), Is.False);

            Assert.That(KnockbackUnit.GetValue(knockback), Is.Null);
            AssertNotSubscribed(knockback);
            knockback.enabled = true;
            knockback.Step(0.2f);
            AssertDisplacement(Vector3.zero);
        }

        [Test]
        public void Step_WhenMotorIsDisabledDuringPush_DiscardsRemainingDisplacement()
        {
            Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            knockback.Step(0.1f);
            AssertDisplacement(Vector3.forward * 0.75f);

            motor.enabled = false;
            knockback.Step(0.05f);

            Assert.That(KnockbackUnit.GetValue(knockback), Is.Null);
            AssertNotSubscribed(knockback);
            motor.enabled = true;
            knockback.Step(0.2f);
            // 꺼진 동안 쌓이지 않았고, 켜진 뒤에도 남은 밀어내기가 들어오지 않는다.
            AssertDisplacement(Vector3.forward * 0.75f);
        }

        [Test]
        public void Remove_DuringPush_ClearsImmediately()
        {
            Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            knockback.Step(0.1f);

            unit.Remove();

            Assert.That(KnockbackUnit.GetValue(knockback), Is.Null);
            AssertNotSubscribed(knockback);
        }

        [Test]
        public void Unbind_ThenRebindSameUnit_DoesNotResumePush()
        {
            Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            knockback.Step(0.1f);
            AssertDisplacement(Vector3.forward * 0.75f);

            link.Unbind();
            Assert.That(KnockbackUnit.GetValue(knockback), Is.Null);
            AssertNotSubscribed(knockback);
            link.Bind(unit);
            knockback.Step(0.2f);

            AssertDisplacement(Vector3.forward * 0.75f);
        }

        [Test]
        public void ClearPushes_DiscardsPushesAndAllSubscriptions()
        {
            Knockback.Apply(unit, Vector3.forward * 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            Assert.That(SubscribedEvents(knockback), Is.EquivalentTo(new[] { "Downed", "Revived", "Removed", "Unbound" }));

            // OnDisable·OnDestroy가 부르는 정리를 EditMode에서 직접 부른다.
            knockback.ClearPushes();

            Assert.That(KnockbackUnit.GetValue(knockback), Is.Null);
            AssertNotSubscribed(knockback);
            knockback.Step(0.2f);
            AssertDisplacement(Vector3.zero);
        }

        [TestCase(-0.1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void Apply_WithInvalidDuration_IgnoresPush(float duration)
        {
            Assert.That(Knockback.Apply(unit, Vector3.forward * 1.5f, duration), Is.False);

            Assert.That(motor.GetComponent<Knockback>(), Is.Null);
            AssertDisplacement(Vector3.zero);
        }

        [Test]
        public void Step_WithOverlappingPushes_AddsBothDisplacements()
        {
            Knockback.Apply(unit, Vector3.right * 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            knockback.Step(0.1f);
            Knockback.Apply(unit, Vector3.forward * 2f, 0.4f);
            knockback.Step(0.1f);

            AssertDisplacement(Vector3.right * 1.5f + Vector3.forward * 0.5f);

            knockback.Step(0.5f);

            AssertDisplacement(Vector3.right * 1.5f + Vector3.forward * 2f);
        }

        private void AssertDisplacement(Vector3 expected)
        {
            Assert.That(PendingDisplacement, Is.Not.Null);
            var actual = (Vector3)PendingDisplacement.GetValue(motor);
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-5f));
        }

        // knockback이 null이면 어떤 Knockback이든 남은 구독이 없는지 본다.
        private void AssertNotSubscribed(Knockback knockback)
        {
            Assert.That(SubscribedEvents(knockback), Is.Empty);
        }

        // 유닛의 Downed·Revived·Removed와 오브젝트의 Unbound 중 knockback(null이면 아무 Knockback)이 듣고 있는 이벤트 이름.
        private List<string> SubscribedEvents(Knockback knockback)
        {
            var found = new List<string>();
            foreach (var (source, name) in new (object, string)[]
                     {
                         (unit, "Downed"), (unit, "Revived"), (unit, "Removed"), (link, "Unbound"),
                     })
            {
                var field = source.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(field, Is.Not.Null, name);
                var handler = (System.Delegate)field.GetValue(source);
                if (handler == null)
                {
                    continue;
                }

                foreach (var listener in handler.GetInvocationList())
                {
                    if (listener.Target is Knockback target && (knockback == null || target == knockback))
                    {
                        found.Add(name);
                        break;
                    }
                }
            }

            return found;
        }

        private Unit CreateUnit(Team team, Vector3 position)
        {
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            return registry.Create(definition, team, position.ToNumerics());
        }

        private GameObject CreateObject(string name, Vector3 position)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.position = position;
            created.Add(gameObject);
            return gameObject;
        }
    }
}
