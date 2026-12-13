using System;
using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Runtime.Tests
{
    public class GateLinkTests
    {
        private readonly List<GameObject> created = new List<GameObject>();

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
        public void Bind_SetsGateAndDamageable()
        {
            var link = CreateLink();
            var gate = new Gate(Team.Player, 100);

            link.Bind(gate);

            Assert.That(link.Gate, Is.SameAs(gate));
            Assert.That(link.Damageable, Is.SameAs(gate));
        }

        [Test]
        public void Bind_Null_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => CreateLink().Bind(null));
        }

        [Test]
        public void Bind_AnotherGate_Replaces_AndUnbindClears()
        {
            var link = CreateLink();
            link.Bind(new Gate(Team.Player, 100));
            var second = new Gate(Team.Player, 200);

            link.Bind(second);
            Assert.That(link.Gate, Is.SameAs(second));

            link.Unbind();
            Assert.That(link.Gate, Is.Null);
            Assert.That(link.Damageable, Is.Null);
        }

        [Test]
        public void Bind_RaisesBound_AfterGateIsSet()
        {
            var link = CreateLink();
            var gate = new Gate(Team.Player, 100);
            Gate seen = null;
            link.Bound += l => seen = l.Gate;

            link.Bind(gate);

            Assert.That(seen, Is.SameAs(gate));
        }

        [Test]
        public void Unbind_RaisesUnboundOnlyWhenBound()
        {
            var link = CreateLink();
            var raised = 0;
            link.Unbound += l =>
            {
                Assert.That(l.Gate, Is.Null);
                raised++;
            };

            link.Unbind();
            Assert.That(raised, Is.Zero);

            link.Bind(new Gate(Team.Player, 100));
            link.Unbind();
            link.Unbind();
            Assert.That(raised, Is.EqualTo(1));
        }

        [Test]
        public void TryGetDamageable_ChildCollider_ReturnsGate()
        {
            var link = CreateLink();
            var child = new GameObject("Child");
            child.transform.SetParent(link.transform);
            var collider = child.AddComponent<BoxCollider>();
            var gate = new Gate(Team.Player, 100);
            link.Bind(gate);

            Assert.That(UnitLink.TryGetDamageable(collider, out var damageable), Is.True);
            Assert.That(damageable, Is.SameAs(gate));
        }

        [Test]
        public void PlayerAttack_OnPlayerBase_IsSameTeam_EnemyAttack_Damages()
        {
            var link = CreateLink();
            var collider = link.gameObject.AddComponent<BoxCollider>();
            var gate = new Gate(Team.Player, 100);
            link.Bind(gate);
            var registry = new UnitRegistry();
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var weapon = new AttackDefinition(10, 0.1f, 60f, 30, 2f);
            var playerAttack = new Attack(registry.Create(definition, Team.Player, default), weapon);
            var enemyAttack = new Attack(registry.Create(definition, Team.Enemy, default), weapon);
            Assert.That(UnitLink.TryGetDamageable(collider, out var damageable), Is.True);

            Assert.That(playerAttack.ApplyHit(damageable, 1f), Is.EqualTo(AttackHitResult.SameTeam));
            Assert.That(gate.CurrentDurability, Is.EqualTo(100));
            Assert.That(enemyAttack.ApplyHit(damageable, 1f), Is.EqualTo(AttackHitResult.Applied));
            Assert.That(gate.CurrentDurability, Is.EqualTo(90));
        }

        private GateLink CreateLink()
        {
            var gameObject = new GameObject("Base");
            created.Add(gameObject);
            return gameObject.AddComponent<GateLink>();
        }
    }
}
