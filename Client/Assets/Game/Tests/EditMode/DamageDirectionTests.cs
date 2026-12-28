using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>
    /// 피해가 민 방향(#267): DamageInfo.Direction, 쓰러뜨린 피해의 방향이 Unit.DownedDirection으로 남는지,
    /// 코어의 피해 출처(공격 명중, 폭발, 엠버 돌진·막힘)가 방향을 채우는지. 방향은 표시에만 쓰이고 피해량은 바뀌지 않는다.
    /// </summary>
    public class DamageDirectionTests
    {
        private UnitRegistry registry;
        private List<DamageInfo> damages;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            damages = new List<DamageInfo>();
            registry.UnitDamaged += (_, damage) => damages.Add(damage);
        }

        private Unit Create(Team team, Vector3 position, int health = 100)
        {
            return registry.Create(new UnitDefinition(health, false, false, 0f, RevivePointRule.DownedPosition, 1f), team,
                position);
        }

        private static void AssertVector(Vector3 expected, Vector3 actual)
        {
            Assert.AreEqual(expected.X, actual.X, 1e-5f, "X");
            Assert.AreEqual(expected.Y, actual.Y, 1e-5f, "Y");
            Assert.AreEqual(expected.Z, actual.Z, 1e-5f, "Z");
        }

        [Test]
        public void DamageInfo_WithoutDirection_IsZero_AndDirectionIsNormalized()
        {
            var plain = new DamageInfo(10, DamageKind.NormalAttack);
            Assert.IsFalse(plain.HasDirection);
            Assert.AreEqual(Vector3.Zero, plain.Direction);

            var directed = new DamageInfo(10, DamageKind.NormalAttack, null, new Vector3(0f, 0f, 5f));
            Assert.IsTrue(directed.HasDirection);
            AssertVector(Vector3.UnitZ, directed.Direction);
            Assert.AreEqual(10, directed.Amount);

            Assert.IsFalse(new DamageInfo(1, DamageKind.Skill, null, Vector3.Zero).HasDirection);
            Assert.IsFalse(new DamageInfo(1, DamageKind.Skill, null, new Vector3(float.NaN, 0f, 1f)).HasDirection);
            Assert.IsFalse(new DamageInfo(1, DamageKind.Skill, null, new Vector3(float.PositiveInfinity, 0f, 0f)).HasDirection);
        }

        [Test]
        public void Unit_DownedDirection_IsTheDirectionOfTheDamageThatDownedIt()
        {
            var unit = Create(Team.Player, Vector3.Zero);

            // 쓰러뜨리지 않은 피해의 방향은 남기지 않는다.
            unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack, null, Vector3.UnitX));
            Assert.AreEqual(Vector3.Zero, unit.DownedDirection);

            Vector3? seenAtDowned = null;
            unit.Downed += u => seenAtDowned = u.DownedDirection;
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack, null, -Vector3.UnitZ));
            AssertVector(-Vector3.UnitZ, unit.DownedDirection);
            Assert.IsTrue(seenAtDowned.HasValue);
            AssertVector(-Vector3.UnitZ, seenAtDowned.Value); // Downed를 듣는 쪽은 이미 정해진 방향을 본다.

            // 다시 쓰러질 때 방향 없는 피해였으면 0이 된다.
            unit.Revive(Vector3.Zero, 100);
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.TerrainDevice));
            Assert.AreEqual(Vector3.Zero, unit.DownedDirection);
        }

        [Test]
        public void AttackApplyHit_CarriesDirection_WithoutChangingDamage()
        {
            var owner = Create(Team.Enemy, Vector3.Zero);
            var attack = new Attack(owner, new AttackDefinition(10, 1f, 20f, 0, 0f));
            var plainTarget = Create(Team.Player, Vector3.UnitZ);
            var target = Create(Team.Player, Vector3.UnitZ);

            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(plainTarget, 5f));
            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(target, 5f, new Vector3(0f, -1f, 3f)));
            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(target, 5f, HitZone.Head, Vector3.UnitX));

            Assert.AreEqual(3, damages.Count);
            Assert.IsFalse(damages[0].HasDirection);
            AssertVector(Vector3.Normalize(new Vector3(0f, -1f, 3f)), damages[1].Direction);
            AssertVector(Vector3.UnitX, damages[2].Direction);
            Assert.AreEqual(damages[0].Amount, damages[1].Amount);
            Assert.AreEqual(owner, damages[1].Attacker);
        }

        [Test]
        public void AreaBlast_Directed_PushesOutwardFromBlast_FallsBackToGivenDirection()
        {
            var owner = Create(Team.Enemy, Vector3.Zero);
            var attack = new Attack(owner, new AttackDefinition(10, 1f, 20f, 0, 0f));
            var blast = new Vector3(10f, 0f, 10f);
            var east = Create(Team.Player, blast + new Vector3(2f, 1f, 0f)); // 높이 차는 넣지 않는다(수평 바깥쪽).
            var north = Create(Team.Player, blast + new Vector3(0f, 0f, 1f));
            var onTop = Create(Team.Player, blast + new Vector3(0f, 0.5f, 0f));
            var gate = new Gate(Team.Player, 100);
            var fallback = new Vector3(0f, 0f, -4f);
            var hits = new List<Unit>();
            var seen = new List<(IDamageable target, DamageInfo damage)>();
            foreach (var unit in new[] { east, north, onTop })
            {
                var captured = unit;
                captured.Damaged += (u, d) => seen.Add((u, d));
            }

            Assert.AreEqual(4, AreaBlast.Apply(attack, 12f, new IDamageable[] { east, north, onTop, gate }, hits,
                new List<IDamageable>(), blast, fallback));

            Assert.AreEqual(3, seen.Count);
            AssertVector(Vector3.UnitX, seen.Find(s => s.target == east).damage.Direction);
            AssertVector(Vector3.UnitZ, seen.Find(s => s.target == north).damage.Direction);
            AssertVector(-Vector3.UnitZ, seen.Find(s => s.target == onTop).damage.Direction);
            Assert.AreEqual(90, gate.CurrentDurability);

            // 방향 없는 Apply는 그대로 방향 없음이다.
            damages.Clear();
            var plain = Create(Team.Player, blast);
            AreaBlast.Apply(attack, 12f, new IDamageable[] { plain }, hits);
            Assert.AreEqual(1, damages.Count);
            Assert.IsFalse(damages[0].HasDirection);
        }

        [Test]
        public void EmberCharge_AndPushBlocked_DamageAlongChargeDirection()
        {
            var ember = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var kit = new EmberKit(registry, ember, TestDefinitions.Rifle(), TestDefinitions.EmberKit(), () => new List<Hero>());
            var enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(0.5f, 0f, 0.5f));
            Assert.IsTrue(kit.TryCharge(Vector3.Normalize(Vector3.UnitX + Vector3.UnitZ)));
            var chargeDirection = Vector3.Normalize(kit.ChargeDirection);

            kit.Tick(0.05f);
            Assert.AreEqual(1, damages.Count);
            Assert.AreEqual(DamageKind.Skill, damages[0].Kind);
            AssertVector(chargeDirection, damages[0].Direction);

            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();
            Assert.IsTrue(kit.TryPushBlocked(enemy, null));
            Assert.AreEqual(2, damages.Count);
            AssertVector(chargeDirection, damages[1].Direction);
        }
    }
}
