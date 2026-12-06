using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace Game.Enemies.Tests
{
    public class KnockbackTests
    {
        private static readonly Vector3 TargetPosition = new Vector3(100000f, 0f, 100000f);
        // 모터의 Update 없이 AddDisplacement로 넘긴 변위만 확인한다.
        private static readonly FieldInfo PendingDisplacement = typeof(UnitMotorDriver)
            .GetField("pendingDisplacement", BindingFlags.Instance | BindingFlags.NonPublic);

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

        [Test]
        public void Step_SplitsHorizontalDisplacementAndStopsAfterTotalDistance()
        {
            Knockback.Apply(unit, new Vector3(2f, 5f, 0f), 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            Assert.That(knockback, Is.Not.Null);
            AssertDisplacement(Vector3.zero);

            knockback.Step(0.05f);
            AssertDisplacement(Vector3.right * 0.375f);

            knockback.Step(0.3f);
            AssertDisplacement(Vector3.right * 1.5f);

            knockback.Step(0.3f);
            AssertDisplacement(Vector3.right * 1.5f);
        }

        [Test]
        public void Apply_WithZeroDuration_AddsAllDisplacementImmediately()
        {
            Knockback.Apply(unit, Vector3.back, 1.5f, 0f);

            AssertDisplacement(Vector3.back * 1.5f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Step_WhenUnitIsReplacedOrRemoved_DiscardsRemainingDisplacement(bool remove)
        {
            Knockback.Apply(unit, Vector3.forward, 1.5f, 0.2f);
            var knockback = motor.GetComponent<Knockback>();
            knockback.Step(0.1f);
            AssertDisplacement(Vector3.forward * 0.75f);
            motor.ResetMotion();

            if (remove)
            {
                unit.Remove();
            }
            else
            {
                link.Bind(CreateUnit(Team.Player, TargetPosition));
            }

            knockback.Step(0.2f);

            AssertDisplacement(Vector3.zero);
        }

        [TestCase(0f, 0f, 1.5f)]
        [TestCase(1f, 1.5f, 0f)]
        public void Explosion_PushesOutwardOrAlongThrowDirectionAtCenter(float offsetX, float pushX, float pushZ)
        {
            var impact = TargetPosition + Vector3.left * offsetX;
            var from = impact + Vector3.back * 12f;
            var attack = new Attack(CreateUnit(Team.Enemy, from), new AttackDefinition(10, 2.5f, 16f, 0, 0f));
            var settings = new RangedHarasserSettings(12f, 1.5f, 2f, 0.8f, 2f, 1.5f, 0.2f);
            var pool = CreateObject("Pool", Vector3.zero).AddComponent<PoolService>();
            var prefab = CreateObject("Projectile Prefab", from);
            prefab.AddComponent<EnemyProjectile>();
            var spawned = pool.Spawn(prefab, from, Quaternion.identity);
            created.Add(spawned);
            var projectile = spawned.GetComponent<EnemyProjectile>();
            Assert.That(attack.TryFire(), Is.True);
            projectile.Launch(attack, from, impact, settings.ProjectileFlightTime, settings, pool);

            projectile.Explode(new IDamageable[] { unit });
            var knockback = motor.GetComponent<Knockback>();
            Assert.That(knockback, Is.Not.Null);
            knockback.Step(0.2f);

            AssertDisplacement(new Vector3(pushX, 0f, pushZ));
        }

        private void AssertDisplacement(Vector3 expected)
        {
            Assert.That(PendingDisplacement, Is.Not.Null);
            var actual = (Vector3)PendingDisplacement.GetValue(motor);
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-5f));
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
