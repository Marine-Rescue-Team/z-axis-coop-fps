using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace Game.Enemies.Tests
{
    public class EnemyProjectileTests
    {
        private const int Damage = 10;
        private const float FlightTime = 0.8f;
        private static readonly Vector3 Origin = new Vector3(100000f, 0f, 100000f);
        private static readonly Vector3 Impact = Origin + Vector3.forward * 12f;
        private readonly List<GameObject> created = new List<GameObject>();
        private GameObject projectilePrefab;
        private UnitRegistry registry;
        private PoolService pool;
        private Attack attack;
        private RangedHarasserSettings settings;

        [SetUp]
        public void SetUp()
        {
            pool = CreateObject("Pool", Vector3.zero).AddComponent<PoolService>();
            projectilePrefab = CreateObject("Projectile Prefab", Origin);
            projectilePrefab.AddComponent<EnemyProjectile>();
            registry = new UnitRegistry();
            var owner = registry.Create(Definition(removeOnDowned: true), Team.Enemy, Origin.ToNumerics());
            attack = new Attack(owner, new AttackDefinition(Damage, 2.5f, 16f, 0, 0f));
            settings = new RangedHarasserSettings(12f, 1.5f, 2f, FlightTime, 2f, 1.5f, 0.2f);
        }

        [TearDown]
        public void TearDown()
        {
            for (var i = created.Count - 1; i >= 0; i--)
            {
                var gameObject = created[i];
                if (gameObject == null)
                {
                    continue;
                }

                if (gameObject.TryGetComponent<UnitLink>(out var link))
                {
                    link.Unbind();
                }

                Object.DestroyImmediate(gameObject);
            }

            created.Clear();
        }

        [Test]
        public void Step_ArcsThenDamagesPlayerAndGateOnce_ReturnsProjectileToPool()
        {
            var player = CreateTarget(Team.Player, Impact);
            var gate = CreateGate(Impact + Vector3.right);
            var ally = CreateTarget(Team.Enemy, Impact + Vector3.left);
            var outside = CreateTarget(Team.Player, Impact + Vector3.right * 4f);
            // 한 플레이어에게 콜라이더가 여럿 있어도 피해는 한 번만 들어간다.
            Assert.That(UnitLink.TryFind(player, out var playerLink), Is.True);
            playerLink.gameObject.AddComponent<SphereCollider>();
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(0.4f);

            Assert.That(projectile.transform.position.z, Is.EqualTo(Origin.z + 6f));
            Assert.That(projectile.transform.position.y, Is.GreaterThan(0f));
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability));
            Assert.That(projectile.gameObject.activeSelf, Is.True);

            projectile.Step(0.4f);

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability - Damage));
            Assert.That(ally.CurrentHealth, Is.EqualTo(ally.MaxHealth));
            Assert.That(outside.CurrentHealth, Is.EqualTo(outside.MaxHealth));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
            Assert.That(pool.Spawn(projectilePrefab, Origin, Quaternion.identity), Is.SameAs(projectile.gameObject));
            projectile.Step(FlightTime);
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
        }

        [Test]
        public void Launch_WithZeroFlightTime_ExplodesImmediately()
        {
            var player = CreateTarget(Team.Player, Impact);
            Physics.SyncTransforms();

            var projectile = Launch(0f);

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void DespawnAll_DuringFlight_CancelsExplosion()
        {
            var player = CreateTarget(Team.Player, Impact);
            Physics.SyncTransforms();
            var projectile = Launch(FlightTime);
            projectile.Step(0.4f);

            pool.DespawnAll();
            projectile.Step(FlightTime);
            projectile.Explode(new IDamageable[] { player });

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void Step_OwnerDiesDuringFlight_StillExplodes()
        {
            var player = CreateTarget(Team.Player, Impact);
            Physics.SyncTransforms();
            var projectile = Launch(FlightTime);
            projectile.Step(0.4f);
            attack.Owner.TakeDamage(new DamageInfo(attack.Owner.MaxHealth, DamageKind.NormalAttack));
            Assert.That(attack.Owner.IsRemoved, Is.True);

            projectile.Step(0.4f);

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void Explode_UsesHorizontalRangeFromLaunchPosition()
        {
            var player = CreateTarget(Team.Player, Impact);
            var projectile = Launch(FlightTime, Origin + Vector3.up * 20f);
            attack.Owner.Position = (Origin + Vector3.back * 50f).ToNumerics();

            projectile.Explode(new IDamageable[] { player });

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        private EnemyProjectile Launch(float flightTime, Vector3? from = null)
        {
            var launchPosition = from ?? Origin;
            var instance = pool.Spawn(projectilePrefab, launchPosition, Quaternion.identity);
            created.Add(instance);
            var projectile = instance.GetComponent<EnemyProjectile>();
            Assert.That(attack.TryFire(), Is.True);
            projectile.Launch(attack, launchPosition, Impact, flightTime, settings, pool);
            return projectile;
        }

        private Unit CreateTarget(Team team, Vector3 position)
        {
            var gameObject = CreateObject("Target", position);
            gameObject.AddComponent<BoxCollider>();
            var unit = registry.Create(Definition(removeOnDowned: false), team, position.ToNumerics());
            gameObject.AddComponent<UnitLink>().Bind(unit);
            return unit;
        }

        private Gate CreateGate(Vector3 position)
        {
            var gameObject = CreateObject("Gate", position);
            gameObject.AddComponent<BoxCollider>();
            var gate = new Gate(Team.Player, 5000);
            gameObject.AddComponent<GateLink>().Bind(gate);
            return gate;
        }

        private GameObject CreateObject(string name, Vector3 position)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.position = position;
            created.Add(gameObject);
            return gameObject;
        }

        private static UnitDefinition Definition(bool removeOnDowned)
        {
            return new UnitDefinition(100, removeOnDowned, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
        }
    }
}
