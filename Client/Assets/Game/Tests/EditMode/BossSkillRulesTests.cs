using System;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>보스 기술 사용 규칙(BossSkillClock)과 북의 강화(EnemyBoost), #354.</summary>
    public class BossSkillRulesTests
    {
        [Test]
        public void Clock_FirstSkillAfterDelay_FirstUltimateAfterFullCooldown()
        {
            var clock = new BossSkillClock(5f, 25f, 45f);

            clock.Tick(4.9f);
            Assert.AreEqual(BossSkillKind.None, clock.Next(true, true));
            clock.Tick(0.2f);
            Assert.AreEqual(BossSkillKind.Skill, clock.Next(true, true));
            clock.Use(BossSkillKind.Skill);
            Assert.AreEqual(BossSkillKind.None, clock.Next(true, true));

            clock.Tick(24.9f);
            Assert.AreEqual(BossSkillKind.None, clock.Next(true, true));
            clock.Tick(0.2f);
            Assert.AreEqual(BossSkillKind.Skill, clock.Next(true, true));
            clock.Use(BossSkillKind.Skill);

            clock.Tick(15f);
            Assert.AreEqual(BossSkillKind.Ultimate, clock.Next(true, true));
        }

        [Test]
        public void Clock_BothReady_UltimateFirst_ThenSkill()
        {
            var clock = new BossSkillClock(5f, 25f, 45f);
            clock.Tick(50f);

            Assert.AreEqual(BossSkillKind.Ultimate, clock.Next(true, true));
            clock.Use(BossSkillKind.Ultimate);
            Assert.AreEqual(BossSkillKind.Skill, clock.Next(true, true));
        }

        [Test]
        public void Clock_ReadyButUnusable_WaitsReady_AndUltimateDoesNotBlockSkill()
        {
            var clock = new BossSkillClock(5f, 25f, 45f);
            clock.Tick(50f);

            Assert.AreEqual(BossSkillKind.Skill, clock.Next(true, false));
            Assert.AreEqual(BossSkillKind.None, clock.Next(false, false));
            Assert.AreEqual(BossSkillKind.Ultimate, clock.Next(false, true));
        }

        [Test]
        public void Clock_RejectsBadValues_IgnoresBadTime()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BossSkillClock(-1f, 1f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BossSkillClock(0f, 0f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BossSkillClock(0f, 1f, float.NaN));
            var clock = new BossSkillClock(5f, 25f, 45f);
            clock.Tick(float.NaN);
            clock.Tick(float.PositiveInfinity);
            clock.Tick(-1f);
            Assert.AreEqual(5f, clock.SkillRemaining);
        }

        [Test]
        public void Boost_SpeedAndDamageEndSeparately_ReapplyRestartsWithoutStacking()
        {
            var settings = new EnemyBoostSettings(1.3f, 10f, 1.2f, 8f, 10f);
            var boost = new EnemyBoost();
            Assert.AreEqual(EnemyBoostFlags.None, boost.Flags);

            boost.Apply(settings);
            boost.Tick(7.9f);
            Assert.AreEqual(EnemyBoostFlags.Speed | EnemyBoostFlags.Attack, boost.Flags);
            boost.Tick(0.2f);
            Assert.AreEqual(EnemyBoostFlags.Speed, boost.Flags);
            Assert.AreEqual(1f, boost.DamageMultiplier);

            boost.Apply(settings);
            boost.Apply(settings);
            Assert.AreEqual(1.3f, boost.SpeedMultiplier);
            Assert.AreEqual(1.2f, boost.DamageMultiplier);
            boost.Tick(10.1f);
            Assert.AreEqual(EnemyBoostFlags.None, boost.Flags);
            Assert.AreEqual(1f, boost.SpeedMultiplier);
        }
    }
}
