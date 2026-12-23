using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class AttackTests
    {
        private UnitRegistry registry;
        private Unit ember;
        private Unit enemy;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            ember = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(0, 0, 10));
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
        }

        private Attack Rifle()
        {
            return new Attack(ember, TestDefinitions.Rifle());
        }

        /// <summary>프레임마다 Tick한 뒤 TryFire를 한 번 부르는, 버튼을 누르고 있는 상황. 쏜 발 수를 돌려준다.</summary>
        private static int HoldFire(Attack attack, float seconds, float frameTime)
        {
            var frames = (int)(seconds / frameTime);
            var shots = 0;
            for (var i = 0; i < frames; i++)
            {
                attack.Tick(frameTime);
                if (attack.TryFire())
                {
                    shots++;
                }
            }

            return shots;
        }

        /// <summary>탄을 모두 쏜다. 마지막 발 직후 상태로 끝난다.</summary>
        private static void EmptyMagazine(Attack attack)
        {
            while (attack.Ammo > 0)
            {
                attack.Tick(attack.Definition.FireInterval);
                Assert.IsTrue(attack.TryFire());
            }
        }

        // ---- 생성과 인자 검사 ----

        [Test]
        public void NewAttack_HasFullMagazineAndDefaultMultipliers()
        {
            var attack = Rifle();

            Assert.AreSame(ember, attack.Owner);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
            Assert.IsFalse(attack.IsReloading);
            Assert.IsTrue(attack.CanFire);
            Assert.AreEqual(1f, attack.DamageMultiplier);
            Assert.AreEqual(1f, attack.FireRateMultiplier);
            Assert.AreEqual(1f, attack.ReloadSpeedMultiplier);
        }

        [Test]
        public void Constructor_NullOwner_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new Attack(null, TestDefinitions.Rifle()));
        }

        [Test]
        public void Multipliers_RejectZeroNegativeNaNAndInfinity()
        {
            var attack = Rifle();
            foreach (var bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => attack.DamageMultiplier = bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => attack.FireRateMultiplier = bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => attack.ReloadSpeedMultiplier = bad);
            }

            Assert.AreEqual(1f, attack.DamageMultiplier);
            Assert.AreEqual(1f, attack.FireRateMultiplier);
            Assert.AreEqual(1f, attack.ReloadSpeedMultiplier);
        }

        // ---- 발사 간격 ----

        [Test]
        public void TryFire_UsesOneRoundAndRaisesFired()
        {
            var attack = Rifle();
            var firedCount = 0;
            attack.Fired += _ => firedCount++;

            Assert.IsTrue(attack.TryFire());

            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 1, attack.Ammo);
            Assert.AreEqual(1, firedCount);
        }

        [Test]
        public void TryFire_WithinInterval_Fails()
        {
            var attack = Rifle();
            var firedCount = 0;
            attack.Fired += _ => firedCount++;
            attack.TryFire();

            attack.Tick(TestDefinitions.RifleFireInterval * 0.5f);

            Assert.IsFalse(attack.CanFire);
            Assert.IsFalse(attack.TryFire());
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 1, attack.Ammo);
            Assert.AreEqual(1, firedCount);

            attack.Tick(TestDefinitions.RifleFireInterval * 0.5f);
            Assert.IsTrue(attack.TryFire());
        }

        [Test]
        public void HoldingFire_ForOneSecond_FiresAboutEightShots_AtAnyFrameRate()
        {
            // 0.125초 간격이면 1초에 약 8발. 30fps처럼 간격이 프레임에 나눠떨어지지 않아도 넘친 시간이 이월되어 맞는다.
            Assert.AreEqual(8, HoldFire(Rifle(), 1f, 0.016f));
            Assert.AreEqual(8, HoldFire(Rifle(), 1f, 0.033f));
            Assert.AreEqual(8, HoldFire(Rifle(), 1f, 0.007f));
        }

        [Test]
        public void TryFire_AfterLongTick_CarriesAtMostOneExtraShot()
        {
            var attack = Rifle();
            attack.TryFire();

            // 간격 3개만큼이 한 번에 흘러도 이월은 간격 하나까지라, 이어서 쏠 수 있는 건 두 발이다.
            attack.Tick(TestDefinitions.RifleFireInterval * 3f);

            Assert.IsTrue(attack.TryFire());
            Assert.IsTrue(attack.TryFire());
            Assert.IsFalse(attack.TryFire());
        }

        [Test]
        public void FiringAfterRest_DoesNotBurst()
        {
            var attack = Rifle();
            attack.TryFire();

            // 5초 동안 쉬었다(프레임마다 Tick).
            for (var i = 0; i < 300; i++)
            {
                attack.Tick(1f / 60f);
            }

            // 쉰 시간이 쌓이지 않아서, 첫 발 다음 프레임에는 쏘지 못한다.
            Assert.IsTrue(attack.TryFire());
            attack.Tick(1f / 60f);
            Assert.IsFalse(attack.TryFire());

            // 이어서 0.5초 누르고 있으면 평소 속도(0.125초에 한 발)로만 나간다.
            var shots = HoldFire(attack, 0.5f, 1f / 60f);
            Assert.That(shots, Is.InRange(3, 4));
        }

        [Test]
        public void FiringAfterLongFrame_CarriesAtMostOneInterval()
        {
            var attack = Rifle();
            attack.TryFire();

            // 한 프레임이 5초(멈춤)여도 몰아서 나가지 않는다.
            attack.Tick(5f);
            var shots = HoldFire(attack, 0.5f, 1f / 60f);

            // 이월된 간격 하나로 처음 두 발이 붙어 나가고, 그 뒤는 0.125초에 한 발.
            Assert.That(shots, Is.InRange(4, 5));
        }

        // ---- 탄창과 재장전 ----

        [Test]
        public void LastRound_DoesNotStartReloadByItself()
        {
            var attack = Rifle();

            EmptyMagazine(attack);

            Assert.AreEqual(0, attack.Ammo);
            Assert.IsFalse(attack.IsReloading);
            Assert.IsFalse(attack.CanFire);
        }

        [Test]
        public void TryFire_WithEmptyMagazine_StartsReloadAndFails()
        {
            var attack = Rifle();
            var reloadStartedCount = 0;
            var firedCount = 0;
            attack.ReloadStarted += _ => reloadStartedCount++;
            EmptyMagazine(attack);
            attack.Fired += _ => firedCount++;
            attack.Tick(TestDefinitions.RifleFireInterval);

            Assert.IsFalse(attack.TryFire());
            Assert.IsTrue(attack.IsReloading);
            Assert.AreEqual(1, reloadStartedCount);

            // 재장전 중에 다시 눌러도 재장전을 새로 시작하지 않는다.
            Assert.IsFalse(attack.TryFire());
            Assert.AreEqual(1, reloadStartedCount);
            Assert.AreEqual(0, firedCount);
        }

        [Test]
        public void Reload_FinishesAfterReloadTime_WithFullMagazine()
        {
            var attack = Rifle();
            var reloadedCount = 0;
            attack.Reloaded += _ => reloadedCount++;
            EmptyMagazine(attack);
            attack.TryFire();

            attack.Tick(1.5f);
            Assert.IsTrue(attack.IsReloading);
            Assert.IsFalse(attack.CanFire);
            Assert.IsFalse(attack.TryFire());
            Assert.AreEqual(0, reloadedCount);

            attack.Tick(0.6f);
            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
            Assert.AreEqual(1, reloadedCount);
            Assert.IsTrue(attack.TryFire());
        }

        [Test]
        public void ManualReload_BlocksFiringUntilDone()
        {
            var attack = Rifle();
            attack.TryFire();
            attack.Tick(TestDefinitions.RifleFireInterval);

            Assert.IsTrue(attack.StartReload());

            Assert.IsTrue(attack.IsReloading);
            Assert.IsFalse(attack.CanFire);
            Assert.IsFalse(attack.TryFire());
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 1, attack.Ammo);

            attack.Tick(TestDefinitions.RifleReloadTime + 0.01f);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
            Assert.IsTrue(attack.CanFire);
        }

        [Test]
        public void StartReload_RefusedWhenFullAlreadyReloadingNoMagazineOrOwnerDown()
        {
            var full = Rifle();
            Assert.IsFalse(full.StartReload());

            var reloading = Rifle();
            reloading.TryFire();
            Assert.IsTrue(reloading.StartReload());
            Assert.IsFalse(reloading.StartReload());

            var axe = new Attack(enemy, TestDefinitions.Axe());
            Assert.IsFalse(axe.StartReload());

            var ownerDown = Rifle();
            ownerDown.TryFire();
            Kill(ember);
            Assert.IsFalse(ownerDown.StartReload());
            Assert.IsFalse(ownerDown.IsReloading);
        }

        [Test]
        public void StartReload_RaisesReloadStarted()
        {
            var attack = Rifle();
            var events = new List<string>();
            attack.ReloadStarted += _ => events.Add("ReloadStarted");
            attack.Reloaded += _ => events.Add("Reloaded");
            attack.TryFire();

            attack.StartReload();
            attack.Tick(TestDefinitions.RifleReloadTime + 0.01f);

            CollectionAssert.AreEqual(new[] { "ReloadStarted", "Reloaded" }, events);
        }

        // ---- 배율 ----

        [Test]
        public void DamageMultiplier_ScalesDamage_AndKeepsAtLeastOne()
        {
            var attack = Rifle();

            // 15 × 1.5 = 22.5 → 23.
            attack.DamageMultiplier = 1.5f;
            attack.ApplyHit(enemy, 10f);
            Assert.AreEqual(TestDefinitions.MaxHealth - 23, enemy.CurrentHealth);

            // 15 × 0.01 = 0.15 → 최소 1.
            attack.DamageMultiplier = 0.01f;
            attack.ApplyHit(enemy, 10f);
            Assert.AreEqual(TestDefinitions.MaxHealth - 24, enemy.CurrentHealth);
        }

        [TestCase(3, 1.5f, 5)]
        [TestCase(5, 1.5f, 8)]
        [TestCase(25, 1.5f, 38)]
        [TestCase(5, 2.5f, 13)]
        [TestCase(15, 1.3f, 20)]
        [TestCase(15, 1.2f, 18)]
        [TestCase(15, 1.29f, 19)]
        [TestCase(50, 0.29f, 15)]
        [TestCase(90, 0.35f, 32)]
        [TestCase(350, 0.57f, 200)]
        [TestCase(100, 1.265f, 127)]
        public void DamageMultiplier_RoundsHalfAwayFromZero(int damage, float multiplier, int expected)
        {
            // 적 체력(100)보다 큰 피해도 있으므로 체력 대신 거점이 받은 피해량으로 본다.
            var attack = new Attack(ember, new AttackDefinition(damage, 0.1f, 60f, 0, 0f));
            attack.DamageMultiplier = multiplier;
            var gate = new Gate(Team.Enemy, int.MaxValue);
            var amounts = new List<int>();
            gate.Damaged += (_, info) => amounts.Add(info.Amount);

            attack.ApplyHit(gate, 10f);

            CollectionAssert.AreEqual(new[] { expected }, amounts);
        }

        [Test]
        public void DamageMultiplier_JustBelowHalfFromFloatError_StillRoundsUp()
        {
            // 1.3f보다 float 한 칸 아래. 배율을 곱하고 나누며 오차가 쌓여 15 × 배율이 19.4999…가 되어도 20이어야 한다.
            const float drifted = 1.2999998f;
            Assert.Less(drifted, 1.3f);
            Assert.Less(15f * drifted, 19.5f);
            var attack = new Attack(ember, new AttackDefinition(15, 0.1f, 60f, 0, 0f));
            attack.DamageMultiplier = drifted;

            attack.ApplyHit(enemy, 10f);

            Assert.AreEqual(TestDefinitions.MaxHealth - 20, enemy.CurrentHealth);
        }

        [TestCase(50000, 1f, 50000)]
        [TestCase(100000, 1f, 100000)]
        [TestCase(50000, 1.3f, 65000)]
        [TestCase(10, 1e30f, int.MaxValue)]
        [TestCase(2147354806, 1.00005984f, int.MaxValue)] // 배율을 1.0001로 올리면 int.MaxValue를 넘는다.
        public void DamageMultiplier_LargeDamage_RoundsExactly(int damage, float multiplier, int expected)
        {
            var attack = new Attack(ember, new AttackDefinition(damage, 0.1f, 60f, 0, 0f));
            attack.DamageMultiplier = multiplier;
            var gate = new Gate(Team.Enemy, int.MaxValue);
            var amounts = new List<int>();
            gate.Damaged += (_, info) => amounts.Add(info.Amount);

            attack.ApplyHit(gate, 10f);

            CollectionAssert.AreEqual(new[] { expected }, amounts);
        }

        [Test]
        public void DamageMultiplier_Stacked_RoundsHalfUp()
        {
            // 1.2f × 1.15f는 float로 1.38 근처. 75 × 1.38 = 103.5 → 104.
            var attack = new Attack(ember, new AttackDefinition(75, 0.1f, 60f, 0, 0f));
            attack.DamageMultiplier *= 1.2f;
            attack.DamageMultiplier *= 1.15f;
            var gate = new Gate(Team.Enemy, int.MaxValue);
            var amounts = new List<int>();
            gate.Damaged += (_, info) => amounts.Add(info.Amount);

            attack.ApplyHit(gate, 10f);

            CollectionAssert.AreEqual(new[] { 104 }, amounts);
        }

        [Test]
        public void FireRateMultiplier_ShortensInterval()
        {
            var attack = Rifle();
            attack.FireRateMultiplier = 2f;

            Assert.AreEqual(16, HoldFire(attack, 1f, 0.016f));
        }

        [Test]
        public void ReloadSpeedMultiplier_ShortensReload()
        {
            var attack = Rifle();
            attack.ReloadSpeedMultiplier = 2f;
            attack.TryFire();
            attack.StartReload();

            attack.Tick(0.9f);
            Assert.IsTrue(attack.IsReloading);

            attack.Tick(0.2f);
            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
        }

        [Test]
        public void ReloadSpeedMultiplier_RaisedDuringReload_SpeedsUpOnlyRemainder()
        {
            // 재장전 2초. 1초를 1배로 진행하면 1초가 남고, 2배로 올리면 남은 부분은 0.5초에 끝난다.
            var attack = Rifle();
            attack.TryFire();
            attack.StartReload();

            attack.Tick(1f);
            attack.ReloadSpeedMultiplier = 2f;

            attack.Tick(0.49f);
            Assert.IsTrue(attack.IsReloading);

            attack.Tick(0.02f);
            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
        }

        [Test]
        public void ReloadSpeedMultiplier_LoweredDuringReload_RemainderAtNormalSpeed()
        {
            // 2배로 0.5초 진행하면 기본 시간 1초가 줄어 1초가 남고, 1배로 되돌리면 남은 부분은 1초가 걸린다.
            var attack = Rifle();
            attack.ReloadSpeedMultiplier = 2f;
            attack.TryFire();
            attack.StartReload();

            attack.Tick(0.5f);
            attack.ReloadSpeedMultiplier = 1f;

            attack.Tick(0.99f);
            Assert.IsTrue(attack.IsReloading);

            attack.Tick(0.02f);
            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
        }

        [Test]
        public void ReloadProgress_FollowsRemainingReload_AtTheMultiplierInEffect()
        {
            // #245: 재장전 2초. 진행은 0에서 시작해 1배로 0.5초에 0.25, 1.3배(방울 호령)로 올린 뒤 0.5초에 0.25 + 0.325.
            // 1에 닿는 Tick에 재장전이 끝나 0으로 돌아간다.
            var attack = Rifle();
            Assert.AreEqual(0f, attack.ReloadProgress);
            attack.TryFire();
            attack.StartReload();
            Assert.AreEqual(0f, attack.ReloadProgress);

            attack.Tick(0.5f);
            Assert.AreEqual(0.25f, attack.ReloadProgress, 1e-5f);

            attack.ReloadSpeedMultiplier = 1.3f;
            attack.Tick(0.5f);
            Assert.AreEqual(0.575f, attack.ReloadProgress, 1e-5f);

            // 남은 0.425 × 2초 = 0.85초 ÷ 1.3 ≈ 0.654초.
            attack.Tick(0.65f);
            Assert.IsTrue(attack.IsReloading);
            Assert.That(attack.ReloadProgress, Is.GreaterThan(0.99f).And.LessThan(1f));

            attack.Tick(0.01f);
            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
            Assert.AreEqual(0f, attack.ReloadProgress);
        }

        // ---- 탄을 쓰지 않는 효과 ----

        [Test]
        public void AmmoFreeCount_DefaultsToZero_RejectsNegative()
        {
            var attack = Rifle();

            Assert.AreEqual(0, attack.AmmoFreeCount);
            Assert.Throws<ArgumentOutOfRangeException>(() => attack.AmmoFreeCount = -1);
            Assert.AreEqual(0, attack.AmmoFreeCount);
        }

        [Test]
        public void AmmoFreeCount_Positive_FiresWithoutUsingAmmo_EvenWhenEmpty()
        {
            var attack = Rifle();
            EmptyMagazine(attack);
            var reloadStartedCount = 0;
            attack.ReloadStarted += _ => reloadStartedCount++;

            attack.AmmoFreeCount = 2;
            attack.Tick(TestDefinitions.RifleFireInterval);
            Assert.IsTrue(attack.CanFire);
            Assert.IsTrue(attack.TryFire());
            Assert.IsFalse(attack.TryFire());
            Assert.AreEqual(0, attack.Ammo);
            Assert.AreEqual(0, reloadStartedCount);

            // 하나가 꺼져도 남은 효과가 있으면 그대로다.
            attack.AmmoFreeCount = 1;
            attack.Tick(TestDefinitions.RifleFireInterval);
            Assert.IsTrue(attack.TryFire());

            attack.AmmoFreeCount = 0;
            attack.Tick(TestDefinitions.RifleFireInterval);
            Assert.IsFalse(attack.CanFire);
            Assert.IsFalse(attack.TryFire());
            Assert.AreEqual(1, reloadStartedCount);
        }

        // ---- 주인의 상태 ----

        [Test]
        public void OwnerDowned_CannotFire_AndDoesNotStartReload()
        {
            var attack = Rifle();
            EmptyMagazine(attack);
            attack.Tick(TestDefinitions.RifleFireInterval);
            Kill(ember);

            Assert.IsFalse(attack.CanFire);
            Assert.IsFalse(attack.TryFire());
            Assert.IsFalse(attack.IsReloading);
        }

        [Test]
        public void OwnerDowned_WithAmmo_CannotFire_UntilRevived()
        {
            var attack = Rifle();
            Kill(ember);

            Assert.IsFalse(attack.CanFire);
            Assert.IsFalse(attack.TryFire());
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);

            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.IsTrue(attack.TryFire());
        }

        [Test]
        public void OwnerRevived_PartlyUsedMagazine_IsFull()
        {
            var attack = Rifle();
            attack.Tick(TestDefinitions.RifleFireInterval);
            Assert.IsTrue(attack.TryFire());
            attack.Tick(TestDefinitions.RifleFireInterval);
            Assert.IsTrue(attack.TryFire());
            Kill(ember);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 2, attack.Ammo);

            Assert.IsTrue(ember.Revive(Vector3.Zero, TestDefinitions.MaxHealth));

            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
            Assert.IsFalse(attack.IsReloading);
        }

        [Test]
        public void OwnerRevived_WhileReloading_StopsReload_AndMagazineIsFull()
        {
            var attack = Rifle();
            var reloadedCount = 0;
            attack.Reloaded += _ => reloadedCount++;
            EmptyMagazine(attack);
            Assert.IsTrue(attack.StartReload());
            attack.Tick(TestDefinitions.RifleReloadTime * 0.5f);
            Kill(ember);
            Assert.IsTrue(attack.IsReloading);

            Assert.IsTrue(ember.Revive(Vector3.Zero, TestDefinitions.MaxHealth));

            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
            Assert.IsTrue(attack.CanFire);
            Assert.IsTrue(attack.TryFire());

            // 끝낸 재장전이 남은 시간 뒤에 다시 끝나지 않는다.
            attack.Tick(TestDefinitions.RifleReloadTime);
            Assert.AreEqual(0, reloadedCount);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 1, attack.Ammo);
        }

        [Test]
        public void OwnerRevived_ByAutoRevive_MagazineIsFull()
        {
            var attack = Rifle();
            EmptyMagazine(attack);
            Kill(ember);

            registry.Tick(TestDefinitions.PlayerReviveDelay);

            Assert.AreEqual(UnitLifeState.Alive, ember.State);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
        }

        [Test]
        public void OwnerRemoved_CannotFire()
        {
            var attack = Rifle();
            ember.Remove();

            Assert.IsFalse(attack.CanFire);
            Assert.IsFalse(attack.TryFire());
        }

        // ---- 명중 ----

        [Test]
        public void ApplyHit_DamagesTarget_WithNormalAttackFromOwner()
        {
            var attack = Rifle();
            var received = new List<DamageInfo>();
            enemy.Damaged += (_, damage) => received.Add(damage);

            var result = attack.ApplyHit(enemy, 10f);

            Assert.AreEqual(AttackHitResult.Applied, result);
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.RifleDamage, enemy.CurrentHealth);
            Assert.AreEqual(1, received.Count);
            Assert.AreEqual(TestDefinitions.RifleDamage, received[0].Amount);
            Assert.AreEqual(DamageKind.NormalAttack, received[0].Kind);
            Assert.AreSame(ember, received[0].Attacker);
        }

        [Test]
        public void ApplyHit_NullTarget_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => Rifle().ApplyHit(null, 1f));
        }

        [Test]
        public void ApplyHit_TargetThatCannotBeDamaged_IsRejected()
        {
            var attack = Rifle();
            Kill(enemy);
            var gate = new Gate(Team.Enemy, 10);
            gate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            Assert.AreEqual(AttackHitResult.TargetCannotBeDamaged, attack.ApplyHit(enemy, 10f));
            Assert.AreEqual(AttackHitResult.TargetCannotBeDamaged, attack.ApplyHit(gate, 10f));
        }

        [Test]
        public void ApplyHit_SameTeam_IsRejected()
        {
            var attack = Rifle();
            var ally = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var ownGate = new Gate(Team.Player, 500);

            Assert.AreEqual(AttackHitResult.SameTeam, attack.ApplyHit(ally, 10f));
            Assert.AreEqual(AttackHitResult.SameTeam, attack.ApplyHit(ownGate, 10f));
            Assert.AreEqual(AttackHitResult.SameTeam, attack.ApplyHit(ember, 0f));
            Assert.AreEqual(TestDefinitions.MaxHealth, ally.CurrentHealth);
            Assert.AreEqual(500, ownGate.CurrentDurability);
        }

        [Test]
        public void ApplyHit_BeyondRangeOrNaN_IsRejected_RangeItselfIsAccepted()
        {
            var attack = Rifle();

            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(enemy, TestDefinitions.RifleRange));
            Assert.AreEqual(AttackHitResult.OutOfRange, attack.ApplyHit(enemy, TestDefinitions.RifleRange + 0.01f));
            Assert.AreEqual(AttackHitResult.OutOfRange, attack.ApplyHit(enemy, float.NaN));
            Assert.AreEqual(AttackHitResult.OutOfRange, attack.ApplyHit(enemy, float.PositiveInfinity));
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.RifleDamage, enemy.CurrentHealth);
        }

        [Test]
        public void ApplyHit_ChecksInOrder_CannotBeDamaged_SameTeam_Range()
        {
            var attack = Rifle();
            var ally = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            Kill(ally);

            Assert.AreEqual(AttackHitResult.TargetCannotBeDamaged, attack.ApplyHit(ally, 999f));

            var aliveAlly = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            Assert.AreEqual(AttackHitResult.SameTeam, attack.ApplyHit(aliveAlly, 999f));
        }

        [Test]
        public void ApplyHit_IgnoresAmmoIntervalAndOwnerState()
        {
            // 투척물처럼 쏜 뒤 날아가서 맞는 공격: 맞는 순간 탄이 없거나, 간격 중이거나, 주인이 쓰러졌을 수 있다.
            var attack = Rifle();
            EmptyMagazine(attack);
            attack.TryFire();
            Assert.IsTrue(attack.IsReloading);
            Kill(ember);

            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(enemy, 10f));
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.RifleDamage, enemy.CurrentHealth);
        }

        // ---- 적의 공격도 같은 인터페이스 ----

        [Test]
        public void EnemyAxe_WithoutMagazine_NeverRunsOutOrReloads()
        {
            var axe = new Attack(enemy, TestDefinitions.Axe());
            var reloadStartedCount = 0;
            axe.ReloadStarted += _ => reloadStartedCount++;

            for (var i = 0; i < 50; i++)
            {
                Assert.IsTrue(axe.TryFire());
                Assert.IsFalse(axe.TryFire());
                axe.Tick(TestDefinitions.AxeFireInterval);
            }

            Assert.IsFalse(axe.IsReloading);
            Assert.AreEqual(0, reloadStartedCount);
        }

        [Test]
        public void EnemyAxe_DamagesGateAndPlayerThroughSameInterface()
        {
            var axe = new Attack(enemy, TestDefinitions.Axe());
            var gate = new Gate(Team.Player, 500);
            var received = new List<DamageInfo>();
            gate.Damaged += (_, damage) => received.Add(damage);
            ember.Damaged += (_, damage) => received.Add(damage);
            var targets = new IDamageable[] { gate, ember };

            // 판정 쪽은 대상의 종류를 모르고 같은 호출로 때린다.
            foreach (var target in targets)
            {
                Assert.IsTrue(axe.TryFire());
                Assert.AreEqual(AttackHitResult.Applied, axe.ApplyHit(target, 1.5f));
                axe.Tick(TestDefinitions.AxeFireInterval);
            }

            Assert.AreEqual(500 - TestDefinitions.AxeDamage, gate.CurrentDurability);
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.AxeDamage, ember.CurrentHealth);
            Assert.AreEqual(2, received.Count);
            foreach (var damage in received)
            {
                Assert.AreEqual(TestDefinitions.AxeDamage, damage.Amount);
                Assert.AreEqual(DamageKind.NormalAttack, damage.Kind);
                Assert.AreSame(enemy, damage.Attacker);
            }
        }

        [Test]
        public void EnemyAxe_RejectsOwnGateAndOutOfReach()
        {
            var axe = new Attack(enemy, TestDefinitions.Axe());
            var enemyGate = new Gate(Team.Enemy, 500);

            Assert.AreEqual(AttackHitResult.SameTeam, axe.ApplyHit(enemyGate, 1f));
            Assert.AreEqual(AttackHitResult.OutOfRange, axe.ApplyHit(ember, TestDefinitions.AxeRange + 1f));
            Assert.AreEqual(TestDefinitions.MaxHealth, ember.CurrentHealth);
        }

        [Test]
        public void PlayerRifle_AndEnemyAxe_FightEachOther()
        {
            var rifle = Rifle();
            var axe = new Attack(enemy, TestDefinitions.Axe());

            Assert.IsTrue(rifle.TryFire());
            Assert.AreEqual(AttackHitResult.Applied, rifle.ApplyHit(enemy, 1f));
            Assert.IsTrue(axe.TryFire());
            Assert.AreEqual(AttackHitResult.Applied, axe.ApplyHit(ember, 1f));

            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.RifleDamage, enemy.CurrentHealth);
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.AxeDamage, ember.CurrentHealth);
        }
    }
}
