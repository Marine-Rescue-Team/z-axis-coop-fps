using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class AbilitySetTests
    {
        private const int GaugeMax = 100;
        private const float SkillCooldown = 8f;
        private const float SkillDuration = 3f;
        private const float UltimateDuration = 5f;
        private const float Gap = 0.5f;

        private UnitRegistry registry;
        private Unit owner;
        private UltimateGauge gauge;
        private Ability skill;
        private Ability ultimate;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            owner = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            gauge = new UltimateGauge(registry, owner, GaugeMax);
            skill = new Ability(new AbilityDefinition(SkillCooldown, SkillDuration));
            ultimate = new Ability(new AbilityDefinition(0f, UltimateDuration));
        }

        private AbilitySet Set(float sharedGap = 0f)
        {
            return new AbilitySet(owner, gauge, null, skill, ultimate, sharedGap);
        }

        private void FillGauge()
        {
            gauge.Charge(new DamageInfo(GaugeMax, DamageKind.NormalAttack, owner));
        }

        private void KillOwner()
        {
            owner.TakeDamage(new DamageInfo(owner.CurrentHealth, DamageKind.NormalAttack));
        }

        // ---- 생성과 인자 검사 ----

        [Test]
        public void AbilityDefinition_InvalidArguments_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new AbilityDefinition(-1f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AbilityDefinition(float.NaN, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AbilityDefinition(float.PositiveInfinity, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AbilityDefinition(1f, -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AbilityDefinition(1f, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AbilityDefinition(1f, float.PositiveInfinity));
            Assert.DoesNotThrow(() => new AbilityDefinition(0f, 0f));
        }

        [Test]
        public void Ability_NullDefinition_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new Ability(null));
        }

        [Test]
        public void Constructor_InvalidArguments_Throw()
        {
            var other = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var otherGauge = new UltimateGauge(registry, other, GaugeMax);

            Assert.Throws<ArgumentNullException>(() => new AbilitySet(null, gauge, null, skill, ultimate, 0f));
            Assert.Throws<ArgumentNullException>(() => new AbilitySet(owner, null, null, skill, ultimate, 0f));
            Assert.Throws<ArgumentException>(() => new AbilitySet(owner, otherGauge, null, skill, ultimate, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AbilitySet(owner, gauge, null, skill, ultimate, -1f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new AbilitySet(owner, gauge, null, skill, ultimate, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new AbilitySet(owner, gauge, null, skill, ultimate, float.PositiveInfinity));
        }

        // ---- 쓰기와 시간 ----

        [Test]
        public void EmptySlot_CannotBeUsed()
        {
            var set = Set();

            Assert.IsNull(set.Get(AbilitySlot.Skill1));
            Assert.IsFalse(set.CanUse(AbilitySlot.Skill1));
            Assert.IsFalse(set.TryUse(AbilitySlot.Skill1));
        }

        [Test]
        public void TryUse_StartsEffect_CooldownHeldFullUntilEnd()
        {
            var set = Set();
            var events = new List<string>();
            skill.Started += a => events.Add("started active=" + a.IsActive + " cooldown=" + a.CooldownRemaining);
            skill.Ended += a => events.Add("ended active=" + a.IsActive + " remaining=" + a.ActiveRemaining
                                           + " cooldown=" + a.CooldownRemaining + " ready=" + a.IsReady);

            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));

            Assert.IsTrue(skill.IsActive);
            Assert.IsFalse(skill.IsReady);
            Assert.AreEqual(SkillDuration, skill.ActiveRemaining);
            Assert.AreEqual(SkillCooldown, skill.CooldownRemaining);
            CollectionAssert.AreEqual(new[] { "started active=True cooldown=8" }, events);

            // 켜져 있는 동안 재사용 대기는 전체 값 그대로다.
            set.Tick(SkillDuration - 0.5f);
            Assert.IsTrue(skill.IsActive);
            Assert.IsFalse(skill.IsReady);
            Assert.AreEqual(SkillCooldown, skill.CooldownRemaining);

            set.Tick(0.5f);

            Assert.IsFalse(skill.IsActive);
            Assert.AreEqual(0f, skill.ActiveRemaining);
            Assert.AreEqual(SkillCooldown, skill.CooldownRemaining);
            CollectionAssert.AreEqual(
                new[] { "started active=True cooldown=8", "ended active=False remaining=0 cooldown=8 ready=False" },
                events);
        }

        [Test]
        public void Cooldown_CountsFromEnd_BlocksUntilItEnds()
        {
            var set = Set();
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));
            set.Tick(SkillDuration);

            set.Tick(SkillCooldown - 0.5f);
            Assert.IsFalse(set.CanUse(AbilitySlot.Skill2));
            Assert.IsFalse(set.TryUse(AbilitySlot.Skill2));
            Assert.AreEqual(0.5f, skill.CooldownRemaining);

            set.Tick(0.5f);
            Assert.AreEqual(0f, skill.CooldownRemaining);
            Assert.IsTrue(set.CanUse(AbilitySlot.Skill2));
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));
        }

        [Test]
        public void Cooldown_DurationEndsMidTick_LeftoverIsNotCounted()
        {
            var set = Set();
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));

            set.Tick(SkillDuration + 2f);

            Assert.IsFalse(skill.IsActive);
            Assert.AreEqual(SkillCooldown, skill.CooldownRemaining);

            set.Tick(1f);
            Assert.AreEqual(SkillCooldown - 1f, skill.CooldownRemaining);
        }

        [Test]
        public void Ended_ListenerReusesZeroCooldownAbility_NewEffectIsNotShortenedByThatTick()
        {
            var set = Set();
            FillGauge();
            Assert.IsTrue(set.TryUse(AbilitySlot.Ultimate));
            var starts = 0;
            ultimate.Started += _ => starts++;
            ultimate.Ended += _ =>
            {
                if (starts == 0)
                {
                    FillGauge();
                    Assert.IsTrue(set.TryUse(AbilitySlot.Ultimate));
                }
            };

            set.Tick(UltimateDuration + 2f);

            Assert.AreEqual(1, starts);
            Assert.IsTrue(ultimate.IsActive);
            Assert.AreEqual(UltimateDuration, ultimate.ActiveRemaining);
            Assert.AreEqual(0f, ultimate.CooldownRemaining);
        }

        [Test]
        public void ActiveAbility_CannotBeUsedAgainEvenWithoutCooldown()
        {
            var set = Set();
            FillGauge();
            Assert.IsTrue(set.TryUse(AbilitySlot.Ultimate));
            FillGauge();

            Assert.IsFalse(set.CanUse(AbilitySlot.Ultimate));

            set.Tick(UltimateDuration);
            Assert.IsTrue(set.CanUse(AbilitySlot.Ultimate));
        }

        [Test]
        public void ZeroDuration_StartsAndEndsImmediately()
        {
            var instant = new Ability(new AbilityDefinition(1f, 0f));
            var set = new AbilitySet(owner, gauge, instant, null, null, 0f);
            var events = new List<string>();
            instant.Started += _ => events.Add("started");
            instant.Ended += _ => events.Add("ended");

            Assert.IsTrue(set.TryUse(AbilitySlot.Skill1));

            CollectionAssert.AreEqual(new[] { "started", "ended" }, events);
            Assert.IsFalse(instant.IsActive);
            Assert.AreEqual(1f, instant.CooldownRemaining);

            // 쓰는 순간이 끝난 순간이라 바로 재사용 대기가 흐른다.
            set.Tick(0.5f);
            Assert.AreEqual(0.5f, instant.CooldownRemaining);
            Assert.IsFalse(set.TryUse(AbilitySlot.Skill1));
            set.Tick(0.5f);
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill1));
        }

        [Test]
        public void Tick_ZeroNegativeOrNaN_IsIgnored()
        {
            var set = Set(Gap);
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));

            set.Tick(0f);
            set.Tick(-1f);
            set.Tick(float.NaN);
            skill.Tick(float.NaN);

            Assert.AreEqual(Gap, set.SharedGapRemaining);
            Assert.AreEqual(SkillDuration, skill.ActiveRemaining);
            Assert.AreEqual(SkillCooldown, skill.CooldownRemaining);
        }

        // ---- 재사용 대기 초기화(시험용) ----

        [Test]
        public void ResetCooldown_AfterEffectEnds_CanUseAgainImmediately()
        {
            var set = Set();
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));
            set.Tick(SkillDuration);
            Assert.AreEqual(SkillCooldown, skill.CooldownRemaining);
            Assert.IsFalse(set.CanUse(AbilitySlot.Skill2));

            skill.ResetCooldown();

            Assert.AreEqual(0f, skill.CooldownRemaining);
            Assert.IsTrue(skill.IsReady);
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));
            Assert.AreEqual(SkillDuration, skill.ActiveRemaining);
        }

        [Test]
        public void ResetCooldown_WhileActive_DoesNothing()
        {
            var set = Set();
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));
            set.Tick(1f);
            var ended = false;
            skill.Ended += _ => ended = true;

            skill.ResetCooldown();

            Assert.IsFalse(ended);
            Assert.IsTrue(skill.IsActive);
            Assert.AreEqual(SkillDuration - 1f, skill.ActiveRemaining);
            Assert.AreEqual(SkillCooldown, skill.CooldownRemaining);
            Assert.IsFalse(set.CanUse(AbilitySlot.Skill2));

            // 효과가 끝나면 평소처럼 재사용 대기 전체를 센다.
            set.Tick(SkillDuration - 1f);
            Assert.AreEqual(SkillCooldown, skill.CooldownRemaining);
        }

        [Test]
        public void ResetCooldown_DoesNotTouchSharedGapOrGauge()
        {
            var set = Set(Gap);
            FillGauge();
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));

            ultimate.ResetCooldown();

            Assert.AreEqual(Gap, set.SharedGapRemaining);
            Assert.AreEqual(GaugeMax, gauge.Current);
            Assert.IsFalse(set.CanUse(AbilitySlot.Ultimate));
        }

        // ---- 궁극기 ----

        [Test]
        public void Ultimate_NotFull_CannotBeUsed()
        {
            var set = Set();
            gauge.Charge(new DamageInfo(GaugeMax - 1, DamageKind.NormalAttack, owner));

            Assert.IsFalse(set.CanUse(AbilitySlot.Ultimate));
            Assert.IsFalse(set.TryUse(AbilitySlot.Ultimate));
            Assert.AreEqual(GaugeMax - 1, gauge.Current);
            Assert.IsFalse(ultimate.IsActive);
        }

        [Test]
        public void Ultimate_Full_UsesAndEmptiesGauge()
        {
            var set = Set();
            FillGauge();
            var gaugeAtStart = -1;
            ultimate.Started += _ => gaugeAtStart = gauge.Current;

            Assert.IsTrue(set.TryUse(AbilitySlot.Ultimate));

            Assert.IsTrue(ultimate.IsActive);
            Assert.AreEqual(0, gauge.Current);
            Assert.AreEqual(0, gaugeAtStart);
        }

        [Test]
        public void SkillUse_DoesNotTouchGauge()
        {
            var set = Set();
            FillGauge();

            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));

            Assert.AreEqual(GaugeMax, gauge.Current);
        }

        // ---- 공용 간격 ----

        [Test]
        public void SharedGap_BlocksOtherSlotsUntilItEnds()
        {
            var set = Set(Gap);
            FillGauge();
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));
            Assert.AreEqual(Gap, set.SharedGapRemaining);

            set.Tick(Gap - 0.1f);
            Assert.IsFalse(set.CanUse(AbilitySlot.Ultimate));
            Assert.IsFalse(set.TryUse(AbilitySlot.Ultimate));
            Assert.AreEqual(GaugeMax, gauge.Current);

            // 간격만 본다. 스킬 2 효과가 아직 켜져 있어도 간격이 끝나면 쓸 수 있다.
            set.Tick(0.1f);
            Assert.IsTrue(skill.IsActive);
            Assert.AreEqual(0f, set.SharedGapRemaining);
            Assert.IsTrue(set.TryUse(AbilitySlot.Ultimate));
        }

        [Test]
        public void SharedGapZero_AllowsBackToBackUse()
        {
            var set = Set();
            FillGauge();

            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));
            Assert.IsTrue(set.TryUse(AbilitySlot.Ultimate));
        }

        // ---- 주인의 상태 ----

        [Test]
        public void OwnerDowned_CannotUse_ButActiveEffectRunsToEnd()
        {
            var set = Set();
            FillGauge();
            Assert.IsTrue(set.TryUse(AbilitySlot.Ultimate));
            var ended = false;
            ultimate.Ended += _ => ended = true;

            KillOwner();
            set.Tick(SkillCooldown);

            Assert.IsFalse(set.CanUse(AbilitySlot.Skill2));
            Assert.IsFalse(set.TryUse(AbilitySlot.Skill2));
            Assert.IsTrue(ended);

            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.IsTrue(set.TryUse(AbilitySlot.Skill2));
        }

        [Test]
        public void OwnerDowned_CannotUseUltimateAndGaugeStays()
        {
            var set = Set();
            FillGauge();
            KillOwner();

            Assert.IsFalse(set.TryUse(AbilitySlot.Ultimate));
            Assert.AreEqual(GaugeMax, gauge.Current);
        }

        [Test]
        public void OwnerRemoved_CannotUse()
        {
            var set = Set();
            owner.Remove();

            Assert.IsFalse(set.TryUse(AbilitySlot.Skill2));
        }
    }
}
