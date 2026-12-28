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
        public void LaunchVisual_FliesTheSameArc_BlastsWhereToldTo_AndHurtsNoOne()
        {
            var player = CreateTarget(Team.Player, Impact);
            Physics.SyncTransforms();
            var real = Launch(FlightTime);
            real.Step(0.4f);
            var middle = real.transform.position;
            pool.Despawn(real.gameObject);

            var visual = SpawnProjectile(Origin);
            var blast = CreateObject("Visual Blast", Vector3.zero);
            typeof(EnemyProjectile).GetField("blastPrefab", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(visual, blast);
            visual.LaunchVisual(7, Origin, Impact, FlightTime, 2f, pool, () => true);
            visual.Step(0.4f);
            Assert.That(visual.transform.position, Is.EqualTo(middle));

            // 다 날아가도 서버가 알릴 때까지 기다린다.
            visual.Step(0.4f);
            Assert.That(visual.transform.position, Is.EqualTo(Impact));
            Assert.That(visual.VisualThrowId, Is.EqualTo(7));
            Assert.That(GameObject.Find("Visual Blast(Clone)"), Is.Null);

            var landing = Impact + Vector3.back * 3f;
            visual.LandVisual(landing);
            Assert.That(visual.gameObject.activeInHierarchy, Is.False);
            Assert.That(visual.VisualThrowId, Is.Zero);
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
            var shown = GameObject.Find("Visual Blast(Clone)");
            Assert.That(shown, Is.Not.Null);
            created.Add(shown);
            Assert.That(shown.transform.position, Is.EqualTo(landing));
        }

        [Test]
        public void LaunchVisual_WhenNeverTold_DisappearsAfterWaiting()
        {
            var visual = SpawnProjectile(Origin);
            visual.LaunchVisual(7, Origin, Impact, FlightTime, 2f, pool, () => true);

            visual.Step(FlightTime + EnemyProjectile.LandingWait - 0.1f);
            Assert.That(visual.gameObject.activeInHierarchy, Is.True);
            visual.Step(0.2f);
            Assert.That(visual.gameObject.activeInHierarchy, Is.False);
        }

        [Test]
        public void LandVisual_AfterTheMatchEnds_ShowsNoBlast()
        {
            var playing = true;
            var visual = SpawnProjectile(Origin);
            var blast = CreateObject("Late Blast", Vector3.zero);
            typeof(EnemyProjectile).GetField("blastPrefab", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(visual, blast);
            visual.LaunchVisual(7, Origin, Impact, FlightTime, 2f, pool, () => playing);

            playing = false;
            visual.LandVisual(Impact);

            Assert.That(visual.gameObject.activeInHierarchy, Is.False);
            Assert.That(GameObject.Find("Late Blast(Clone)"), Is.Null);
        }

        // ---- 날아가는 길의 상자(#335). 길은 z로 12m, 꼭대기는 가운데(z 6m)에서 2.4m다. ----

        [TestCase(0.02f)]
        [TestCase(FlightTime)]
        public void Step_CrateOnThePath_BlastsAtItsFace_AndSparesPlayerBehind(float frame)
        {
            var player = CreateTarget(Team.Player, Impact);
            var crate = CreateCrate(Origin + Vector3.forward * 8f);
            crate.transform.localScale = new Vector3(2f, 6f, 2f);
            Physics.SyncTransforms();
            var landings = new List<Vector3>();

            var projectile = SpawnProjectile(Origin);
            Assert.That(attack.TryFire(), Is.True);
            projectile.Launch(attack, Origin, Impact, FlightTime, settings, pool, null, landings.Add);
            FlyToEnd(projectile, frame);

            Assert.That(crate.Destructible.CurrentHealth, Is.EqualTo(crate.Destructible.MaxHealth - Damage));
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
            Assert.That(landings, Has.Count.EqualTo(1));
            Assert.That(landings[0].z, Is.EqualTo(Origin.z + 7f).Within(0.02f));
            Assert.That(landings[0].y, Is.EqualTo(2.33f).Within(0.03f));
        }

        [TestCase(0.02f)]
        [TestCase(FlightTime)]
        public void Step_ArcClearsTheCrate_LandsAtTheTarget(float frame)
        {
            var player = CreateTarget(Team.Player, Impact);
            var crate = CreateCrate(Origin + new Vector3(0f, 1f, 6f));
            crate.transform.localScale = new Vector3(2f, 2f, 2f);
            Physics.SyncTransforms();

            FlyToEnd(Launch(FlightTime), frame);

            Assert.That(crate.Destructible.CurrentHealth, Is.EqualTo(crate.Destructible.MaxHealth));
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
        }

        [Test]
        public void Step_BrokenCrateUnitGateAndWallOnThePath_AreFlownThrough()
        {
            var player = CreateTarget(Team.Player, Impact);
            var crate = CreateCrate(Origin + new Vector3(0f, 2f, 8f));
            crate.Destructible.Break();
            CreateTarget(Team.Player, Origin + new Vector3(0f, 2.4f, 6f));
            CreateGate(Origin + new Vector3(0f, 2f, 4f));
            CreateWall(Origin + new Vector3(0f, 1.3f, 2f), Vector3.one);
            Physics.SyncTransforms();

            FlyToEnd(Launch(FlightTime), 0.02f);

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
        }

        [Test]
        public void Landed_IsToldBeforeTheDamage_AndNotWhenTheMatchEndsFirst()
        {
            var context = CreateObject("Enemy Context", Vector3.zero).AddComponent<EnemyContext>();
            var match = StartMatch(context);
            var crate = CreateCrate(Origin + new Vector3(0f, 2f, 8f));
            Physics.SyncTransforms();
            var healthWhenTold = new List<int>();

            var projectile = SpawnProjectile(Origin);
            Assert.That(attack.TryFire(), Is.True);
            projectile.Launch(attack, Origin, Impact, FlightTime, settings, pool, context,
                _ => healthWhenTold.Add(crate.Destructible.CurrentHealth));
            FlyToEnd(projectile, 0.02f);
            Assert.That(healthWhenTold, Is.EqualTo(new[] { crate.Destructible.MaxHealth }));
            Assert.That(crate.Destructible.CurrentHealth, Is.EqualTo(crate.Destructible.MaxHealth - Damage));

            projectile = SpawnProjectile(Origin);
            projectile.Launch(attack, Origin, Impact, FlightTime, settings, pool, context, _ => healthWhenTold.Add(-1));
            projectile.Step(0.1f);
            match.Base.TakeDamage(new DamageInfo(match.Base.MaxDurability, DamageKind.NormalAttack));
            FlyToEnd(projectile, 0.02f);
            Assert.That(healthWhenTold, Has.Count.EqualTo(1));
        }

        [Test]
        public void SingleTarget_CrateOnThePath_OnlyTheCrateIsHit()
        {
            UseSingleTarget();
            var crate = CreateCrate(Origin + new Vector3(0f, 2f, 8f));
            // 닿은 자리(상자 앞면)의 반경 안에 있는 플레이어도 맞지 않는다.
            var beside = CreateTarget(Team.Player, Origin + new Vector3(0.9f, 2.2f, 7f));
            Physics.SyncTransforms();

            FlyToEnd(Launch(FlightTime), 0.02f);

            Assert.That(crate.Destructible.CurrentHealth, Is.EqualTo(crate.Destructible.MaxHealth - Damage));
            Assert.That(beside.CurrentHealth, Is.EqualTo(beside.MaxHealth));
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

        // 기획서: 투척으로 상자가 피해를 받는 것은 지금 구현 그대로다.
        // 상자(DestructibleLink, Team.Environment)도 UnitLink.TryGetDamageable에 잡혀 적의 폭발 피해를 받고,
        // 유닛이 아니라 넉백 대상에는 들지 않는다.
        [Test]
        public void Step_CrateInBlastRadius_TakesDamageButIsNotKnockedBack()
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

        // 폭발 지점 오른쪽에 벽이 있다. 벽 너머(오른쪽)의 플레이어·거점·상자는 반경 안이어도 피해와 넉백을 받지 않고,
        // 같은 폭발에서 벽 이쪽(왼쪽)의 대상은 그대로 받는다.
        [Test]
        public void Step_WallBlocksBlastForTargetsBehindIt_ButNotForVisibleTargets()
        {
            CreateWall(Impact + Vector3.right * 0.9f, new Vector3(0.2f, 4f, 6f));
            var hiddenSide = Impact + Vector3.right * 1.8f;
            var hiddenPlayer = CreateTarget(Team.Player, hiddenSide, withMotor: true);
            var hiddenGate = CreateGate(hiddenSide + Vector3.back * 1.2f);
            var hiddenCrate = CreateCrate(hiddenSide + Vector3.forward * 1.2f);
            var visibleSide = Impact + Vector3.left;
            var visiblePlayer = CreateTarget(Team.Player, visibleSide, withMotor: true);
            var visibleGate = CreateGate(visibleSide + Vector3.back * 1.2f);
            var visibleCrate = CreateCrate(visibleSide + Vector3.forward * 1.2f);
            var crateHealth = visibleCrate.Destructible.MaxHealth;
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(hiddenPlayer.CurrentHealth, Is.EqualTo(hiddenPlayer.MaxHealth));
            Assert.That(hiddenGate.CurrentDurability, Is.EqualTo(hiddenGate.MaxDurability));
            Assert.That(hiddenCrate.Destructible.CurrentHealth, Is.EqualTo(crateHealth));
            Assert.That(UnitLink.TryFind(hiddenPlayer, out var hiddenLink), Is.True);
            Assert.That(hiddenLink.GetComponent<Knockback>(), Is.Null);

            Assert.That(visiblePlayer.CurrentHealth, Is.EqualTo(visiblePlayer.MaxHealth - Damage));
            Assert.That(visibleGate.CurrentDurability, Is.EqualTo(visibleGate.MaxDurability - Damage));
            Assert.That(visibleCrate.Destructible.CurrentHealth, Is.EqualTo(crateHealth - Damage));
            Assert.That(UnitLink.TryFind(visiblePlayer, out var visibleLink), Is.True);
            Assert.That(visibleLink.GetComponent<Knockback>(), Is.Not.Null);
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        // 대상보다 먼 벽(대상 뒤)과 다른 유닛·거점은 폭발을 막지 않는다.
        [Test]
        public void Step_WallBehindTargetAndUnitsInBetween_DoNotBlockBlast()
        {
            var player = CreateTarget(Team.Player, Impact + Vector3.right * 1.5f, withMotor: true);
            CreateWall(Impact + Vector3.right * 2.3f, new Vector3(0.2f, 4f, 6f));
            CreateTarget(Team.Enemy, Impact + Vector3.right * 0.75f);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(UnitLink.TryFind(player, out var link), Is.True);
            Assert.That(link.GetComponent<Knockback>(), Is.Not.Null);
        }

        // 거점 앞면에 붙은 두께 3cm 벽. 끝점을 거점 표면까지 그대로 보므로 얇은 벽도 놓치지 않는다.
        [Test]
        public void Step_ThinWallFlushAgainstGate_BlocksBlast()
        {
            var gate = CreateGate(Impact + Vector3.right * 1.5f);
            CreateWall(Impact + Vector3.right * 0.985f, new Vector3(0.03f, 4f, 4f));
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability));
        }

        // 거점이 벽의 개구부(z 0.5~2.5) 안으로 들어가 있다. 비스듬한 폭발에서 거점의 가장 가까운 점은 문틀에 가리지만
        // 콜라이더 중심은 개구부로 보이므로 맞는다.
        [Test]
        public void Step_GateRecessedInOpening_ObliqueBlastStillHitsThroughOpening()
        {
            var gate = new Gate(Team.Player, 5000);
            var gateObject = CreateObject("Gate", Impact + new Vector3(1.3f, 1.5f, 1.5f));
            gateObject.transform.localScale = new Vector3(0.3f, 3f, 2f);
            gateObject.AddComponent<BoxCollider>();
            gateObject.AddComponent<GateLink>().Bind(gate);
            CreateWall(Impact + new Vector3(1.15f, 1.5f, -1f), new Vector3(0.3f, 4f, 3f));
            CreateWall(Impact + new Vector3(1.15f, 1.5f, 4f), new Vector3(0.3f, 4f, 3f));
            Physics.SyncTransforms();
            var sightOrigin = Impact + Vector3.up * 0.25f;
            Assert.That(LineOfSight.IsClear(sightOrigin, gateObject.GetComponent<Collider>().ClosestPoint(sightOrigin),
                LineOfSight.Layers), Is.False);

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability - Damage));
        }

        // 폭 10.5m 거점의 끝부분 앞에 나란한 벽이 있다. 폭발 반경(2m) 안의 거점 표면은 모두 벽 뒤다.
        // 5m 옆의 거점 중심으로 가는 비스듬한 선은 벽 끝을 비켜 가지만, 보조 표본점은 반경 안에 머물러 벽에 가린다.
        [Test]
        public void Step_WideGateWhosePartInRadiusIsBehindWall_IsNotHit()
        {
            var gate = new Gate(Team.Player, 5000);
            var gateObject = CreateObject("Gate", Impact + new Vector3(1.25f, 1.5f, 5f));
            gateObject.transform.localScale = new Vector3(0.5f, 3f, 10.5f);
            gateObject.AddComponent<BoxCollider>();
            gateObject.AddComponent<GateLink>().Bind(gate);
            CreateWall(Impact + new Vector3(0.7f, 1.5f, -0.25f), new Vector3(0.2f, 4f, 3.5f));
            Physics.SyncTransforms();
            var sightOrigin = Impact + Vector3.up * 0.25f;
            Assert.That(LineOfSight.IsClear(sightOrigin, gateObject.GetComponent<Collider>().bounds.center,
                LineOfSight.Layers), Is.True);

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability));
        }

        // 비볼록 MeshCollider 상자가 비스듬한 벽 뒤에 있고, 폭발 지점이 상자의 경계 상자 안에 들어 있다.
        // 경계 상자의 가장 가까운 점은 원점 자신이라 그것으로는 보지 않고 중심을 본다.
        [Test]
        public void Step_NonConvexMeshCrateBehindWall_IsNotHitWhenBlastIsInsideItsBounds()
        {
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var cubeMesh = primitive.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(primitive);
            var rotation = Quaternion.Euler(0f, 45f, 0f);
            var crate = CreateObject("Crate", Impact + new Vector3(1.2f, 0f, 1.2f));
            crate.transform.SetPositionAndRotation(crate.transform.position, rotation);
            crate.transform.localScale = new Vector3(4f, 2f, 0.2f);
            var meshCollider = crate.AddComponent<MeshCollider>();
            meshCollider.convex = false;
            meshCollider.sharedMesh = cubeMesh;
            var crateLink = crate.AddComponent<DestructibleLink>();
            crateLink.ResetNew();
            CreateWall(Impact + new Vector3(0.707f, 0f, 0.707f), new Vector3(4f, 4f, 0.2f)).transform.rotation = rotation;
            Physics.SyncTransforms();
            Assert.That(meshCollider.bounds.Contains(Impact + Vector3.up * 0.25f), Is.True);

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(crateLink.Destructible.CurrentHealth, Is.EqualTo(crateLink.Destructible.MaxHealth));
        }

        // 폭발이 위층 바닥판 위에서 났다. 바닥판 아래(아래층)의 플레이어는 가려지고, 같은 층의 플레이어는 맞는다.
        [Test]
        public void Step_TargetBelowFloorSlab_IsBlocked()
        {
            CreateWall(Impact + Vector3.down * 0.15f, new Vector3(6f, 0.3f, 6f));
            var below = CreateTarget(Team.Player, Impact + Vector3.down * 1.6f, withMotor: true);
            SetPlayerBody(below);
            var sameFloor = CreateTarget(Team.Player, Impact + Vector3.right, withMotor: true);
            SetPlayerBody(sameFloor);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(below.CurrentHealth, Is.EqualTo(below.MaxHealth));
            Assert.That(sameFloor.CurrentHealth, Is.EqualTo(sameFloor.MaxHealth - Damage));
        }

        // 폭발 지점 바로 위 0.1m에 바닥판의 아랫면이 있다. 시야 원점을 0.25m 올리면 바닥판 안에 들어가 그 바닥판을 못 보므로,
        // 바닥판 앞까지만 올려 위층 플레이어를 가린다. 같은 층(바닥판 아래)의 플레이어는 맞는다.
        [Test]
        public void Step_SlabJustAboveBlastPoint_StillBlocksTargetAbove()
        {
            CreateWall(Impact + Vector3.up * 0.25f, new Vector3(6f, 0.3f, 6f));
            var above = CreateTarget(Team.Player, Impact + Vector3.up * 0.4f, withMotor: true);
            SetPlayerBody(above);
            var sameFloor = CreateTarget(Team.Player, Impact + Vector3.right, withMotor: true);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(above.CurrentHealth, Is.EqualTo(above.MaxHealth));
            Assert.That(sameFloor.CurrentHealth, Is.EqualTo(sameFloor.MaxHealth - Damage));
        }

        // 바닥 위에서 터지고 폭발 지점 가까이 0.3m 턱이 있다. 시야 원점을 GroundLift(0.25m)만큼 띄우므로 턱 너머 플레이어의
        // 몸 중심이 보인다(띄우지 않으면 턱에 가린다).
        [Test]
        public void Step_OnFloorWithLowCurbNearBlast_LiftedSightStillHitsPlayer()
        {
            CreateWall(Impact + Vector3.down * 0.5f, new Vector3(8f, 1f, 8f));
            CreateWall(Impact + new Vector3(0.4f, 0.15f, 0f), new Vector3(0.1f, 0.3f, 4f));
            var player = CreateTarget(Team.Player, Impact + Vector3.right * 1.5f, withMotor: true);
            SetPlayerBody(player);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
        }

        // 콜라이더가 둘인 거점. 한쪽은 벽 뒤, 다른 쪽은 보인다. 하나라도 보이면 한 번 맞는다.
        [Test]
        public void Step_TargetWithManyColliders_HitOnceWhenAnyColliderVisible()
        {
            var gate = new Gate(Team.Player, 5000);
            var gateObject = CreateObject("Gate", Impact);
            gateObject.AddComponent<GateLink>().Bind(gate);
            foreach (var offset in new[] { Vector3.right * 1.5f, Vector3.left * 1.5f })
            {
                var part = CreateObject("Gate Part", Impact + offset);
                part.transform.SetParent(gateObject.transform, true);
                part.AddComponent<BoxCollider>();
            }

            CreateWall(Impact + Vector3.right * 0.9f, new Vector3(0.2f, 4f, 6f));
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability - Damage));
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

        // ---- 하나만 맞히는 투척물(트리 맨의 전구, SingleTarget): 범위 피해 없음, 공격 대상은 플레이어뿐 ----

        private void UseSingleTarget()
        {
            settings = new RangedHarasserSettings(14f, 0f, 2f, FlightTime, 1f, 0f, 0f, strafes: false,
                singleTarget: true);
        }

        [Test]
        public void SingleTarget_TwoPlayersAndGateInRadius_HitsOnlyTheNearestPlayer()
        {
            UseSingleTarget();
            var near = CreateTarget(Team.Player, Impact + Vector3.right * 0.2f);
            var far = CreateTarget(Team.Player, Impact + Vector3.left * 0.9f);
            var gate = CreateGate(Impact + Vector3.forward * 0.6f);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(near.CurrentHealth, Is.EqualTo(near.MaxHealth - Damage));
            Assert.That(far.CurrentHealth, Is.EqualTo(far.MaxHealth));
            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void SingleTarget_OnlyGateAndEnemyInRadius_DamagesNothing()
        {
            UseSingleTarget();
            var gate = CreateGate(Impact);
            var ally = CreateTarget(Team.Enemy, Impact + Vector3.left * 0.5f);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability));
            Assert.That(ally.CurrentHealth, Is.EqualTo(ally.MaxHealth));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void SingleTarget_LandsOnCrate_CrateTakesItAndPlayerBesideDoesNot()
        {
            UseSingleTarget();
            var crate = CreateCrate(Impact);
            var player = CreateTarget(Team.Player, Impact + Vector3.right * 0.9f);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(crate.Destructible.CurrentHealth, Is.EqualTo(crate.Destructible.MaxHealth - Damage));
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
        }

        [Test]
        public void SingleTarget_EnemyNearerThanPlayer_PlayerTakesIt()
        {
            UseSingleTarget();
            var ally = CreateTarget(Team.Enemy, Impact);
            var player = CreateTarget(Team.Player, Impact + Vector3.right * 0.8f);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth - Damage));
            Assert.That(ally.CurrentHealth, Is.EqualTo(ally.MaxHealth));
        }

        [Test]
        public void Blast_DefaultSettings_StillHitsEveryPlayerAndTheGateInRadius()
        {
            // 키다리(SingleTarget 꺼짐)의 폭발은 그대로 반경 안 모두에게 들어간다.
            Assert.That(settings.SingleTarget, Is.False);
            var first = CreateTarget(Team.Player, Impact + Vector3.right * 0.2f);
            var second = CreateTarget(Team.Player, Impact + Vector3.left * 0.9f);
            var gate = CreateGate(Impact + Vector3.forward * 0.6f);
            Physics.SyncTransforms();

            var projectile = Launch(FlightTime);
            projectile.Step(FlightTime);

            Assert.That(first.CurrentHealth, Is.EqualTo(first.MaxHealth - Damage));
            Assert.That(second.CurrentHealth, Is.EqualTo(second.MaxHealth - Damage));
            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability - Damage));
        }

        [Test]
        public void Explode_DownsOutwardFromTheBlast_OrAlongTheThrowWhenRightOnTop()
        {
            // 쓰러지는 방향 표시(#267): 폭발 지점에서 바깥쪽(넉백과 같다), 바로 위에서 터졌으면 던진 방향(+z).
            var side = CreateTarget(Team.Player, Impact + Vector3.right);
            var onTop = CreateTarget(Team.Player, Impact);
            foreach (var unit in new[] { side, onTop })
            {
                unit.TakeDamage(new DamageInfo(unit.CurrentHealth - Damage, DamageKind.TerrainDevice));
            }

            Physics.SyncTransforms();

            var projectile = Launch(0f);

            Assert.That(side.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(onTop.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(Vector3.Distance(side.DownedDirection.ToUnity(), Vector3.right), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(onTop.DownedDirection.ToUnity(), Vector3.forward), Is.LessThan(1e-4f));
            Assert.That(projectile.gameObject.activeSelf, Is.False);
        }

        private static void FlyToEnd(EnemyProjectile projectile, float frame)
        {
            for (var time = 0f; time < FlightTime + 0.1f; time += frame)
            {
                projectile.Step(frame);
            }

            Assert.That(projectile.gameObject.activeSelf, Is.False);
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

        // 피해 대상이 없는 맵 지형(벽).
        private GameObject CreateWall(Vector3 position, Vector3 size)
        {
            var wall = CreateObject("Wall", position);
            wall.transform.localScale = size;
            wall.AddComponent<BoxCollider>();
            return wall;
        }

        // 플레이어처럼 발이 원점이고 몸 중심이 0.9m 위인 컨트롤러를 둔다(withMotor로 만든 대상만).
        private static void SetPlayerBody(Unit unit)
        {
            Assert.That(UnitLink.TryFind(unit, out var link), Is.True);
            var controller = link.GetComponent<CharacterController>();
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
        }

        private DestructibleLink CreateCrate(Vector3 position)
        {
            var crate = CreateObject("Crate", position);
            crate.AddComponent<BoxCollider>();
            var link = crate.AddComponent<DestructibleLink>();
            link.ResetNew();
            return link;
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
