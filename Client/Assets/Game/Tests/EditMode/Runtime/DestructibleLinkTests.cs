using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    public class DestructibleLinkTests
    {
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
        public void Broken_DisablesOwnAndChildCollidersAndRenderers_NewBindEnablesThem()
        {
            var link = CreateCrate(out var collider, out var renderer, out var childCollider);
            var crate = new Destructible(50);
            link.Bind(crate);
            Assert.That(collider.enabled && renderer.enabled && childCollider.enabled, Is.True);

            crate.TakeDamage(new DamageInfo(50, DamageKind.NormalAttack));

            Assert.That(collider.enabled, Is.False);
            Assert.That(renderer.enabled, Is.False);
            Assert.That(childCollider.enabled, Is.False);

            link.Bind(new Destructible(50));

            Assert.That(collider.enabled, Is.True);
            Assert.That(renderer.enabled, Is.True);
            Assert.That(childCollider.enabled, Is.True);
        }

        [Test]
        public void ChargeBreak_DisablesCollidersWithinTheSameCall()
        {
            var link = CreateCrate(out var collider, out _, out _);
            link.ResetNew();

            Assert.That(new ChargeBreaker(() => true).TryBreak(link.Destructible), Is.True);

            Assert.That(collider.enabled, Is.False);
        }

        [Test]
        public void OldDestructibleBrokenAfterRebind_DoesNothing()
        {
            var link = CreateCrate(out var collider, out _, out _);
            var old = new Destructible(50);
            link.Bind(old);
            link.Bind(new Destructible(50));

            old.Break();

            Assert.That(collider.enabled, Is.True);
        }

        [Test]
        public void BindAlreadyBroken_DisablesParts()
        {
            var link = CreateCrate(out var collider, out var renderer, out _);
            var broken = new Destructible(50);
            broken.Break();

            link.Bind(broken);

            Assert.That(collider.enabled || renderer.enabled, Is.False);
        }

        [Test]
        public void ResetNew_UsesInspectorHealth()
        {
            var link = CreateCrate(out _, out _, out _);
            FeedbackTestObjects.Set(link, "maxHealth", 70);

            link.ResetNew();

            Assert.That(link.Destructible.MaxHealth, Is.EqualTo(70));
            Assert.That(link.Damageable, Is.SameAs(link.Destructible));
        }

        [Test]
        public void ChildCollider_FindsDestructibleAsDamageable()
        {
            var link = CreateCrate(out _, out _, out var childCollider);
            link.ResetNew();

            Assert.That(UnitLink.TryGetDamageable(childCollider, out var damageable), Is.True);
            Assert.That(damageable, Is.SameAs(link.Destructible));
            Assert.That(damageable.Team, Is.EqualTo(Team.Environment));
        }

        [Test]
        public void BoundAndUnbound_Events()
        {
            var link = CreateCrate(out var collider, out _, out _);
            var events = new List<string>();
            link.Bound += l => events.Add("Bound " + (l.Destructible != null));
            link.Unbound += l => events.Add("Unbound " + (l.Destructible != null));

            link.Unbind();
            link.ResetNew();
            link.ResetNew();
            link.Destructible.Break();
            link.Unbind();
            link.Unbind();

            Assert.That(events, Is.EqualTo(new[] { "Bound True", "Bound True", "Unbound False" }));
            Assert.That(collider.enabled, Is.True);
        }

        private DestructibleLink CreateCrate(out BoxCollider collider, out MeshRenderer renderer,
            out Collider childCollider)
        {
            var gameObject = objects.NewGameObject("Crate");
            collider = gameObject.AddComponent<BoxCollider>();
            renderer = gameObject.AddComponent<MeshRenderer>();
            var child = objects.NewGameObject("Part");
            child.transform.SetParent(gameObject.transform, false);
            childCollider = child.AddComponent<SphereCollider>();
            return gameObject.AddComponent<DestructibleLink>();
        }
    }
}
