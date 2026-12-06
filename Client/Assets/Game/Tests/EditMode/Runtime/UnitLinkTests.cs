using System;
using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Runtime.Tests
{
    public class UnitLinkTests
    {
        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in created)
            {
                if (gameObject != null)
                {
                    Object.DestroyImmediate(gameObject);
                }
            }

            created.Clear();
        }

        [Test]
        public void Bind_SetsUnitAndDamageable_AndRaisesBound()
        {
            var link = CreateLink("Link");
            var unit = CreateUnit();
            UnitLink raised = null;
            link.Bound += l => raised = l;

            link.Bind(unit);

            Assert.That(link.Unit, Is.SameAs(unit));
            Assert.That(link.Damageable, Is.SameAs(unit));
            Assert.That(raised, Is.SameAs(link));
        }

        [Test]
        public void Bind_CopiesObjectPositionToUnitImmediately()
        {
            var link = CreateLink("Link");
            link.transform.position = new Vector3(1f, 2f, 3f);
            var unit = CreateUnit();

            link.Bind(unit);

            Assert.That(unit.Position, Is.EqualTo(new System.Numerics.Vector3(1f, 2f, 3f)));
        }

        [Test]
        public void Bind_Null_Throws()
        {
            var link = CreateLink("Link");

            Assert.Throws<ArgumentNullException>(() => link.Bind(null));
        }

        [Test]
        public void Bind_RemovedUnit_ThrowsAndStaysUnbound()
        {
            var link = CreateLink("Link");
            var unit = CreateUnit();
            unit.Remove();

            Assert.Throws<ArgumentException>(() => link.Bind(unit));
            Assert.That(link.Unit, Is.Null);
        }

        [Test]
        public void Bind_AnotherUnit_UnbindsFirst()
        {
            var link = CreateLink("Link");
            var first = CreateUnit();
            var second = CreateUnit();
            link.Bind(first);
            var events = new List<string>();
            link.Unbound += l => events.Add("Unbound:" + (l.Unit == null ? "null" : "set"));
            link.Bound += l => events.Add("Bound:" + (l.Unit == second ? "second" : "other"));

            link.Bind(second);

            Assert.That(events, Is.EqualTo(new[] { "Unbound:null", "Bound:second" }));
            Assert.That(link.Unit, Is.SameAs(second));

            // 먼저 연결했던 유닛이 제거돼도 지금 연결에는 영향이 없다.
            first.Remove();
            Assert.That(link.Unit, Is.SameAs(second));
        }

        [Test]
        public void Bind_SameUnitAgain_DoesNothing()
        {
            var link = CreateLink("Link");
            var unit = CreateUnit();
            link.Bind(unit);
            var count = 0;
            link.Bound += _ => count++;
            link.Unbound += _ => count++;

            link.Bind(unit);

            Assert.That(count, Is.Zero);
            Assert.That(link.Unit, Is.SameAs(unit));
        }

        [Test]
        public void Unbind_ClearsUnit_AndRaisesUnboundOnce()
        {
            var link = CreateLink("Link");
            link.Bind(CreateUnit());
            var count = 0;
            link.Unbound += _ => count++;

            link.Unbind();
            link.Unbind();

            Assert.That(link.Unit, Is.Null);
            Assert.That(link.Damageable, Is.Null);
            Assert.That(count, Is.EqualTo(1));
        }

        [Test]
        public void UnitRemoved_Unbinds()
        {
            var link = CreateLink("Link");
            var unit = CreateUnit();
            link.Bind(unit);
            var count = 0;
            link.Unbound += _ => count++;

            unit.Remove();

            Assert.That(link.Unit, Is.Null);
            Assert.That(count, Is.EqualTo(1));
        }

        [Test]
        public void UnitRemovedAfterUnbind_DoesNotRaiseAgain()
        {
            var link = CreateLink("Link");
            var unit = CreateUnit();
            link.Bind(unit);
            link.Unbind();
            var count = 0;
            link.Unbound += _ => count++;

            unit.Remove();

            Assert.That(count, Is.Zero);
        }

        [Test]
        public void SyncPosition_CopiesObjectPositionToUnit()
        {
            var link = CreateLink("Link");
            var unit = CreateUnit();
            link.Bind(unit);
            link.transform.position = new Vector3(-4f, 0.5f, 7f);

            link.SyncPosition();

            Assert.That(unit.Position, Is.EqualTo(new System.Numerics.Vector3(-4f, 0.5f, 7f)));
        }

        [Test]
        public void SyncPosition_AfterUnbind_LeavesUnitAlone()
        {
            var link = CreateLink("Link");
            var unit = CreateUnit();
            link.Bind(unit);
            link.Unbind();
            link.transform.position = new Vector3(9f, 9f, 9f);

            link.SyncPosition();

            Assert.That(unit.Position, Is.EqualTo(System.Numerics.Vector3.Zero));
        }

        [Test]
        public void TryGetDamageable_ColliderOnLinkObject_ReturnsUnit()
        {
            var link = CreateLink("Link");
            var collider = link.gameObject.AddComponent<BoxCollider>();
            var unit = CreateUnit();
            link.Bind(unit);

            Assert.That(UnitLink.TryGetDamageable(collider, out var damageable), Is.True);
            Assert.That(damageable, Is.SameAs(unit));
        }

        [Test]
        public void TryGetDamageable_ChildCollider_ReturnsParentUnit()
        {
            var link = CreateLink("Link");
            var child = new GameObject("Child");
            child.transform.SetParent(link.transform);
            var collider = child.AddComponent<BoxCollider>();
            var unit = CreateUnit();
            link.Bind(unit);

            Assert.That(UnitLink.TryGetDamageable(collider, out var damageable), Is.True);
            Assert.That(damageable, Is.SameAs(unit));
        }

        [Test]
        public void TryGetDamageable_Unbound_ReturnsFalse()
        {
            var link = CreateLink("Link");
            var collider = link.gameObject.AddComponent<BoxCollider>();

            Assert.That(UnitLink.TryGetDamageable(collider, out var damageable), Is.False);
            Assert.That(damageable, Is.Null);
        }

        [Test]
        public void TryGetDamageable_NoSource_ReturnsFalse()
        {
            var plain = new GameObject("Wall");
            created.Add(plain);
            var collider = plain.AddComponent<BoxCollider>();

            Assert.That(UnitLink.TryGetDamageable(collider, out var damageable), Is.False);
            Assert.That(damageable, Is.Null);
        }

        [Test]
        public void TryGetDamageable_NullCollider_ReturnsFalse()
        {
            Assert.That(UnitLink.TryGetDamageable(null, out var damageable), Is.False);
            Assert.That(damageable, Is.Null);
        }

        private UnitLink CreateLink(string name)
        {
            var gameObject = new GameObject(name);
            created.Add(gameObject);
            return gameObject.AddComponent<UnitLink>();
        }

        private Unit CreateUnit()
        {
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            return registry.Create(definition, Team.Enemy, System.Numerics.Vector3.Zero);
        }
    }
}
