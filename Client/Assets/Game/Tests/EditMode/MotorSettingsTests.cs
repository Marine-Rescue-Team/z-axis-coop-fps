using System;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class MotorSettingsTests
    {
        private static MotorSettings Create(float maxSpeed = 5.5f, float acceleration = 50f, float friction = 40f,
            float airControl = 0.3f, float gravity = 20f, float jumpSpeed = 7f, float maxFallSpeed = 30f)
        {
            return new MotorSettings(maxSpeed, acceleration, friction, airControl, gravity, jumpSpeed, maxFallSpeed);
        }

        [Test]
        public void Constructor_KeepsGivenValues()
        {
            var settings = new MotorSettings(3.5f, 20f, 15f, 0.5f, 9.8f, 4f, 25f);

            Assert.AreEqual(3.5f, settings.MaxSpeed);
            Assert.AreEqual(20f, settings.Acceleration);
            Assert.AreEqual(15f, settings.Friction);
            Assert.AreEqual(0.5f, settings.AirControl);
            Assert.AreEqual(9.8f, settings.Gravity);
            Assert.AreEqual(4f, settings.JumpSpeed);
            Assert.AreEqual(25f, settings.MaxFallSpeed);
        }

        [Test]
        public void CrouchSpeedMultiplier_DefaultsToHalf_AndKeepsGivenValue()
        {
            Assert.AreEqual(0.5f, MotorSettings.Default.CrouchSpeedMultiplier);
            Assert.AreEqual(0.5f, Create().CrouchSpeedMultiplier);
            Assert.AreEqual(0.3f, new MotorSettings(5.5f, 50f, 40f, 0.3f, 20f, 7f, 30f, 0.3f).CrouchSpeedMultiplier);
            Assert.DoesNotThrow(() => new MotorSettings(5.5f, 50f, 40f, 0.3f, 20f, 7f, 30f, 0f));
            Assert.DoesNotThrow(() => new MotorSettings(5.5f, 50f, 40f, 0.3f, 20f, 7f, 30f, 1f));

            foreach (var bad in new[] { -0.1f, 1.1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(
                    () => new MotorSettings(5.5f, 50f, 40f, 0.3f, 20f, 7f, 30f, bad), $"crouch={bad}");
            }
        }

        [Test]
        public void Default_IsEmberSpeed()
        {
            Assert.AreEqual(5.5f, MotorSettings.Default.MaxSpeed);
        }

        [Test]
        public void Constructor_AcceptsBoundaryValues()
        {
            Assert.DoesNotThrow(() => new MotorSettings(0f, 0f, 0f, 0f, 0f, 0f, 0.01f));
            Assert.DoesNotThrow(() => Create(airControl: 1f));
        }

        [Test]
        public void Constructor_RejectsOutOfRangeValues()
        {
            var bad = new[] { -1f, float.NaN, float.PositiveInfinity };
            foreach (var value in bad)
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(maxSpeed: value), $"maxSpeed={value}");
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(acceleration: value), $"acceleration={value}");
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(friction: value), $"friction={value}");
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(airControl: value), $"airControl={value}");
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(gravity: value), $"gravity={value}");
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(jumpSpeed: value), $"jumpSpeed={value}");
                Assert.Throws<ArgumentOutOfRangeException>(() => Create(maxFallSpeed: value), $"maxFallSpeed={value}");
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => Create(airControl: 1.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(maxFallSpeed: 0f));
        }
    }
}
