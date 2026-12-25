using Game.Net;
using NUnit.Framework;
using UnityEngine;

namespace Game.Server.Tests
{
    /// <summary>서버의 이동 속도 확인(#190).</summary>
    public sealed class MoveBudgetTests
    {
        private const float Speed = 5.5f;
        private const float UpSpeed = 7f;
        private const float Interval = 1f / 30f;

        private MoveBudget budget;

        [SetUp]
        public void SetUp()
        {
            budget = new MoveBudget();
            budget.Refill(Speed, UpSpeed);
        }

        [Test]
        public void MovingAtMaxSpeed_IsAlwaysAccepted()
        {
            for (var i = 0; i < 300; i++)
            {
                budget.Accrue(Interval, Speed, UpSpeed);
                Assert.That(budget.TrySpend(Speed * Interval, 0f), Is.True, $"{i}번째");
            }
        }

        [Test]
        public void MovingTwiceAsFast_IsRefusedSoon()
        {
            var accepted = 0;
            for (; accepted < 300; accepted++)
            {
                budget.Accrue(Interval, Speed, UpSpeed);
                if (!budget.TrySpend(2f * Speed * Interval, 0f))
                {
                    break;
                }
            }

            Assert.That(accepted * Interval, Is.LessThan(1.5f));
        }

        [Test]
        public void MoveAfterShortStall_IsAccepted()
        {
            budget.TrySpend(Speed, 0f);
            budget.Accrue(0.8f, Speed, UpSpeed);

            Assert.That(budget.TrySpend(Speed * 0.8f, 0f), Is.True);
        }

        [Test]
        public void SavedDistance_HasLimit_SoFarJumpIsRefused()
        {
            budget.Accrue(100f, Speed, UpSpeed);

            Assert.That(budget.TrySpend(Speed * 2f, 0f), Is.False);
            Assert.That(budget.TrySpend(0f, UpSpeed * 2f), Is.False);
        }

        [Test]
        public void Falling_IsNotLimited()
        {
            Assert.That(budget.TrySpend(0f, -100f), Is.True);
        }

        [Test]
        public void Knockback_IsAllowedOnce()
        {
            budget.Grant(10f, 0.3f);

            Assert.That(budget.TrySpend(10f, 0f), Is.True);
            Assert.That(budget.TrySpend(10f, 0f), Is.False);
        }

        [Test]
        public void UnusedKnockback_Expires_AndDoesNotPileUp()
        {
            for (var i = 0; i < 5; i++)
            {
                budget.Grant(10f, 0.3f);
                budget.Accrue(2f, Speed, UpSpeed);
            }

            Assert.That(budget.TrySpend(10f, 0f), Is.False);
        }

        [Test]
        public void Knockback_IsStillAllowed_WhenItArrivesLate()
        {
            budget.Grant(10f, 0.3f);
            budget.Accrue(0.8f, Speed, UpSpeed);

            Assert.That(budget.TrySpend(10f, 0f), Is.True);
        }

        [Test]
        public void RefusedMove_DoesNotRefill()
        {
            Assert.That(budget.TrySpend(Speed, 0f), Is.True);
            Assert.That(budget.TrySpend(100f, 0f), Is.False);

            Assert.That(budget.TrySpend(Speed, 0f), Is.False);
        }

        [TestCase(0f, 0f, 0f, true)]
        [TestCase(-50f, 360f, 85f, true)]
        [TestCase(-1e38f, 0f, 0f, false)]
        [TestCase(float.NaN, 0f, 0f, false)]
        [TestCase(0f, float.PositiveInfinity, 0f, false)]
        [TestCase(0f, 0f, 1e6f, false)]
        public void Move_WithAbsurdValues_IsInvalid(float y, float yaw, float pitch, bool valid)
        {
            var move = new PlayerMoveState { Position = new Vector3(0f, y, 0f), Yaw = yaw, Pitch = pitch };

            Assert.That(move.IsValid, Is.EqualTo(valid));
        }

        [Test]
        public void NotANumber_IsRefused()
        {
            Assert.That(budget.TrySpend(float.NaN, 0f), Is.False);
            Assert.That(budget.TrySpend(0f, float.NaN), Is.False);
        }

        [TestCase(2, 1, true)]
        [TestCase(1, 1, false)]
        [TestCase(1, 2, false)]
        [TestCase(0, 255, true)]
        [TestCase(255, 0, false)]
        public void Placement_ComparesAcrossWrap(int value, int current, bool newer)
        {
            Assert.That(PlayerMoveState.IsNewerPlacement((byte)value, (byte)current), Is.EqualTo(newer));
        }
    }
}
