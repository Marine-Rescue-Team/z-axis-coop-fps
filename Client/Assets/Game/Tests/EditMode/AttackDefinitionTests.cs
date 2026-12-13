using System;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class AttackDefinitionTests
    {
        private static AttackDefinition Create(int damage = 10, float fireInterval = 0.1f, float range = 60f,
            int magazineSize = 30, float reloadTime = 2f)
        {
            return new AttackDefinition(damage, fireInterval, range, magazineSize, reloadTime);
        }

        [Test]
        public void Constructor_KeepsGivenValues()
        {
            var definition = new AttackDefinition(12, 0.25f, 40f, 8, 1.5f);

            Assert.AreEqual(12, definition.Damage);
            Assert.AreEqual(0.25f, definition.FireInterval);
            Assert.AreEqual(40f, definition.Range);
            Assert.AreEqual(8, definition.MagazineSize);
            Assert.AreEqual(1.5f, definition.ReloadTime);
        }

        [Test]
        public void Constructor_RejectsOutOfRangeValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(damage: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(damage: -5));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(fireInterval: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(fireInterval: -0.1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(fireInterval: float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(range: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(range: -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(range: float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(magazineSize: -1));
        }

        [Test]
        public void Constructor_WithMagazine_RequiresPositiveReloadTime()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(magazineSize: 30, reloadTime: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(magazineSize: 30, reloadTime: -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(magazineSize: 30, reloadTime: float.NaN));
        }

        [Test]
        public void Constructor_WithoutMagazine_AcceptsZeroReloadTime_ButNotNegativeOrNaN()
        {
            Assert.DoesNotThrow(() => Create(magazineSize: 0, reloadTime: 0f));
            Assert.DoesNotThrow(() => Create(magazineSize: 0, reloadTime: 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(magazineSize: 0, reloadTime: -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(magazineSize: 0, reloadTime: float.NaN));
        }

        [Test]
        public void Constructor_ThrowsWithParameterName()
        {
            Assert.AreEqual("damage",
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(damage: 0)).ParamName);
            Assert.AreEqual("fireInterval",
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(fireInterval: 0f)).ParamName);
            Assert.AreEqual("range",
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(range: 0f)).ParamName);
            Assert.AreEqual("magazineSize",
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(magazineSize: -1)).ParamName);
            Assert.AreEqual("reloadTime",
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(reloadTime: 0f)).ParamName);
        }
    }
}
