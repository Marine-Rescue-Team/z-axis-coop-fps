using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class TargetSelectorTests
    {
        private UnitRegistry registry;
        private List<Unit> buffer;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            buffer = new List<Unit>(4);
        }

        [Test]
        public void NearestAlivePlayer_UsesHorizontalDistanceFromPosition()
        {
            var position = new Vector3(10f, 2f, 20f);
            registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(11f, 2f, 24f));
            registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(14f, 2f, 21f));
            var nearest = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(12f, 100f, 22f));

            Assert.AreSame(nearest, TargetSelector.NearestAlivePlayer(registry, position, buffer));
        }

        [Test]
        public void NearestAlivePlayer_EqualHorizontalDistance_PrefersFirstCreated()
        {
            var first = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(3f, 20f, 4f));
            registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(-4f, 0f, 3f));

            Assert.AreSame(first, TargetSelector.NearestAlivePlayer(registry, Vector3.Zero, buffer));
        }

        [Test]
        public void NearestAlivePlayer_NoEligiblePlayer_ReturnsNullAndClearsBuffer()
        {
            var player = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var removed = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            TargetSelector.NearestAlivePlayer(registry, Vector3.Zero, buffer);
            player.TakeDamage(new DamageInfo(player.CurrentHealth, DamageKind.NormalAttack));
            removed.Remove();

            Assert.IsNull(TargetSelector.NearestAlivePlayer(registry, Vector3.Zero, buffer));
            Assert.AreEqual(0, buffer.Count);
        }

        [Test]
        public void NearestAlivePlayer_ReviveInvincibility_StillSelectsPlayer()
        {
            var revived = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Player, Vector3.Zero);
            registry.Create(TestDefinitions.Player(), Team.Player, Vector3.UnitZ);
            revived.TakeDamage(new DamageInfo(revived.CurrentHealth, DamageKind.NormalAttack));
            Assert.IsTrue(registry.Revive(revived));
            Assert.IsTrue(revived.IsInvincible);

            Assert.AreSame(revived, TargetSelector.NearestAlivePlayer(registry, Vector3.Zero, buffer));
        }
    }
}
