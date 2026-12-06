using System;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class UnitDefinitionTests
    {
        private static UnitDefinition Create(int maxHealth = 100, float autoReviveDelay = 10f,
            float reviveHealthRatio = 1f, float reviveInvincibleDuration = 0f)
        {
            return new UnitDefinition(maxHealth, removeOnDowned: false, autoRevive: true,
                autoReviveDelay: autoReviveDelay, revivePoint: RevivePointRule.DownedPosition,
                reviveHealthRatio: reviveHealthRatio, reviveInvincibleDuration: reviveInvincibleDuration);
        }

        [Test]
        public void Constructor_KeepsGivenValues()
        {
            var definition = new UnitDefinition(250, removeOnDowned: true, autoRevive: true, autoReviveDelay: 7.5f,
                revivePoint: RevivePointRule.TeamRevivePoint, reviveHealthRatio: 0.4f);

            Assert.AreEqual(250, definition.MaxHealth);
            Assert.IsTrue(definition.RemoveOnDowned);
            Assert.IsTrue(definition.AutoRevive);
            Assert.AreEqual(7.5f, definition.AutoReviveDelay);
            Assert.AreEqual(RevivePointRule.TeamRevivePoint, definition.RevivePoint);
            Assert.AreEqual(0.4f, definition.ReviveHealthRatio);
            Assert.AreEqual(100, definition.ReviveHealth);
            Assert.AreEqual(0f, definition.ReviveInvincibleDuration, "생략하면 부활 직후 무적은 없다.");
        }

        [Test]
        public void Constructor_KeepsReviveInvincibleDuration()
        {
            Assert.AreEqual(3f, Create(reviveInvincibleDuration: 3f).ReviveInvincibleDuration);
            Assert.DoesNotThrow(() => Create(reviveInvincibleDuration: 0f));
        }

        [Test]
        public void ReviveHealth_IsAtLeastOne()
        {
            Assert.AreEqual(1, Create(maxHealth: 10, reviveHealthRatio: 0.01f).ReviveHealth);
            Assert.AreEqual(10, Create(maxHealth: 10, reviveHealthRatio: 1f).ReviveHealth);
        }

        [Test]
        public void Constructor_RejectsOutOfRangeValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(maxHealth: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(autoReviveDelay: -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(autoReviveDelay: float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(reviveHealthRatio: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(reviveHealthRatio: 1.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(reviveHealthRatio: float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(reviveInvincibleDuration: -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(reviveInvincibleDuration: float.NaN));
        }

        [Test]
        public void Movement_DefaultsWhenNotGiven()
        {
            Assert.AreSame(MotorSettings.Default, Create().Movement);
        }

        [Test]
        public void Movement_KeepsGivenSettings()
        {
            var movement = new MotorSettings(3.5f, 20f, 15f, 0.5f, 9.8f, 4f, 25f);
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f, movement: movement);

            Assert.AreSame(movement, definition.Movement);
        }

        [Test]
        public void Constructor_AcceptsZeroDelay()
        {
            Assert.DoesNotThrow(() => Create(autoReviveDelay: 0f));
        }
    }
}
