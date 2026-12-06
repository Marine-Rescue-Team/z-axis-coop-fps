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

            driver.Bind(first, motor, _ => null);
            driver.Bind(second, motor, _ => null);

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

            driver.Bind(CreateKit(), motor, _ => null);
            raised.Clear();
            driver.Unbind();
            driver.Unbind();

            Assert.That(raised, Is.EqualTo(new EmberKit[] { null }));
            Assert.That(driver.Kit, Is.Null);
        }

        private EmberKitDriver CreateDriver(out UnitMotorDriver motor)
        {
            var gameObject = objects.NewGameObject("Player");
            motor = gameObject.AddComponent<UnitMotorDriver>();
            return gameObject.AddComponent<EmberKitDriver>();
        }

        private EmberKit CreateKit()
        {
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var definition = new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, 0.5f), 10f, 1f, 2f, 0.2f, 0,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                new AbilityDefinition(10f, 4f), 1.3f, 1.3f, 6f);
            return new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), definition,
                () => new List<Hero>());
        }
    }
}
