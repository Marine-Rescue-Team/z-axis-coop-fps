using System;
using Game.Core;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>고드름의 단계(#359): 형성 중 → 파괴 가능 → 낙하 → 재생성 대기.</summary>
    public class IcicleTests
    {
        private Icicle icicle;
        private int landed;

        [SetUp]
        public void SetUp()
        {
            icicle = new Icicle(new IcicleSettings(100, 5f, 0.7f, 60f, 150, 2.5f));
            landed = 0;
            icicle.Landed += _ => landed++;
        }

        [Test]
        public void FourStates_Repeat()
        {
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Off));
            for (var i = 1; i <= 2; i++)
            {
                icicle.TurnOn();
                Assert.That(icicle.State, Is.EqualTo(IcicleState.Forming));
                icicle.Tick(4.9f);
                Assert.That(icicle.State, Is.EqualTo(IcicleState.Forming));
                icicle.Tick(0.2f);
                Assert.That(icicle.State, Is.EqualTo(IcicleState.Ready));
                Assert.That(icicle.CurrentHealth, Is.EqualTo(100));

                Hit(100);
                Assert.That(icicle.State, Is.EqualTo(IcicleState.Falling));
                icicle.Tick(0.6f);
                Assert.That(landed, Is.EqualTo(i - 1));
                icicle.Tick(0.2f);
                Assert.That(landed, Is.EqualTo(i));
                Assert.That(icicle.State, Is.EqualTo(IcicleState.Regrowing));
                icicle.Tick(59f);
                Assert.That(icicle.State, Is.EqualTo(IcicleState.Regrowing));
                icicle.Tick(1.1f);
            }

            Assert.That(icicle.State, Is.EqualTo(IcicleState.Forming));
        }

        [Test]
        public void Ready_DoesNotFallByItself()
        {
            MakeReady();
            icicle.Tick(1000f);
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Ready));
            Assert.That(landed, Is.Zero);
        }

        [Test]
        public void Damage_CountsOnlyWhenReady()
        {
            icicle.TurnOn();
            Assert.That(icicle.CanBeDamaged, Is.False);
            Hit(1000);
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Forming));

            icicle.Tick(5f);
            Hit(60);
            Assert.That(icicle.CurrentHealth, Is.EqualTo(40));
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Ready));
            Hit(60);
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Falling));
            Assert.That(icicle.CanBeDamaged, Is.False);

            // 떨어지는 중에 또 맞아도 처음부터 다시 떨어지지 않는다.
            icicle.Tick(0.5f);
            Hit(1000);
            icicle.Tick(0.3f);
            Assert.That(landed, Is.EqualTo(1));
        }

        [Test]
        public void TurnOff_WhileFalling_FinishesTheFallFirst()
        {
            MakeReady();
            Hit(100);
            icicle.TurnOff();
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Falling));
            icicle.Tick(1f);
            Assert.That(landed, Is.EqualTo(1));
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Off));

            MakeReady();
            icicle.TurnOff();
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Off));
            icicle.Tick(100f);
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Off));
        }

        [Test]
        public void Reset_StopsAFall()
        {
            MakeReady();
            Hit(100);
            icicle.Reset();
            icicle.Tick(10f);
            Assert.That(icicle.State, Is.EqualTo(IcicleState.Off));
            Assert.That(landed, Is.Zero);
        }

        [Test]
        public void Settings_RejectBadValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new IcicleSettings(0, 5f, 0.7f, 60f, 1, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new IcicleSettings(1, float.NaN, 0.7f, 60f, 1, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new IcicleSettings(1, 5f, 0.7f, 60f, 1, 0f));
        }

        private void MakeReady()
        {
            icicle.TurnOn();
            icicle.Tick(5f);
        }

        private void Hit(int amount)
        {
            icicle.TakeDamage(new DamageInfo(amount, DamageKind.NormalAttack));
        }
    }
}
