using System;
using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Runtime.Tests
{
    // EditMode에서는 Awake가 불리지 않아 PlayerWeapon이 스스로 Attack을 만들지 않는다. SetAttack만 시험한다.
    public class PlayerWeaponTests
    {
        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;
        private AttackDefinition rifle;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            rifle = new AttackDefinition(10, 0.1f, 60f, 30, 2f);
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
        public void SetAttack_OwnerIsBoundUnit_ReplacesAttack_AndRaisesAttackChanged()
        {
            var weapon = CreateWeapon(out var link);
            var unit = CreateUnit();
            link.Bind(unit);
            var raised = 0;
            weapon.AttackChanged += w =>
            {
                Assert.That(w.Attack, Is.Not.Null);
                raised++;
            };
            var attack = new Attack(unit, rifle);

            weapon.SetAttack(attack);

            Assert.That(weapon.Attack, Is.SameAs(attack));
            Assert.That(raised, Is.EqualTo(1));

            var second = new Attack(unit, rifle);
            weapon.SetAttack(second);
            Assert.That(weapon.Attack, Is.SameAs(second));
            Assert.That(raised, Is.EqualTo(2));
        }

        [Test]
        public void SetAttack_SameAttackAgain_DoesNotRaise()
        {
            var weapon = CreateWeapon(out var link);
            var unit = CreateUnit();
            link.Bind(unit);
            var attack = new Attack(unit, rifle);
            weapon.SetAttack(attack);
            var raised = 0;
            weapon.AttackChanged += _ => raised++;

            weapon.SetAttack(attack);

            Assert.That(raised, Is.Zero);
            Assert.That(weapon.Attack, Is.SameAs(attack));
        }

        [Test]
        public void SetAttack_OwnerIsOtherUnit_Throws_AndKeepsAttack()
        {
            var weapon = CreateWeapon(out var link);
            var unit = CreateUnit();
            link.Bind(unit);
            var attack = new Attack(unit, rifle);
            weapon.SetAttack(attack);

            Assert.Throws<ArgumentException>(() => weapon.SetAttack(new Attack(CreateUnit(), rifle)));
            Assert.That(weapon.Attack, Is.SameAs(attack));
        }

        [Test]
        public void SetAttack_NotBound_Throws()
        {
            var weapon = CreateWeapon(out _);

            Assert.Throws<ArgumentException>(() => weapon.SetAttack(new Attack(CreateUnit(), rifle)));
            Assert.That(weapon.Attack, Is.Null);
        }

        [Test]
        public void SetAttack_Null_Throws()
        {
            var weapon = CreateWeapon(out var link);
            link.Bind(CreateUnit());

            Assert.Throws<ArgumentNullException>(() => weapon.SetAttack(null));
        }

        private PlayerWeapon CreateWeapon(out UnitLink link)
        {
            var gameObject = new GameObject("Player");
            created.Add(gameObject);
            var weapon = gameObject.AddComponent<PlayerWeapon>();
            link = gameObject.GetComponent<UnitLink>();
            return weapon;
        }

        private Unit CreateUnit()
        {
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            return registry.Create(definition, Team.Player, System.Numerics.Vector3.Zero);
        }
    }
}
