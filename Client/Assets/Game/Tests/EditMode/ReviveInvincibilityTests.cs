using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>
    /// 부활 직후 무적. 어떤 경로로 부활하든 Definition.ReviveInvincibleDuration초 동안 피해를 받지 않는다.
    /// 경계: 부활 뒤 정확히 그 시간이 흐르면 무적이 끝나 바로 피해를 받는다.
    /// </summary>
    public class ReviveInvincibilityTests
    {
        private const float Duration = TestDefinitions.PlayerReviveInvincibleDuration;
        private static readonly Vector3 GateFront = new Vector3(0, 0, -20);

        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            registry.SetRevivePoint(Team.Player, GateFront);
        }

        /// <summary>DamageInfo는 여기서만 만든다. 생성자가 바뀌면 이곳만 고친다.</summary>
        private static DamageInfo Damage(int amount)
        {
            return new DamageInfo(amount, DamageKind.NormalAttack);
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(Damage(unit.CurrentHealth));
        }

        /// <summary>쓰러뜨린 뒤 자동 부활 시간만큼 Tick해 되살린 무적 플레이어.</summary>
        private Unit AutoRevivedPlayer()
        {
            var player = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Player, Vector3.Zero);
            Kill(player);
            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.AreEqual(UnitLifeState.Alive, player.State);
            return player;
        }

        // ---- 부활 경로마다 무적이 시작된다 ----

        [Test]
        public void NewUnit_IsNotInvincible()
        {
            var player = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Player, Vector3.Zero);

            Assert.IsFalse(player.IsInvincible);
            Assert.AreEqual(0f, player.InvincibleRemaining);
            Assert.IsTrue(player.CanBeDamaged);
        }

        [Test]
        public void UnitRevive_StartsInvincibility()
        {
            var player = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Player, Vector3.Zero);
            Kill(player);

            Assert.IsTrue(player.Revive(new Vector3(1, 2, 3), 30));

            Assert.IsTrue(player.IsInvincible);
            Assert.AreEqual(Duration, player.InvincibleRemaining);
            Assert.IsFalse(player.CanBeDamaged);
        }

        [Test]
        public void RegistryRevive_StartsInvincibility()
        {
            var player = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Player, Vector3.Zero);
            Kill(player);

            Assert.IsTrue(registry.Revive(player));

            Assert.IsTrue(player.IsInvincible);
            Assert.AreEqual(Duration, player.InvincibleRemaining);
        }

        [Test]
        public void AutoRevive_StartsFullInvincibility_NotReducedBySameTick()
        {
            var player = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Player, Vector3.Zero);
            Kill(player);

            // 부활 시점을 1초 넘긴 Tick이어도 그 1초는 무적에서 빼지 않는다.
            registry.Tick(TestDefinitions.PlayerReviveDelay + 1f);

            Assert.AreEqual(UnitLifeState.Alive, player.State);
            Assert.AreEqual(Duration, player.InvincibleRemaining);
        }

        [Test]
        public void AutoReviveViaMatchTick_StartsInvincibility()
        {
            var match = new Match(5000);
            match.Registry.SetRevivePoint(Team.Player, GateFront);
            var player = match.AddPlayer(TestDefinitions.InvinciblePlayer(), Vector3.Zero);
            match.Start();
            Kill(player);

            match.Tick(TestDefinitions.PlayerReviveDelay);

            Assert.AreEqual(UnitLifeState.Alive, player.State);
            Assert.AreEqual(Duration, player.InvincibleRemaining);

            match.Tick(Duration);

            Assert.IsFalse(player.IsInvincible);
        }

        [Test]
        public void RevivedListener_SeesRevivePointAndInvincibility()
        {
            var player = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Player, Vector3.Zero);
            Kill(player);
            var seenPositions = new List<Vector3>();
            var seenInvincible = new List<bool>();
            player.Revived += unit =>
            {
                seenPositions.Add(unit.Position);
                seenInvincible.Add(unit.IsInvincible);
            };
            registry.UnitRevived += unit =>
            {
                seenPositions.Add(unit.Position);
                seenInvincible.Add(unit.IsInvincible);
            };

            registry.Tick(TestDefinitions.PlayerReviveDelay);

            // Unity 쪽은 Revived(또는 UnitRevived)를 듣고 Position으로 캐릭터를 옮기면 된다.
            CollectionAssert.AreEqual(new[] { GateFront, GateFront }, seenPositions);
            CollectionAssert.AreEqual(new[] { true, true }, seenInvincible);
        }

        // ---- 무적 중에는 피해를 받지 않는다 ----

        [Test]
        public void Invincible_IgnoresDamage_WithoutDamagedEvent()
        {
            var player = AutoRevivedPlayer();
            var health = player.CurrentHealth;
            var damagedCount = 0;
            var downedCount = 0;
            player.Damaged += (_, _) => damagedCount++;
            player.Downed += _ => downedCount++;

            player.TakeDamage(Damage(10));
            player.TakeDamage(Damage(player.MaxHealth));

            Assert.AreEqual(health, player.CurrentHealth);
            Assert.AreEqual(UnitLifeState.Alive, player.State);
            Assert.AreEqual(0, damagedCount);
            Assert.AreEqual(0, downedCount);
        }

        [Test]
        public void Invincible_ApplyHitReturnsTargetCannotBeDamaged()
        {
            var player = AutoRevivedPlayer();
            var enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            var axe = new Attack(enemy, TestDefinitions.Axe());
            var health = player.CurrentHealth;

            Assert.AreEqual(AttackHitResult.TargetCannotBeDamaged, axe.ApplyHit(player, 1f));
            Assert.AreEqual(health, player.CurrentHealth);

            registry.Tick(Duration);

            Assert.AreEqual(AttackHitResult.Applied, axe.ApplyHit(player, 1f));
            Assert.AreEqual(health - TestDefinitions.AxeDamage, player.CurrentHealth);
        }

        // ---- 무적이 끝나는 때 ----

        [Test]
        public void Invincibility_EndsExactlyAfterDuration()
        {
            var player = AutoRevivedPlayer();

            // 자동 부활 타이머가 남아 있지 않아도 무적 시간은 흐른다.
            registry.Tick(Duration - 0.5f);
            Assert.IsTrue(player.IsInvincible);
            Assert.AreEqual(0.5f, player.InvincibleRemaining, 1e-5f);

            registry.Tick(0.5f);
            Assert.IsFalse(player.IsInvincible);
            Assert.AreEqual(0f, player.InvincibleRemaining);
            Assert.IsTrue(player.CanBeDamaged);

            var health = player.CurrentHealth;
            player.TakeDamage(Damage(10));
            Assert.AreEqual(health - 10, player.CurrentHealth);
        }

        [Test]
        public void Invincibility_LongTick_ClampsAtZero()
        {
            var player = AutoRevivedPlayer();

            registry.Tick(Duration * 10f);

            Assert.AreEqual(0f, player.InvincibleRemaining);
        }

        [Test]
        public void Tick_NonPositiveOrNaN_DoesNotChangeInvincibility()
        {
            var player = AutoRevivedPlayer();

            registry.Tick(0f);
            registry.Tick(-1f);
            registry.Tick(float.NaN);

            Assert.AreEqual(Duration, player.InvincibleRemaining);
        }

        [Test]
        public void ZeroDuration_DamageableRightAfterRevive()
        {
            var player = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            Kill(player);
            registry.Tick(TestDefinitions.PlayerReviveDelay);

            Assert.IsFalse(player.IsInvincible);
            Assert.IsTrue(player.CanBeDamaged);

            var health = player.CurrentHealth;
            player.TakeDamage(Damage(10));
            Assert.AreEqual(health - 10, player.CurrentHealth);
        }

        [Test]
        public void EnemyDefinitions_HaveNoReviveInvincibility()
        {
            Assert.AreEqual(0f, TestDefinitions.Boss().ReviveInvincibleDuration);
            Assert.AreEqual(0f, TestDefinitions.Mob().ReviveInvincibleDuration);

            var boss = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            Kill(boss);
            registry.Revive(boss);

            Assert.IsFalse(boss.IsInvincible);
            Assert.IsTrue(boss.CanBeDamaged);
        }

        [Test]
        public void NextDownAndRevive_StartsFreshInvincibility()
        {
            var player = AutoRevivedPlayer();
            registry.Tick(Duration);
            Kill(player);

            Assert.AreEqual(UnitLifeState.Downed, player.State);
            Assert.IsFalse(player.IsInvincible);

            // 쓰러져 있는 동안 흐른 시간은 다음 무적에 영향이 없다.
            registry.Tick(TestDefinitions.PlayerReviveDelay - 1f);
            registry.Tick(1f);

            Assert.AreEqual(UnitLifeState.Alive, player.State);
            Assert.AreEqual(Duration, player.InvincibleRemaining);
        }

        [Test]
        public void MatchEnded_TickFreezesInvincibility()
        {
            var match = new Match(5000);
            match.Registry.SetRevivePoint(Team.Player, GateFront);
            var player = match.AddPlayer(TestDefinitions.InvinciblePlayer(), Vector3.Zero);
            match.Start();
            Kill(player);
            match.Tick(TestDefinitions.PlayerReviveDelay);
            match.Base.TakeDamage(Damage(match.Base.CurrentDurability));
            Assert.AreEqual(MatchState.Lost, match.State);

            match.Tick(Duration);

            // 끝난 판은 시간을 흘리지 않으므로 무적도 그대로 남는다.
            Assert.AreEqual(Duration, player.InvincibleRemaining);
        }
    }
}
