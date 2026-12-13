using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class RangedTargetTrackerTests
    {
        private const float CheckDistance = 16f;
        private const float Frame = 1f / 60f;

        private UnitRegistry registry;
        private List<Unit> buffer;
        private RangedTargetTracker tracker;
        private HashSet<Unit> visible;
        private Func<Unit, bool> isVisible;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            buffer = new List<Unit>(4);
            tracker = new RangedTargetTracker();
            visible = new HashSet<Unit>();
            isVisible = player => visible.Contains(player);
        }

        private Unit CreatePlayer(float x, float z)
        {
            return registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(x, 0f, z));
        }

        private Unit Update(float dt, out bool isTargetVisible, out bool changed)
        {
            return tracker.Update(dt, registry, Vector3.Zero, CheckDistance, isVisible, buffer, out isTargetVisible,
                out changed);
        }

        [Test]
        public void FirstUpdate_PrefersNearestVisibleOverCloserHiddenPlayer()
        {
            CreatePlayer(0f, 3f);
            var farVisible = CreatePlayer(0f, 14f);
            var nearVisible = CreatePlayer(12f, 0f);
            visible.Add(farVisible);
            visible.Add(nearVisible);

            var target = Update(Frame, out var isTargetVisible, out var changed);

            Assert.AreSame(nearVisible, target);
            Assert.IsTrue(isTargetVisible);
            Assert.IsTrue(changed);
            Assert.AreSame(nearVisible, tracker.Current);
        }

        [Test]
        public void FirstUpdate_NoVisiblePlayer_ReturnsNearestAsHidden()
        {
            var nearest = CreatePlayer(0f, 3f);
            CreatePlayer(12f, 0f);

            Assert.AreSame(nearest, Update(Frame, out var isTargetVisible, out _));
            Assert.IsFalse(isTargetVisible);
        }

        [Test]
        public void Update_ChecksOnlyPlayersWithinCheckDistanceOncePerPlayer()
        {
            CreatePlayer(0f, 3f);
            CreatePlayer(0f, 16f);
            CreatePlayer(30f, 0f);
            registry.Create(TestDefinitions.Mob(), Team.Enemy, new Vector3(0f, 0f, 1f));
            var checkedPlayers = new List<Unit>();

            tracker.Update(Frame, registry, Vector3.Zero, CheckDistance, player =>
            {
                checkedPlayers.Add(player);
                return false;
            }, buffer, out _, out _);

            Assert.AreEqual(2, checkedPlayers.Count);
            CollectionAssert.AllItemsAreUnique(checkedPlayers);
        }

        [Test]
        public void Update_NearestBeyondCheckDistance_IsNotCheckedAndCountsAsVisible()
        {
            var far = CreatePlayer(0f, 30f);

            var target = tracker.Update(Frame, registry, Vector3.Zero, CheckDistance, _ =>
            {
                Assert.Fail("검사 거리 밖의 플레이어를 검사했다.");
                return false;
            }, buffer, out var isTargetVisible, out _);

            Assert.AreSame(far, target);
            Assert.IsTrue(isTargetVisible);
        }

        [Test]
        public void Update_NoPlayer_ReturnsNullAndNotVisible()
        {
            Assert.IsNull(Update(Frame, out var isTargetVisible, out var changed));
            Assert.IsFalse(isTargetVisible);
            Assert.IsFalse(changed);
        }

        [Test]
        public void Update_RejectsNullArgumentsAndInvalidDistance()
        {
            Assert.Throws<ArgumentNullException>(() =>
                tracker.Update(Frame, null, Vector3.Zero, CheckDistance, isVisible, buffer, out _, out _));
            Assert.Throws<ArgumentNullException>(() =>
                tracker.Update(Frame, registry, Vector3.Zero, CheckDistance, null, buffer, out _, out _));
            Assert.Throws<ArgumentNullException>(() =>
                tracker.Update(Frame, registry, Vector3.Zero, CheckDistance, isVisible, null, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                tracker.Update(Frame, registry, Vector3.Zero, float.NaN, isVisible, buffer, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                tracker.Update(Frame, registry, Vector3.Zero, -1f, isVisible, buffer, out _, out _));
        }

        [Test]
        public void HiddenCurrent_SwitchesOnlyAfterOtherStaysVisibleForDelay()
        {
            var hidden = CreatePlayer(0f, 5f);
            var other = CreatePlayer(12f, 0f);
            Assert.AreSame(hidden, Update(Frame, out _, out _));

            visible.Add(other);
            Assert.AreSame(hidden, Update(0.2f, out var isTargetVisible, out var changed));
            Assert.IsFalse(isTargetVisible);
            Assert.IsFalse(changed);

            // 다른 플레이어가 이어서 0.3초 넘게 보였다.
            Assert.AreSame(other, Update(0.2f, out isTargetVisible, out changed));
            Assert.IsTrue(isTargetVisible);
            Assert.IsTrue(changed);
        }

        [Test]
        public void HiddenCurrent_OtherFlickering_DoesNotSwitch()
        {
            var hidden = CreatePlayer(0f, 5f);
            var other = CreatePlayer(12f, 0f);
            Update(Frame, out _, out _);

            for (var frame = 0; frame < 120; frame++)
            {
                if (frame % 2 == 0)
                {
                    visible.Add(other);
                }
                else
                {
                    visible.Remove(other);
                }

                Assert.AreSame(hidden, Update(Frame, out _, out _));
            }
        }

        // 두 플레이어의 시야가 프레임마다 번갈아 깜박인다(같은 위상, 반대 위상). 첫 선택 뒤 대상은 많아야 한 번 바뀐다.
        [TestCase(false)]
        [TestCase(true)]
        public void TwoPlayersFlickering_TargetChangesAtMostOnceAfterFirstPick(bool oppositePhase)
        {
            var near = CreatePlayer(0f, 5f);
            var far = CreatePlayer(12f, 0f);
            Update(Frame, out _, out _);
            var changes = 0;

            for (var frame = 0; frame < 240; frame++)
            {
                var on = frame % 2 == 0;
                visible.Clear();
                if (on)
                {
                    visible.Add(near);
                }

                if (on != oppositePhase)
                {
                    visible.Add(far);
                }

                Update(Frame, out _, out var changed);
                if (changed)
                {
                    changes++;
                }
            }

            Assert.LessOrEqual(changes, 1);
        }

        [Test]
        public void VisibleCurrent_SwitchesOnlyWhenOtherVisibleIsClearlyCloser()
        {
            var current = CreatePlayer(0f, 12f);
            var other = CreatePlayer(14f, 0f);
            visible.Add(current);
            visible.Add(other);
            Assert.AreSame(current, Update(Frame, out _, out _));

            other.Position = new Vector3(10.5f, 0f, 0f);
            Assert.AreSame(current, Update(Frame, out _, out var changed));
            Assert.IsFalse(changed);

            other.Position = new Vector3(9.9f, 0f, 0f);
            Assert.AreSame(other, Update(Frame, out _, out changed));
            Assert.IsTrue(changed);
        }

        [Test]
        public void CurrentDownedOrOutOfCheckDistance_PicksAgainImmediately()
        {
            var first = CreatePlayer(0f, 5f);
            var second = CreatePlayer(12f, 0f);
            Assert.AreSame(first, Update(Frame, out _, out _));

            first.TakeDamage(new DamageInfo(first.CurrentHealth, DamageKind.NormalAttack));
            Assert.AreSame(second, Update(Frame, out _, out var changed));
            Assert.IsTrue(changed);

            // 검사 거리 밖으로 나가면 붙잡지 않고 다시 고른다.
            var third = CreatePlayer(0f, 14f);
            second.Position = new Vector3(40f, 0f, 0f);
            Assert.AreSame(third, Update(Frame, out _, out changed));
            Assert.IsTrue(changed);
        }

        [Test]
        public void Reset_ForgetsCurrentTarget()
        {
            var first = CreatePlayer(0f, 5f);
            Assert.AreSame(first, Update(Frame, out _, out _));

            tracker.Reset();

            Assert.IsNull(tracker.Current);
            Assert.AreSame(first, Update(Frame, out _, out var changed));
            Assert.IsTrue(changed);
        }
    }
}
