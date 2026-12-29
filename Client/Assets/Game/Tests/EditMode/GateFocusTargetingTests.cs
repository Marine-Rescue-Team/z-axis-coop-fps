using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>거점을 주 목표로 삼는 적(보스)이 플레이어를 쫓고 포기하는 규칙(#353). 시작 12m, 포기 18m, 가려짐 5초.</summary>
    public class GateFocusTargetingTests
    {
        private readonly List<Unit> buffer = new List<Unit>();
        private readonly HashSet<Unit> hidden = new HashSet<Unit>();
        private UnitRegistry registry;
        private GateFocusTargeting targeting;

        [SetUp]
        public void SetUp()
        {
            hidden.Clear();
            registry = new UnitRegistry();
            targeting = new GateFocusTargeting(new GateFocusSettings(12f, 18f, 5f, 15));
        }

        private Unit Player(float distance)
        {
            return registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, distance));
        }

        private Unit Update(float dt = 0.1f)
        {
            return targeting.Update(dt, registry, Vector3.Zero, unit => !hidden.Contains(unit), buffer, out _, out _);
        }

        [Test]
        public void NoPlayers_TargetsGate()
        {
            Assert.IsNull(Update());
        }

        [TestCase(12f, true)]
        [TestCase(12.1f, false)]
        [TestCase(17f, false)]
        public void StartsChasing_OnlyInsideStartDistance(float distance, bool chases)
        {
            var player = Player(distance);

            Assert.AreEqual(chases ? player : null, Update());
        }

        [Test]
        public void HeightDifference_DoesNotCount()
        {
            var player = Player(10f);
            player.Position = new Vector3(0f, 30f, 10f);

            Assert.AreSame(player, Update());
        }

        [Test]
        public void HiddenPlayer_IsNotChased_AndVisibleOneBehindItIs()
        {
            var near = Player(5f);
            hidden.Add(near);
            Assert.IsNull(Update());

            var far = Player(10f);
            Assert.AreSame(far, Update());
        }

        [Test]
        public void KeepsChasing_UntilGiveUpDistance_ThenNeedsStartDistanceAgain()
        {
            var player = Player(10f);
            Assert.AreSame(player, Update());

            player.Position = new Vector3(0f, 0f, 18f);
            Assert.AreSame(player, Update());

            player.Position = new Vector3(0f, 0f, 18.1f);
            Assert.IsNull(Update());

            player.Position = new Vector3(0f, 0f, 13f);
            Assert.IsNull(Update());
        }

        [TestCase(12f)]
        [TestCase(18f)]
        public void JitterAroundEitherDistance_ChangesTargetAtMostOnce(float distance)
        {
            var player = Player(10f);
            Update();
            var changes = 0;
            for (var i = 0; i < 100; i++)
            {
                player.Position = new Vector3(0f, 0f, distance + (i % 2 == 0 ? 0.2f : -0.2f));
                targeting.Update(0.02f, registry, Vector3.Zero, _ => true, buffer, out _, out var changed);
                changes += changed ? 1 : 0;
            }

            Assert.LessOrEqual(changes, 1);
        }

        [Test]
        public void ChasedPlayerHidden_GivesUpAfterDelay_AndSeeingItAgainRestartsTheDelay()
        {
            var player = Player(8f);
            Update();
            hidden.Add(player);
            Assert.AreSame(player, Update(4.9f));

            hidden.Clear();
            Assert.AreSame(player, Update());

            hidden.Add(player);
            Assert.AreSame(player, Update(4.9f));
            Assert.IsNull(Update(0.2f));
            Assert.IsNull(Update());
        }

        [Test]
        public void ChasedPlayerDowned_SwitchesToVisiblePlayerInReach_OrGate()
        {
            var first = Player(5f);
            var second = Player(11f);
            Assert.AreSame(first, Update());

            first.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack, null));
            Assert.AreSame(second, Update());

            second.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack, null));
            Assert.IsNull(Update());
        }

        [Test]
        public void ChasedPlayerDowned_OnlyHiddenPlayerLeft_ReturnsToGate()
        {
            var first = Player(5f);
            hidden.Add(Player(6f));
            Assert.AreSame(first, Update());

            first.TakeDamage(new DamageInfo(100000, DamageKind.NormalAttack, null));

            Assert.IsNull(Update());
        }

        [Test]
        public void ChasedPlayerLeaves_PlayerBetweenStartAndGiveUp_IsNotChased()
        {
            var first = Player(10f);
            Player(16f);
            Assert.AreSame(first, Update());

            first.Position = new Vector3(0f, 0f, 19f);

            Assert.IsNull(Update());
            Assert.IsNull(Update());
        }

        [Test]
        public void CloserPlayerOutsideStartDistance_DoesNotInterruptChase()
        {
            var first = Player(10f);
            var second = Player(14f);
            Assert.AreSame(first, Update());

            first.Position = new Vector3(0f, 0f, 17f);
            Assert.AreSame(first, Update());

            second.Position = new Vector3(0f, 0f, 11f);
            Assert.AreSame(second, Update());
        }

        [Test]
        public void ChasedPlayerHidden_SwitchesToVisibleNearbyPlayerAfterShortDelay()
        {
            var first = Player(5f);
            var second = Player(9f);
            Assert.AreSame(first, Update());
            hidden.Add(first);

            Assert.AreSame(first, Update(0.2f));
            Assert.AreSame(second, Update(0.2f));
        }

        [Test]
        public void Reset_ForgetsChase()
        {
            var player = Player(10f);
            Update();
            player.Position = new Vector3(0f, 0f, 15f);

            targeting.Reset();

            Assert.IsNull(targeting.Chased);
            Assert.IsNull(Update());
        }

        [TestCase(0f, 18f, 5f, 15)]
        [TestCase(float.NaN, 18f, 5f, 15)]
        [TestCase(12f, 12f, 5f, 15)]
        [TestCase(12f, float.NaN, 5f, 15)]
        [TestCase(12f, float.PositiveInfinity, 5f, 15)]
        [TestCase(12f, 18f, 0f, 15)]
        [TestCase(12f, 18f, 5f, 0)]
        public void Settings_RejectInvalidValues(float start, float giveUp, float hiddenTime, int damage)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new GateFocusSettings(start, giveUp, hiddenTime, damage));
        }
    }
}
