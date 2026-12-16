using Game.Core;
using Game.Data;
using NUnit.Framework;

namespace Game.Runtime.Tests
{
    // 코어 Hero로 채우는 스킬 뷰(#212)가 자리마다 값을 그대로 넘기는지 본다. 엠버가 아닌 아무 Hero로 만든다(캐릭터 종류와 상관없다).
    public class CoreAbilitiesViewTests
    {
        private const int GaugeMax = 200;

        private UnitRegistry registry;
        private Unit owner;
        private Hero hero;
        private CoreAbilitiesView view;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            owner = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var gauge = new UltimateGauge(registry, owner, GaugeMax, autoChargePerSecond: 0);
            var abilities = new AbilitySet(owner, gauge,
                new Ability(new AbilityDefinition(5f, 2f)),
                new Ability(new AbilityDefinition(3f, 0f)),
                new Ability(new AbilityDefinition(0f, 4f)),
                0f);
            hero = new Hero(owner, new Attack(owner, new AttackDefinition(10, 0.1f, 50f, 0, 0f)), gauge, abilities);
            view = new CoreAbilitiesView(hero, new AbilitySlotNames("가", "나", "다"));
        }

        private void FillGauge()
        {
            hero.Gauge.Charge(new DamageInfo(GaugeMax, DamageKind.NormalAttack, owner));
        }

        [Test]
        public void Get_Ready_PassesNamesTotalsAndCanUse()
        {
            var skill1 = view.Get(AbilitySlot.Skill1);
            Assert.That(skill1.IsAssigned, Is.True);
            Assert.That(skill1.Name, Is.EqualTo("가"));
            Assert.That(skill1.IsActive, Is.False);
            Assert.That(skill1.Duration, Is.EqualTo(2f));
            Assert.That(skill1.Cooldown, Is.EqualTo(5f));
            Assert.That(skill1.CooldownRemaining, Is.EqualTo(0f));
            Assert.That(skill1.CanUse, Is.True);
            Assert.That(view.Get(AbilitySlot.Skill2).Name, Is.EqualTo("나"));
            Assert.That(view.Get(AbilitySlot.Ultimate).Name, Is.EqualTo("다"));

            // 게이지가 비어 있으면 궁극기는 쓸 수 없다.
            Assert.That(view.Get(AbilitySlot.Ultimate).CanUse, Is.False);
        }

        [Test]
        public void Get_ActiveThenCooldown_PassesRemainingTimes()
        {
            Assert.That(hero.Abilities.TryUse(AbilitySlot.Skill1), Is.True);
            hero.Abilities.Tick(0.5f);

            var active = view.Get(AbilitySlot.Skill1);
            Assert.That(active.IsActive, Is.True);
            Assert.That(active.ActiveRemaining, Is.EqualTo(1.5f).Within(1e-5f));
            Assert.That(active.CanUse, Is.False);

            // 지속이 끝난 순간부터 재사용 대기를 센다.
            hero.Abilities.Tick(1.5f);
            hero.Abilities.Tick(1f);
            var cooling = view.Get(AbilitySlot.Skill1);
            Assert.That(cooling.IsActive, Is.False);
            Assert.That(cooling.ActiveRemaining, Is.EqualTo(0f));
            Assert.That(cooling.CooldownRemaining, Is.EqualTo(4f).Within(1e-5f));
            Assert.That(cooling.CanUse, Is.False);
        }

        [Test]
        public void Gauge_PassesCurrentAndMax_AndUltimateUsableWhenFull()
        {
            hero.Gauge.Charge(new DamageInfo(50, DamageKind.NormalAttack, owner));
            Assert.That(view.GaugeCurrent, Is.EqualTo(50));
            Assert.That(view.GaugeMax, Is.EqualTo(GaugeMax));

            FillGauge();
            Assert.That(view.GaugeCurrent, Is.EqualTo(GaugeMax));
            Assert.That(view.Get(AbilitySlot.Ultimate).CanUse, Is.True);

            Assert.That(hero.Abilities.TryUse(AbilitySlot.Ultimate), Is.True);
            var ultimate = view.Get(AbilitySlot.Ultimate);
            Assert.That(ultimate.IsActive, Is.True);
            Assert.That(ultimate.ActiveRemaining, Is.EqualTo(4f));
            Assert.That(view.GaugeCurrent, Is.EqualTo(0));
        }

        [Test]
        public void Get_EmptySlot_ReturnsUnassigned()
        {
            var gauge = new UltimateGauge(registry, owner, GaugeMax);
            var abilities = new AbilitySet(owner, gauge, new Ability(new AbilityDefinition(1f, 0f)), null, null, 0f);
            var partial = new CoreAbilitiesView(
                new Hero(owner, new Attack(owner, new AttackDefinition(10, 0.1f, 50f, 0, 0f)), gauge, abilities),
                default);

            Assert.That(partial.Get(AbilitySlot.Skill1).IsAssigned, Is.True);
            Assert.That(partial.Get(AbilitySlot.Skill1).Name, Is.EqualTo(string.Empty));
            Assert.That(partial.Get(AbilitySlot.Skill2).IsAssigned, Is.False);
            Assert.That(partial.Get(AbilitySlot.Ultimate).IsAssigned, Is.False);
        }

        [Test]
        public void Get_OwnerDowned_ReadyButCannotUse()
        {
            owner.TakeDamage(new DamageInfo(owner.CurrentHealth, DamageKind.NormalAttack));

            var skill1 = view.Get(AbilitySlot.Skill1);
            Assert.That(skill1.CooldownRemaining, Is.EqualTo(0f));
            Assert.That(skill1.IsActive, Is.False);
            Assert.That(skill1.CanUse, Is.False);
        }
    }
}
