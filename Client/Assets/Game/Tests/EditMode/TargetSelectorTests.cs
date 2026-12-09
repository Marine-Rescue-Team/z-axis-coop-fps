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

        [Test]
        public void NearestVisibleOrNearestPlayer_PrefersNearestVisibleOverCloserHiddenPlayer()
        {
            var hidden = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, 3f));
            var farVisible = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, 14f));
            var visible = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(12f, 0f, 0f));

            var target = TargetSelector.NearestVisibleOrNearestPlayer(registry, Vector3.Zero, 16f,
                player => !ReferenceEquals(player, hidden), buffer, out var isVisible);

            Assert.AreSame(visible, target);
            Assert.IsTrue(isVisible);
            Assert.AreNotSame(farVisible, target);
        }

        [Test]
        public void NearestVisibleOrNearestPlayer_NoVisiblePlayer_ReturnsNearestAsHidden()
        {
            var nearest = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, 3f));
            registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(12f, 0f, 0f));

            var target = TargetSelector.NearestVisibleOrNearestPlayer(registry, Vector3.Zero, 16f, _ => false, buffer,
                out var isVisible);

            Assert.AreSame(nearest, target);
            Assert.IsFalse(isVisible);
        }

        [Test]
        public void NearestVisibleOrNearestPlayer_ChecksOnlyPlayersWithinCheckDistanceOncePerPlayer()
        {
            registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, 3f));
            registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, 16f));
            registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(30f, 0f, 0f));
            registry.Create(TestDefinitions.Mob(), Team.Enemy, new Vector3(0f, 0f, 1f));
            var checkedPlayers = new List<Unit>();

            TargetSelector.NearestVisibleOrNearestPlayer(registry, Vector3.Zero, 16f, player =>
            {
                checkedPlayers.Add(player);
                return false;
            }, buffer, out _);

            Assert.AreEqual(2, checkedPlayers.Count);
            CollectionAssert.AllItemsAreUnique(checkedPlayers);
        }

        [Test]
        public void NearestVisibleOrNearestPlayer_NearestBeyondCheckDistance_IsNotCheckedAndCountsAsVisible()
        {
            var far = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, 30f));

            var target = TargetSelector.NearestVisibleOrNearestPlayer(registry, Vector3.Zero, 16f, _ =>
            {
                Assert.Fail("검사 거리 밖의 플레이어를 검사했다.");
                return false;
            }, buffer, out var isVisible);

            Assert.AreSame(far, target);
            Assert.IsTrue(isVisible);
        }

        [Test]
        public void NearestVisibleOrNearestPlayer_NoPlayer_ReturnsNullAndNotVisible()
        {
            Assert.IsNull(TargetSelector.NearestVisibleOrNearestPlayer(registry, Vector3.Zero, 16f, _ => true, buffer,
                out var isVisible));
            Assert.IsFalse(isVisible);
        }

        [Test]
        public void NearestVisibleOrNearestPlayer_RejectsNullArgumentsAndInvalidDistance()
        {
            Assert.Throws<System.ArgumentNullException>(() =>
                TargetSelector.NearestVisibleOrNearestPlayer(registry, Vector3.Zero, 16f, null, buffer, out _));
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                TargetSelector.NearestVisibleOrNearestPlayer(registry, Vector3.Zero, float.NaN, _ => true, buffer, out _));
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                TargetSelector.NearestVisibleOrNearestPlayer(registry, Vector3.Zero, -1f, _ => true, buffer, out _));
        }
    }
}
