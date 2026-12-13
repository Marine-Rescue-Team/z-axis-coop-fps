using System;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>띄워서 밀어내기(#159)의 순수 계산: 거리·높이·시간 → 속도와 중력, 방사형 감쇠, 이동 계산의 중력 바꿔 쓰기.</summary>
    public class LaunchArcTests
    {
        private const float Tolerance = 1e-4f;

        [Test]
        public void Speeds_FromDistanceHeightDuration()
        {
            var arc = new LaunchArc(2.5f, 0.5f, 0.25f);

            Assert.That(arc.HasLift, Is.True);
            Assert.That(arc.HorizontalSpeed, Is.EqualTo(10f).Within(Tolerance));
            Assert.That(arc.UpSpeed, Is.EqualTo(8f).Within(Tolerance));
            Assert.That(arc.Gravity, Is.EqualTo(64f).Within(Tolerance));
        }

        [TestCase(2.5f, 0.5f, 0.3f)]
        [TestCase(6f, 2f, 0.8f)]
        [TestCase(0f, 1f, 0.5f)]
        public void HeightAt_PeaksAtHalfTime_BackOnGroundAtDuration(float distance, float height, float duration)
        {
            var arc = new LaunchArc(distance, height, duration);

            Assert.That(arc.HeightAt(0f), Is.EqualTo(0f));
            Assert.That(arc.HeightAt(duration * 0.5f), Is.EqualTo(height).Within(Tolerance));
            Assert.That(arc.HeightAt(duration * 0.25f), Is.EqualTo(height * 0.75f).Within(Tolerance));
            Assert.That(arc.HeightAt(duration), Is.EqualTo(0f));
            Assert.That(arc.HeightAt(duration * 2f), Is.EqualTo(0f));

            // 처음 속도와 중력으로 직접 계산해도 Duration에 땅(0)이다.
            var end = arc.UpSpeed * duration - 0.5f * arc.Gravity * duration * duration;
            Assert.That(end, Is.EqualTo(0f).Within(1e-3f));
        }

        [TestCase(2.5f, 0f, 0.3f)]
        [TestCase(2.5f, 0.5f, 0f)]
        public void NoLift_WhenHeightOrDurationIsZero(float distance, float height, float duration)
        {
            var arc = new LaunchArc(distance, height, duration);

            Assert.That(arc.HasLift, Is.False);
            Assert.That(arc.UpSpeed, Is.EqualTo(0f));
            Assert.That(arc.Gravity, Is.EqualTo(0f));
            Assert.That(arc.HeightAt(0.1f), Is.EqualTo(0f));
        }

        [TestCase(-1f, 0.5f, 0.3f)]
        [TestCase(1f, -0.5f, 0.3f)]
        [TestCase(1f, 0.5f, -0.3f)]
        [TestCase(float.NaN, 0.5f, 0.3f)]
        [TestCase(1f, float.PositiveInfinity, 0.3f)]
        [TestCase(1f, 0.5f, float.NaN)]
        public void Constructor_RejectsNegativeOrNonFinite(float distance, float height, float duration)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LaunchArc(distance, height, duration));
        }

        [Test]
        public void Scaled_MultipliesDistanceAndHeight_KeepsDuration()
        {
            var arc = new LaunchArc(4f, 1f, 0.5f).Scaled(0.25f);

            Assert.That(arc.Distance, Is.EqualTo(1f).Within(Tolerance));
            Assert.That(arc.Height, Is.EqualTo(0.25f).Within(Tolerance));
            Assert.That(arc.Duration, Is.EqualTo(0.5f));
        }

        // 세기로 약하게: 거리·높이 × 세기, 시간 × √세기. 그래서 띄워진 동안의 중력이 세기와 상관없이 같다.
        [TestCase(1f)]
        [TestCase(0.65f)]
        [TestCase(0.3f)]
        public void Weakened_ScalesDistanceAndHeight_DurationBySquareRoot_KeepsGravity(float strength)
        {
            var full = new LaunchArc(2.5f, 0.5f, 0.25f);

            var arc = full.Weakened(strength);

            Assert.That(arc.Distance, Is.EqualTo(2.5f * strength).Within(Tolerance));
            Assert.That(arc.Height, Is.EqualTo(0.5f * strength).Within(Tolerance));
            Assert.That(arc.Duration, Is.EqualTo(0.25f * Math.Sqrt(strength)).Within(Tolerance));
            Assert.That(arc.Gravity, Is.EqualTo(full.Gravity).Within(full.Gravity * 1e-4f));
            Assert.That(arc.HorizontalSpeed, Is.EqualTo(full.HorizontalSpeed * Math.Sqrt(strength)).Within(1e-3f));
        }

        [Test]
        public void Weakened_FullStrength_IsSameArc()
        {
            var arc = new LaunchArc(2.5f, 0.5f, 0.25f).Weakened(1f);

            Assert.That(arc.Distance, Is.EqualTo(2.5f));
            Assert.That(arc.Height, Is.EqualTo(0.5f));
            Assert.That(arc.Duration, Is.EqualTo(0.25f));
        }

        [TestCase(2f, 1f)]
        [TestCase(-1f, 0f)]
        [TestCase(float.NaN, 0f)]
        public void Weakened_ClampsStrength(float strength, float expected)
        {
            var arc = new LaunchArc(4f, 1f, 0.5f).Weakened(strength);

            Assert.That(arc.Distance, Is.EqualTo(4f * expected).Within(Tolerance));
            Assert.That(arc.Height, Is.EqualTo(1f * expected).Within(Tolerance));
            Assert.That(arc.Duration, Is.EqualTo(0.5f * expected).Within(Tolerance));
        }

        // 뜨지 않는 수평 밀림(높이 0)에도 같은 식.
        [Test]
        public void Weakened_FlatArc_ScalesDistanceAndDuration()
        {
            var arc = new LaunchArc(2f, 0f, 0.2f).Weakened(0.25f);

            Assert.That(arc.Distance, Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(arc.Height, Is.EqualTo(0f));
            Assert.That(arc.Duration, Is.EqualTo(0.1f).Within(Tolerance));
            Assert.That(arc.HasLift, Is.False);
        }

        [TestCase(2f, 1f)]
        [TestCase(-1f, 0f)]
        [TestCase(float.NaN, 0f)]
        public void Scaled_ClampsScale(float scale, float expected)
        {
            var arc = new LaunchArc(4f, 1f, 0.5f).Scaled(scale);

            Assert.That(arc.Distance, Is.EqualTo(4f * expected).Within(Tolerance));
            Assert.That(arc.Height, Is.EqualTo(1f * expected).Within(Tolerance));
        }

        [TestCase(0f, 4f, 0f, 1f)]
        [TestCase(1f, 4f, 0f, 0.75f)]
        [TestCase(4f, 4f, 0f, 0f)]
        [TestCase(2f, 4f, 0.5f, 0.75f)]
        [TestCase(4f, 4f, 0.5f, 0.5f)]
        [TestCase(3f, 4f, 1f, 1f)]
        [TestCase(4.01f, 4f, 0.5f, 0f)]
        [TestCase(0f, 0f, 0f, 1f)]
        [TestCase(float.NaN, 4f, 0f, 0f)]
        [TestCase(1f, float.NaN, 0f, 0f)]
        [TestCase(1f, -1f, 0f, 0f)]
        [TestCase(2f, 4f, 3f, 1f)]
        [TestCase(2f, 4f, float.NaN, 0.5f)]
        public void RadialScale_LinearFromCenterToEdge(float distance, float radius, float edgeScale, float expected)
        {
            Assert.That(LaunchArc.RadialScale(distance, radius, edgeScale), Is.EqualTo(expected).Within(Tolerance));
        }

        // 띄워진 동안 이동 계산은 유닛의 중력 대신 넘겨받은 중력을 쓴다. 스텝 앞뒤 속도의 평균으로 옮기면(이동 드라이버가 한다)
        // 스텝 끝의 높이가 프레임 길이가 들쭉날쭉해도 포물선 위에 놓이고, Duration에 땅으로 돌아온다.
        [Test]
        public void MotorStep_WithGravityOverride_FollowsArcAtUnevenFrames()
        {
            var arc = new LaunchArc(2.5f, 0.5f, 0.3f);
            var settings = new MotorSettings(5.5f, 50f, 40f, 0.3f, 20f, 7f, 30f);
            var state = new MotorState(new Vector3(0f, arc.UpSpeed, 0f), false);
            var height = 0f;
            var time = 0f;

            foreach (var dt in new[] { 0.016f, 0.05f, 0.008f, 0.06f, 0.033f, 0.017f, 0.05f, 0.066f })
            {
                var before = state.Velocity.Y;
                state = UnitMotor.Step(state, MoveIntent.None, settings, new GroundInfo(false), dt, 1f, arc.Gravity);
                height += (before + state.Velocity.Y) * 0.5f * dt;
                time += dt;
                Assert.That(state.Velocity.Y, Is.EqualTo(arc.UpSpeed - arc.Gravity * time).Within(1e-3f), "t=" + time);
                if (time < arc.Duration)
                {
                    Assert.That(height, Is.EqualTo(arc.HeightAt(time)).Within(1e-3f), "t=" + time);
                }
            }

            Assert.That(time, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(height, Is.EqualTo(0f).Within(1e-3f));
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void MotorStep_InvalidGravityOverride_UsesSettingsGravity(float gravityOverride)
        {
            var settings = new MotorSettings(5.5f, 50f, 40f, 0.3f, 20f, 7f, 30f);
            var state = new MotorState(Vector3.Zero, false);

            var withOverride = UnitMotor.Step(state, MoveIntent.None, settings, new GroundInfo(false), 0.1f, 1f,
                gravityOverride);
            var plain = UnitMotor.Step(state, MoveIntent.None, settings, new GroundInfo(false), 0.1f);

            Assert.That(withOverride.Velocity.Y, Is.EqualTo(plain.Velocity.Y));
            Assert.That(plain.Velocity.Y, Is.EqualTo(-2f).Within(Tolerance));
        }
    }
}
