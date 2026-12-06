using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Enemies.Tests
{
    /// <summary>
    /// 조향 규칙은 막는 것 목록을 직접 넣는 내부 경로로, 막는 것 모으기는 물리 질의로 검증한다.
    /// 에디트 모드에서는 방금 만든 콜라이더가 물리 장면에 반영되지 않았을 수 있어 질의 전에 Physics.SyncTransforms()를 부른다.
    /// </summary>
    public class BlockAvoidanceTests
    {
        // 열려 있는 씬의 오브젝트나 NavMesh에 닿지 않을 만큼 먼 곳.
        private static readonly Vector3 Origin = new Vector3(100000f, 0f, -100000f);

        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in created)
            {
                if (gameObject != null)
                {
                    Object.DestroyImmediate(gameObject);
                }
            }

            created.Clear();
        }

        // ---- 조향(막는 것 직접 주입) ----

        [Test]
        public void BlockerAhead_AddsSideComponent_AndNeverGoesBackward()
        {
            var avoidance = CreateEnemy(Origin).gameObject.AddComponent<BlockAvoidance>();

            var steered = avoidance.Steer(Vector3.forward, 0.1f, Blockers(new Vector3(0f, 0f, 1.2f)));

            Assert.That(Mathf.Abs(steered.x), Is.GreaterThan(0.1f));
            Assert.That(steered.z, Is.GreaterThanOrEqualTo(0f));
            Assert.That(steered.y, Is.Zero);
            Assert.That(steered.magnitude, Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void NoBlockers_KeepsDesiredDirection()
        {
            var avoidance = CreateEnemy(Origin).gameObject.AddComponent<BlockAvoidance>();
            var desired = new Vector3(1f, 0f, 1f).normalized;

            var steered = avoidance.Steer(desired, 0.1f, Blockers());

            Assert.That(Vector3.Distance(steered, desired), Is.LessThan(1e-5f));
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
        }

        [Test]
        public void ZeroDesiredDirection_ReturnsZero_AndResetsState()
        {
            var avoidance = CreateEnemy(Origin).gameObject.AddComponent<BlockAvoidance>();
            avoidance.Steer(Vector3.forward, 0.1f, Blockers(new Vector3(0f, 0f, 1.2f)));
            Assert.That(avoidance.State.Side, Is.Not.EqualTo(BlockSide.None));

            var steered = avoidance.Steer(Vector3.zero, 0.1f, Blockers(new Vector3(0f, 0f, 1.2f)));

            Assert.That(steered, Is.EqualTo(Vector3.zero));
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
        }

        [Test]
        public void ChosenSide_HoldsForSideHoldTime_EvenIfBlockerShiftsToOtherSide()
        {
            var avoidance = CreateEnemy(Origin).gameObject.AddComponent<BlockAvoidance>();

            // +Z로 갈 때 오른쪽은 +X다. 막는 것이 살짝 왼쪽(-X)이면 오른쪽으로 비켜 간다.
            var first = avoidance.Steer(Vector3.forward, 0.1f, Blockers(new Vector3(-0.1f, 0f, 1.2f)));
            Assert.That(first.x, Is.GreaterThan(0f));
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.Right));

            // 기본 유지 시간(0.5초) 안에 막는 것이 살짝 오른쪽으로 옮겨도 그대로다.
            var held = avoidance.Steer(Vector3.forward, 0.1f, Blockers(new Vector3(0.1f, 0f, 1.2f)));
            Assert.That(held.x, Is.GreaterThan(0f));
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.Right));

            // 유지 시간이 지나면 다시 고른다.
            var switched = avoidance.Steer(Vector3.forward, 0.6f, Blockers(new Vector3(0.1f, 0f, 1.2f)));
            Assert.That(switched.x, Is.LessThan(0f));
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.Left));
        }

        [Test]
        public void OnDespawnedAndOnSpawned_ResetState()
        {
            var avoidance = CreateEnemy(Origin).gameObject.AddComponent<BlockAvoidance>();

            avoidance.Steer(Vector3.forward, 0.1f, Blockers(new Vector3(0f, 0f, 1.2f)));
            Assert.That(avoidance.State.Side, Is.Not.EqualTo(BlockSide.None));
            avoidance.OnDespawned();
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
            Assert.That(avoidance.State.HoldRemaining, Is.Zero);

            avoidance.Steer(Vector3.forward, 0.1f, Blockers(new Vector3(0f, 0f, 1.2f)));
            Assert.That(avoidance.State.Side, Is.Not.EqualTo(BlockSide.None));
            avoidance.OnSpawned();
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
            Assert.That(avoidance.State.HoldRemaining, Is.Zero);
        }

        [Test]
        public void BindToNewUnit_ResetsState()
        {
            var enemy = CreateEnemy(Origin);
            var avoidance = enemy.gameObject.AddComponent<BlockAvoidance>();
            Bind(enemy, Team.Enemy).Remove();

            avoidance.Steer(Vector3.forward, 0.1f, Blockers(new Vector3(0f, 0f, 1.2f)));
            Assert.That(avoidance.State.Side, Is.Not.EqualTo(BlockSide.None));

            Bind(enemy, Team.Enemy);

            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
        }

        [Test]
        public void RadiusOf_UsesCharacterControllerTimesScale_OrFallback()
        {
            var withController = CreateObject("WithController");
            withController.transform.localScale = new Vector3(2f, 1f, 3f);
            withController.AddComponent<CharacterController>().radius = 0.4f;
            var without = CreateObject("Without");

            Assert.That(BlockAvoidance.RadiusOf(withController, 0.5f), Is.EqualTo(1.2f).Within(1e-5f));
            Assert.That(BlockAvoidance.RadiusOf(without, 0.7f), Is.EqualTo(0.7f));
            Assert.That(BlockAvoidance.RadiusOf(without, float.NaN), Is.Zero);
            Assert.That(BlockAvoidance.RadiusOf(null, 0.3f), Is.EqualTo(0.3f));
        }

        // ---- 막는 것 모으기(물리 질의) ----

        [Test]
        public void Collect_FindsLivingUnitAhead_WithRelativePosition()
        {
            var enemy = CreateEnemy(Origin);
            var avoidance = enemy.gameObject.AddComponent<BlockAvoidance>();
            Bind(enemy, Team.Enemy);
            CreateUnitObstacle(Origin + new Vector3(0f, 0f, 1.5f), Team.Player);

            var results = Collect(avoidance);

            Assert.That(results.Count, Is.EqualTo(1));
            Assert.That(results[0].RelativePosition.X, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(results[0].RelativePosition.Y, Is.Zero);
            Assert.That(results[0].RelativePosition.Z, Is.EqualTo(1.5f).Within(1e-3f));
            Assert.That(results[0].Radius, Is.EqualTo(0.5f).Within(1e-5f));
        }

        [Test]
        public void Collect_IgnoresSelf_DownedUnit_UnboundLink_AndNonUnitCollider()
        {
            var enemy = CreateEnemy(Origin);
            var avoidance = enemy.gameObject.AddComponent<BlockAvoidance>();
            Bind(enemy, Team.Enemy);

            var downed = CreateUnitObstacle(Origin + new Vector3(0f, 0f, 1.5f), Team.Player);
            downed.TakeDamage(new DamageInfo(downed.MaxHealth, DamageKind.NormalAttack));
            Assert.That(downed.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(downed.IsRemoved, Is.False);

            var unbound = CreateObject("UnboundLink");
            unbound.transform.position = Origin + new Vector3(1f, 0f, 1f);
            unbound.AddComponent<CapsuleCollider>();
            unbound.AddComponent<UnitLink>();

            var wall = CreateObject("Wall");
            wall.transform.position = Origin + new Vector3(-1f, 0f, 1f);
            wall.AddComponent<BoxCollider>();

            Assert.That(Collect(avoidance), Is.Empty);
        }

        [Test]
        public void Collect_UnitWithSeveralColliders_CountedOnce()
        {
            var enemy = CreateEnemy(Origin);
            var avoidance = enemy.gameObject.AddComponent<BlockAvoidance>();
            Bind(enemy, Team.Enemy);
            var obstacle = CreateObject("TwoColliders");
            obstacle.transform.position = Origin + new Vector3(0f, 0f, 1.5f);
            obstacle.AddComponent<CapsuleCollider>();
            var child = CreateObject("Child");
            child.transform.SetParent(obstacle.transform, false);
            child.AddComponent<SphereCollider>();
            obstacle.AddComponent<UnitLink>().Bind(registry.Create(PlayerDefinition(), Team.Player,
                obstacle.transform.position.ToNumerics()));

            Assert.That(Collect(avoidance).Count, Is.EqualTo(1));
        }

        [Test]
        public void Steer_WithPhysics_SidestepsPlayerStandingAhead()
        {
            var enemy = CreateEnemy(Origin);
            var avoidance = enemy.gameObject.AddComponent<BlockAvoidance>();
            Bind(enemy, Team.Enemy);
            CreateUnitObstacle(Origin + new Vector3(0f, 0f, 1.5f), Team.Player);
            Physics.SyncTransforms();

            var steered = avoidance.Steer(Vector3.forward, 0.1f);

            Assert.That(Mathf.Abs(steered.x), Is.GreaterThan(0.1f));
            Assert.That(steered.z, Is.GreaterThanOrEqualTo(0f));
        }

        // ---- GateAttackerDriver 연결 ----

        [TestCase(true)]
        [TestCase(false)]
        public void GateAttackerDriver_SteersIntentOnlyWhenBlockAvoidanceAttached(bool attach)
        {
            var context = CreateContext();
            var enemy = CreateEnemy(Origin);
            if (attach)
            {
                enemy.gameObject.AddComponent<BlockAvoidance>();
            }

            var driver = enemy.gameObject.AddComponent<GateAttackerDriver>();
            driver.Initialize(context,
                new AttackDefinition(20, 2f, 1.5f, magazineSize: 0, reloadTime: 0f), new GateAttackerSettings(0f));
            Bind(enemy, Team.Enemy);
            CreateUnitObstacle(Origin + new Vector3(0f, 0f, 1.5f), Team.Player);
            Physics.SyncTransforms();

            driver.Step(0.1f, Origin + new Vector3(0f, 0f, 9.5f));

            var direction = driver.LastIntent.Direction;
            if (attach)
            {
                Assert.That(System.Math.Abs(direction.X), Is.GreaterThan(0.1f));
                Assert.That(direction.Z, Is.GreaterThanOrEqualTo(0f));
            }
            else
            {
                Assert.That(direction.X, Is.EqualTo(0f).Within(1e-5f));
                Assert.That(direction.Z, Is.EqualTo(1f).Within(1e-5f));
            }
        }

        [Test]
        public void GateAttackerDriver_InRange_DoesNotSteer()
        {
            var context = CreateContext();
            var enemy = CreateEnemy(Origin);
            var avoidance = enemy.gameObject.AddComponent<BlockAvoidance>();
            var driver = enemy.gameObject.AddComponent<GateAttackerDriver>();
            driver.Initialize(context,
                new AttackDefinition(20, 2f, 1.5f, magazineSize: 0, reloadTime: 0f), new GateAttackerSettings(1f));
            Bind(enemy, Team.Enemy);
            CreateUnitObstacle(Origin + new Vector3(0f, 0f, 1.5f), Team.Player);
            Physics.SyncTransforms();

            driver.Step(0.1f, Origin + new Vector3(0f, 0f, 1f));

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
        }

        // 거점은 막는 것을 훑는 구 바깥(+Z 10m)에 둔다. 거점에는 UnitLink가 없어 걸려도 빠진다.
        private EnemyContext CreateContext()
        {
            var gateObject = CreateObject("Gate");
            gateObject.transform.position = Origin + new Vector3(0f, 0f, 10f);
            var gateLink = gateObject.AddComponent<GateLink>();
            gateLink.Bind(new Gate(Team.Player, 1000));
            var gateCollider = gateObject.AddComponent<BoxCollider>();

            var context = CreateObject("EnemyContext").AddComponent<EnemyContext>();
            context.SetGate(gateLink, gateCollider);
            context.SetRegistry(registry);
            return context;
        }

        private static List<Blocker> Blockers(params Vector3[] relativePositions)
        {
            var list = new List<Blocker>();
            foreach (var position in relativePositions)
            {
                list.Add(new Blocker(position.ToNumerics(), 0.5f));
            }

            return list;
        }

        private static List<Blocker> Collect(BlockAvoidance avoidance)
        {
            Physics.SyncTransforms();
            var results = new List<Blocker>();
            avoidance.CollectBlockers(results);
            return results;
        }

        // 적 몸: CharacterController(기본 반지름 0.5) + 이동 + 연결 + 길찾기.
        private UnitLink CreateEnemy(Vector3 position)
        {
            var gameObject = CreateObject("Enemy");
            gameObject.transform.position = position;
            gameObject.AddComponent<CharacterController>();
            gameObject.AddComponent<UnitMotorDriver>();
            gameObject.AddComponent<EnemyNavigator>();
            return gameObject.AddComponent<UnitLink>();
        }

        // 길을 막는 유닛. 물리 질의가 확실히 찾도록 일반 캡슐 콜라이더(반지름 0.5)를 쓴다.
        private Unit CreateUnitObstacle(Vector3 position, Team team)
        {
            var gameObject = CreateObject("Obstacle");
            gameObject.transform.position = position;
            gameObject.AddComponent<CapsuleCollider>();
            var unit = registry.Create(team == Team.Player ? PlayerDefinition() : EnemyDefinition(), team,
                position.ToNumerics());
            gameObject.AddComponent<UnitLink>().Bind(unit);
            return unit;
        }

        private Unit Bind(UnitLink link, Team team)
        {
            var unit = registry.Create(team == Team.Player ? PlayerDefinition() : EnemyDefinition(), team,
                link.transform.position.ToNumerics());
            link.Bind(unit);
            return unit;
        }

        private GameObject CreateObject(string name)
        {
            var gameObject = new GameObject(name);
            created.Add(gameObject);
            return gameObject;
        }

        private static UnitDefinition EnemyDefinition()
        {
            return new UnitDefinition(100, removeOnDowned: true, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
        }

        private static UnitDefinition PlayerDefinition()
        {
            return new UnitDefinition(100, removeOnDowned: false, autoRevive: true, autoReviveDelay: 10f,
                revivePoint: RevivePointRule.TeamRevivePoint, reviveHealthRatio: 0.5f);
        }
    }
}
