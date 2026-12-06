using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    public class ChargeSweepTests
    {
        private sealed class TestCharge : ICharge
        {
            public bool Charging = true;

            public bool IsCharging => Charging;
            public System.Numerics.Vector3 ChargeDirection => System.Numerics.Vector3.UnitZ;
            public System.Numerics.Vector3 ChargeStep { get; set; }
            public ChargeBreaker Breaker { get; }

            public TestCharge()
            {
                Breaker = new ChargeBreaker(() => Charging);
            }
        }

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

        [Test]
        public void CratesWithinStepPlusSkin_AreBroken_FartherOrOtherCollidersAreNot()
        {
            var controller = CreateController();
            var near = CreateCrate(new Vector3(0f, 1f, 1.2f));
            var touching = CreateCrate(new Vector3(0.6f, 1f, 1.0f));
            var far = CreateCrate(new Vector3(0f, 1f, 3f));
            var wall = objects.NewGameObject("Wall");
            wall.AddComponent<BoxCollider>();
            wall.transform.position = new Vector3(-0.6f, 1f, 1.1f);
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f) };

            var broken = new ChargeSweep().BeforeMove(charge, controller);

            Assert.That(broken, Is.EqualTo(2));
            Assert.That(near.Destructible.IsBroken, Is.True);
            Assert.That(touching.Destructible.IsBroken, Is.True);
            Assert.That(far.Destructible.IsBroken, Is.False);
            Assert.That(near.GetComponent<Collider>().enabled, Is.False);
        }

        [Test]
        public void NoStep_NotCharging_OrNoController_BreaksNothing()
        {
            var controller = CreateController();
            var crate = CreateCrate(new Vector3(0f, 1f, 1.1f));
            Physics.SyncTransforms();
            var charge = new TestCharge();

            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.Zero);

            charge.ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f);
            Assert.That(new ChargeSweep().BeforeMove(charge, null), Is.Zero);

            charge.Charging = false;
            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.Zero);
            Assert.That(crate.Destructible.IsBroken, Is.False);
        }

        [Test]
        public void DownedEnemyAhead_ColliderOffWhileCharging_AliveEnemyUntouched()
        {
            var controller = CreateController();
            var registry = new UnitRegistry();
            var downed = CreateEnemy(registry, new Vector3(0f, 0f, 0.9f), out var downedCollider);
            var alive = CreateEnemy(registry, new Vector3(0.5f, 0f, 1.0f), out var aliveCollider);
            downed.TakeDamage(new DamageInfo(downed.CurrentHealth, DamageKind.NormalAttack));
            Physics.SyncTransforms();
            var sweep = new ChargeSweep();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f) };

            Assert.That(sweep.BeforeMove(charge, controller), Is.Zero);

            Assert.That(sweep.PassedCount, Is.EqualTo(1));
            Assert.That(downedCollider.enabled, Is.False);
            Assert.That(aliveCollider.enabled, Is.True);
            Assert.That(downed.State, Is.EqualTo(UnitLifeState.Downed));

            // 같은 쌍을 다시 넣지 않는다.
            sweep.BeforeMove(charge, controller);
            Assert.That(sweep.PassedCount, Is.EqualTo(1));
        }

        [Test]
        public void ChargeEndsWhileOverlappingDowned_StaysOffUntilSeparated()
        {
            var controller = CreateController();
            var registry = new UnitRegistry();
            var downed = CreateEnemy(registry, new Vector3(0f, 0f, 0.3f), out var downedCollider);
            downed.TakeDamage(new DamageInfo(downed.CurrentHealth, DamageKind.NormalAttack));
            Physics.SyncTransforms();
            var sweep = new ChargeSweep();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f) };
            sweep.BeforeMove(charge, controller);
            Assert.That(sweep.PassedCount, Is.EqualTo(1));

            // 돌진이 끝났지만 겹쳐 있다.
            charge.ChargeStep = System.Numerics.Vector3.Zero;
            sweep.BeforeMove(charge, controller);
            Assert.That(downedCollider.enabled, Is.False);

            // 걸어서 빠져나왔다.
            controller.transform.position = new Vector3(0f, 0f, -3f);
            Physics.SyncTransforms();
            sweep.BeforeMove(charge, controller);
            Assert.That(sweep.PassedCount, Is.Zero);
            Assert.That(downedCollider.enabled, Is.True);
        }

        [Test]
        public void DownedEnemyRevivedDuringCharge_ColliderBackWhenNotOverlapping()
        {
            var controller = CreateController();
            var registry = new UnitRegistry();
            var enemy = CreateEnemy(registry, new Vector3(0f, 0f, 1.0f), out var enemyCollider);
            enemy.TakeDamage(new DamageInfo(enemy.CurrentHealth, DamageKind.NormalAttack));
            Physics.SyncTransforms();
            var sweep = new ChargeSweep();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f) };
            sweep.BeforeMove(charge, controller);
            Assert.That(sweep.PassedCount, Is.EqualTo(1));

            Assert.That(registry.Revive(enemy), Is.True);
            sweep.BeforeMove(charge, controller);

            Assert.That(enemyCollider.enabled, Is.True);
            Assert.That(sweep.PassedCount, Is.Zero);
        }

        [Test]
        public void RestoreAll_RestoresEvenWhenOverlapping()
        {
            var controller = CreateController();
            var registry = new UnitRegistry();
            var downed = CreateEnemy(registry, new Vector3(0f, 0f, 0.3f), out var downedCollider);
            downed.TakeDamage(new DamageInfo(downed.CurrentHealth, DamageKind.NormalAttack));
            Physics.SyncTransforms();
            var sweep = new ChargeSweep();
            sweep.BeforeMove(new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f) }, controller);

            sweep.RestoreAll();

            Assert.That(sweep.PassedCount, Is.Zero);
            Assert.That(downedCollider.enabled, Is.True);
        }

        [Test]
        public void DownedEnemyWithController_MotorOffTogether_BackAfterCharge()
        {
            var controller = CreateController();
            var registry = new UnitRegistry();
            var gameObject = objects.NewGameObject("EnemyCC");
            gameObject.transform.position = new Vector3(0f, 0f, 1.0f);
            var motor = gameObject.AddComponent<UnitMotorDriver>();
            var enemyController = gameObject.GetComponent<CharacterController>();
            enemyController.center = new Vector3(0f, 1f, 0f);
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy,
                new System.Numerics.Vector3(0f, 0f, 1f));
            gameObject.AddComponent<UnitLink>().Bind(unit);
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
            Physics.SyncTransforms();
            var sweep = new ChargeSweep();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f) };

            sweep.BeforeMove(charge, controller);
            Assert.That(enemyController.enabled, Is.False);
            Assert.That(motor.enabled, Is.False);

            charge.ChargeStep = System.Numerics.Vector3.Zero;
            sweep.BeforeMove(charge, controller);
            Assert.That(enemyController.enabled, Is.True);
            Assert.That(motor.enabled, Is.True);
        }

        private Unit CreateEnemy(UnitRegistry registry, Vector3 position, out Collider collider)
        {
            var gameObject = objects.NewGameObject("Enemy");
            gameObject.transform.position = position;
            var capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = 0.4f;
            capsule.height = 2f;
            capsule.center = new Vector3(0f, 1f, 0f);
            collider = capsule;
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy,
                new System.Numerics.Vector3(position.x, position.y, position.z));
            gameObject.AddComponent<UnitLink>().Bind(unit);
            return unit;
        }

        private CharacterController CreateController()
        {
            var gameObject = objects.NewGameObject("Ember");
            var controller = gameObject.AddComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            return controller;
        }

        private DestructibleLink CreateCrate(Vector3 position)
        {
            var gameObject = objects.NewGameObject("Crate");
            gameObject.AddComponent<BoxCollider>();
            gameObject.transform.position = position;
            var link = gameObject.AddComponent<DestructibleLink>();
            link.ResetNew();
            return link;
        }
    }
}
