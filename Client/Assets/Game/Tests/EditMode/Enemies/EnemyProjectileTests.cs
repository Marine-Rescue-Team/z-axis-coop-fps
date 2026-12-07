using System;
using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Enemies.Tests
{
    public class EnemyProjectileTests
    {
        private const int Damage = 10;
        private const float FlightTime = 0.8f;
        private static readonly Vector3 Origin = new Vector3(100000f, 0f, 100000f);
        private static readonly Vector3 Impact = Origin + Vector3.forward * 12f;
        // Knockback.Step은 Game.Runtime의 internal이라 리플렉션으로 한 스텝 돌리고, 모터에 넘긴 변위만 확인한다.
        private static readonly MethodInfo KnockbackStep = typeof(Knockback)
            .GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo PendingDisplacement = typeof(UnitMotorDriver)
            .GetField("pendingDisplacement", BindingFlags.Instance | BindingFlags.NonPublic);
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

            Assert.That(projectile.transform.position.z, Is.EqualTo(Origin.z + 6f).Within(0.02f));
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
        public void Despawn_DuringFlight_CancelsExplosion()
        {
            var player = CreateTarget(Team.Player, Impact);
            Physics.SyncTransforms();
            var projectile = Launch(FlightTime);
            projectile.Step(0.4f);

            pool.Despawn(projectile.gameObject);
            projectile.Step(FlightTime);
            projectile.Explode(new IDamageable[] { player });

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Restart_DuringFlight_ReturnsProjectileWithoutDamagingNewMatch(bool explodeDirectly)
        {
            var context = CreateObject("Enemy Context", Vector3.zero).AddComponent<EnemyContext>();
            var previousMatch = StartMatch(context);
            var owner = previousMatch.Registry.Create(Definition(removeOnDowned: true), Team.Enemy, Origin.ToNumerics());
            attack = new Attack(owner, attack.Definition);
            var projectile = Launch(FlightTime, context: context);
            projectile.Step(0.4f);

            var nextMatch = new Match(5000);
            var nextPlayer = nextMatch.AddPlayer(Definition(removeOnDowned: false), Impact.ToNumerics());
            BindTarget(nextPlayer, Impact);
            CreateGate(Impact + Vector3.right, nextMatch.Base);
            nextMatch.Start();
            context.SetMatch(nextMatch);
            Physics.SyncTransforms();

            if (explodeDirectly)
            {
                projectile.Explode(new IDamageable[] { nextPlayer, nextMatch.Base });
            }
            else
            {
                projectile.Step(0.4f);
            }

            Assert.That(nextPlayer.CurrentHealth, Is.EqualTo(nextPlayer.MaxHealth));
            Assert.That(nextMatch.Base.CurrentDurability, Is.EqualTo(nextMatch.Base.MaxDurability));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
            Assert.That(pool.Spawn(projectilePrefab, Origin, Quaternion.identity), Is.SameAs(projectile.gameObject));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MatchEnds_DuringFlight_ReturnsProjectileWithoutExploding(bool explodeDirectly)
        {
            var context = CreateObject("Enemy Context", Vector3.zero).AddComponent<EnemyContext>();
            var match = new Match(5000);
            var player = match.AddPlayer(Definition(removeOnDowned: false), Impact.ToNumerics());
            BindTarget(player, Impact);
            match.Start();
            context.SetMatch(match);
            Physics.SyncTransforms();
            var projectile = Launch(FlightTime, context: context);
            projectile.Step(0.4f);
            match.Base.TakeDamage(new DamageInfo(match.Base.MaxDurability, DamageKind.NormalAttack));
            Assert.That(match.IsEnded, Is.True);

            if (explodeDirectly)
            {
                projectile.Explode(new IDamageable[] { player });
            }
            else
            {
                projectile.Step(0.4f);
            }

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

        [Test]
        public void Explode_UsesBrainRangePrecisionAtBoundary()
        {
            // float로 먼저 수평 오프셋을 구하면 실제 거리보다 커져 사거리를 넘는 좌표다.
            var from = new Vector3(-0.21052632f, 20f, -0.9205298f);
            var to = new Vector3(0.7647059f, 0f, 0.2580645f);
            const float range = 1.5297589f;
            var player = CreateTarget(Team.Player, to);
            var owner = registry.Create(Definition(removeOnDowned: true), Team.Enemy, from.ToNumerics());
            var boundaryAttack = new Attack(owner, new AttackDefinition(Damage, 2.5f, range, 0, 0f));
            var brain = new RangedHarasserBrain(owner, boundaryAttack, settings);
            var projectile = SpawnProjectile(from);
            brain.Thrown += (origin, destination, time) =>
                projectile.Launch(boundaryAttack, origin.ToUnity(), destination.ToUnity(), time, settings, pool);

            brain.Tick(0.1f, to.ToNumerics());
            projectile.Explode(new IDamageable[] { player });

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [TestCase(true, 0, float.NaN)]
        [TestCase(true, 1, float.PositiveInfinity)]
        [TestCase(true, 2, float.NegativeInfinity)]
        [TestCase(false, 0, float.NegativeInfinity)]
        [TestCase(false, 1, float.NaN)]
        [TestCase(false, 2, float.PositiveInfinity)]
        public void Launch_WithNonFinitePosition_ReturnsWithoutExploding(bool invalidOrigin, int axis, float value)
        {
            var player = CreateTarget(Team.Player, Impact);
            Physics.SyncTransforms();
            var from = Origin;
            var to = Impact;
            if (invalidOrigin)
            {
                from[axis] = value;
            }
            else
            {
                to[axis] = value;
            }

            var projectile = SpawnProjectile(Origin);
            Assert.That(attack.TryFire(), Is.True);
            projectile.Launch(attack, from, to, 0f, settings, pool);

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void Explode_AfterDamageListenerThrows_KnocksBackSuccessfulHitAndRethrows()
        {
            var gate = CreateGate(Impact);
            var player = CreateTarget(Team.Player, Impact, withMotor: true);
            var exception = new InvalidOperationException("피해 알림 예외");
            gate.Damaged += (_, _) => throw exception;
            var projectile = Launch(FlightTime);

            var thrown = Assert.Throws<InvalidOperationException>(
                () => projectile.Explode(new IDamageable[] { gate, player }));

            Assert.That(thrown, Is.SameAs(exception));
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(UnitLink.TryFind(player, out var link), Is.True);
            Assert.That(link.GetComponent<Knockback>(), Is.Not.Null);
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Explode_WhenDamageListenerRestartsOrReturns_SkipsOldKnockback(bool restart)
        {
            var context = CreateObject("Enemy Context", Vector3.zero).AddComponent<EnemyContext>();
            StartMatch(context);
            var player = CreateTarget(Team.Player, Impact, withMotor: true);
            var projectile = Launch(FlightTime, context: context);
            player.Damaged += (_, _) =>
            {
                if (restart)
                {
                    StartMatch(context);
                }
                else
                {
                    pool.Despawn(projectile.gameObject);
                }
            };

            projectile.Explode(new IDamageable[] { player });

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(UnitLink.TryFind(player, out var link), Is.True);
            Assert.That(link.GetComponent<Knockback>(), Is.Null);
            Assert.That(projectile.gameObject.activeSelf, Is.False);
            Assert.That(pool.Spawn(projectilePrefab, Origin, Quaternion.identity), Is.SameAs(projectile.gameObject));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Explode_WhenDamageListenerReturnsAndRelaunches_LeavesNewFlightInControl(bool immediate)
        {
            var nextImpact = Origin + Vector3.right * 12f;
            var player = CreateTarget(Team.Player, Impact, withMotor: true);
            var secondPlayer = CreateTarget(Team.Player, Impact + Vector3.forward, withMotor: true);
            var nextPlayer = CreateTarget(Team.Player, nextImpact, withMotor: true);
            Physics.SyncTransforms();
            var projectile = Launch(FlightTime);
            player.Damaged += (_, _) =>
            {
                pool.Despawn(projectile.gameObject);
                Assert.That(pool.Spawn(projectilePrefab, Origin, Quaternion.identity), Is.SameAs(projectile.gameObject));
                var nextAttack = new Attack(attack.Owner, attack.Definition);
                Assert.That(nextAttack.TryFire(), Is.True);
                projectile.Launch(nextAttack, Origin, nextImpact, immediate ? 0f : FlightTime, settings, pool);
            };

            projectile.Explode(new IDamageable[] { player, secondPlayer });

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(secondPlayer.CurrentHealth, Is.EqualTo(secondPlayer.MaxHealth - Damage));
            Assert.That(UnitLink.TryFind(secondPlayer, out var secondLink), Is.True);
            Assert.That(secondLink.GetComponent<Knockback>(), Is.Null);
            Assert.That(projectile.gameObject.activeSelf, Is.EqualTo(!immediate));
            if (!immediate)
            {
                Assert.That(nextPlayer.CurrentHealth, Is.EqualTo(nextPlayer.MaxHealth));
                projectile.Step(FlightTime);
            }

            Assert.That(nextPlayer.CurrentHealth, Is.EqualTo(nextPlayer.MaxHealth - Damage));
            Assert.That(UnitLink.TryFind(nextPlayer, out var nextLink), Is.True);
            Assert.That(nextLink.GetComponent<Knockback>(), Is.Not.Null);
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [TestCase(0f, 0f, 1.5f)]
        [TestCase(1f, 1.5f, 0f)]
        public void Explode_PushesOutwardOrAlongThrowDirectionAtCenter(float offsetX, float pushX, float pushZ)
        {
            var player = CreateTarget(Team.Player, Impact + Vector3.right * offsetX, withMotor: true);
            var projectile = Launch(FlightTime);

            projectile.Explode(new IDamageable[] { player });

            Assert.That(UnitLink.TryFind(player, out var link), Is.True);
            var knockback = link.GetComponent<Knockback>();
            Assert.That(knockback, Is.Not.Null);
            Assert.That(KnockbackStep, Is.Not.Null);
            Assert.That(PendingDisplacement, Is.Not.Null);
            var motor = link.GetComponent<UnitMotorDriver>();
            var push = new Vector3(pushX, 0f, pushZ);

            // 넉백 시간(0.2초)이 전달됐다면 절반 시간에 절반 변위만 들어간다.
            KnockbackStep.Invoke(knockback, new object[] { 0.1f });
            var half = (Vector3)PendingDisplacement.GetValue(motor);
            Assert.That(Vector3.Distance(half, push * 0.5f), Is.LessThan(1e-5f));

            KnockbackStep.Invoke(knockback, new object[] { 0.1f });
            var displacement = (Vector3)PendingDisplacement.GetValue(motor);
            Assert.That(Vector3.Distance(displacement, push), Is.LessThan(1e-5f));
        }

        // 기획 미정: 투척물과 범위 공격으로 파괴 가능한 상자가 부서지는지는 기획서에 아직 없다. 이 테스트는 지금 동작을 적어 둔다.
        // 지금은 상자(DestructibleLink, Team.Environment)도 UnitLink.TryGetDamageable에 잡혀 적의 폭발 피해를 받고,
        // 유닛이 아니라 넉백 대상에는 들지 않는다.
        [Test]
        public void Step_CrateInBlastRadius_TakesDamageButIsNotKnockedBack_CurrentBehaviorUndecidedInDesign()
        {
            var crate = CreateObject("Crate", Impact + Vector3.left);
            crate.AddComponent<BoxCollider>();
            var crateLink = crate.AddComponent<DestructibleLink>();
            crateLink.ResetNew();
            var crateHealth = crateLink.Destructible.CurrentHealth;
            var player = CreateTarget(Team.Player, Impact, withMotor: true);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(crateLink.Destructible.CurrentHealth, Is.EqualTo(crateHealth - Damage));
            Assert.That(crate.transform.position, Is.EqualTo(Impact + Vector3.left));
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(UnitLink.TryFind(player, out var playerLink), Is.True);
            // 넉백을 받은 것은 플레이어뿐이다.
            var knockbacks = Object.FindObjectsByType<Knockback>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(knockbacks.Length, Is.EqualTo(1));
            Assert.That(knockbacks[0].gameObject, Is.SameAs(playerLink.gameObject));
        }

        [TestCase(1)]
        [TestCase(20)]
        public void Step_IgnoresTriggerColliders_AndHitsEveryTargetWhenOverlapBufferGrows(int targetCount)
        {
            var players = new List<Unit>();
            for (var i = 0; i < targetCount; i++)
            {
                players.Add(CreateTarget(Team.Player, Impact));
            }

            var triggerOnly = CreateTarget(Team.Player, Impact);
            Assert.That(UnitLink.TryFind(triggerOnly, out var triggerLink), Is.True);
            triggerLink.GetComponent<BoxCollider>().isTrigger = true;
            Physics.SyncTransforms();

            var queriesHitTriggers = Physics.queriesHitTriggers;
            try
            {
                Physics.queriesHitTriggers = true;
                var projectile = Launch(FlightTime);
                projectile.Step(FlightTime);

                foreach (var player in players)
                {
                    Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
                }

                Assert.That(triggerOnly.CurrentHealth, Is.EqualTo(triggerOnly.MaxHealth));
                Assert.That(projectile.gameObject.activeSelf, Is.False);
            }
            finally
            {
                Physics.queriesHitTriggers = queriesHitTriggers;
            }
        }

        private EnemyProjectile Launch(float flightTime, Vector3? from = null, EnemyContext context = null)
        {
            var launchPosition = from ?? Origin;
            var projectile = SpawnProjectile(launchPosition);
            Assert.That(attack.TryFire(), Is.True);
            projectile.Launch(attack, launchPosition, Impact, flightTime, settings, pool, context);
            return projectile;
        }

        private EnemyProjectile SpawnProjectile(Vector3 position)
        {
            var instance = pool.Spawn(projectilePrefab, position, Quaternion.identity);
            created.Add(instance);
            return instance.GetComponent<EnemyProjectile>();
        }

        private static Match StartMatch(EnemyContext context)
        {
            var match = new Match(5000);
            match.Start();
            context.SetMatch(match);
            return match;
        }

        private Unit CreateTarget(Team team, Vector3 position, bool withMotor = false)
        {
            var unit = registry.Create(Definition(removeOnDowned: false), team, position.ToNumerics());
            BindTarget(unit, position, withMotor);
            return unit;
        }

        private void BindTarget(Unit unit, Vector3 position, bool withMotor = false)
        {
            var gameObject = CreateObject("Target", position);
            gameObject.AddComponent<BoxCollider>();
            if (withMotor)
            {
                gameObject.AddComponent<UnitMotorDriver>();
            }

            gameObject.AddComponent<UnitLink>().Bind(unit);
        }

        private Gate CreateGate(Vector3 position, Gate gate = null)
        {
            var gameObject = CreateObject("Gate", position);
            gameObject.AddComponent<BoxCollider>();
            gate ??= new Gate(Team.Player, 5000);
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
