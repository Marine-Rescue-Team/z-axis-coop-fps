using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace Game.Enemies.Tests
{
    public class RangedHarasserDriverTests
    {
        // 열린 씬의 NavMesh에 닿지 않는 곳에서 직진 경로를 검증한다.
        private static readonly Vector3 Origin = new Vector3(100000f, 0f, 100000f);
        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;
        private EnemyContext context;
        private RangedHarasserDriver driver;
        private GameObject projectilePrefab;
        private SpawnProbe spawner;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            context = CreateObject("Enemy Context").AddComponent<EnemyContext>();
            context.SetRegistry(registry);
            var enemy = CreateObject("Lanky");
            enemy.transform.position = Origin;
            driver = enemy.AddComponent<RangedHarasserDriver>();
            projectilePrefab = CreateObject("Projectile Prefab");
            projectilePrefab.AddComponent<EnemyProjectile>();
            var projectile = CreateObject("Spawned Projectile").AddComponent<EnemyProjectile>();
            spawner = new SpawnProbe(projectile);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in created)
            {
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

        [TestCase(17f, 1f, 0)]
        [TestCase(14f, 1f, 1)]
        [TestCase(10f, -1f, 1)]
        public void Step_SetsApproachOrRetreatIntent(float distance, float directionZ, int throwCount)
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + new Vector3(0f, 30f, distance));

            driver.Step(0.1f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(new System.Numerics.Vector3(0f, 0f, directionZ)));
            Assert.That(driver.LastIntent.Jump, Is.False);
            Assert.That(spawner.SpawnCount, Is.EqualTo(throwCount));
        }

        [Test]
        public void Step_StrafesAndFacesTarget_ThenSwitchesSide()
        {
            BindEnemy();
            Initialize();
            CreateUnit(Team.Player, Origin + Vector3.right * 12f);

            driver.Step(0.5f);
            var firstDirection = driver.LastIntent.Direction;

            Assert.That(firstDirection, Is.EqualTo(-System.Numerics.Vector3.UnitZ));
            Assert.That(Vector3.Angle(driver.transform.forward, Vector3.right), Is.LessThan(1f));

            driver.Step(1.5f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(-firstDirection));
            Assert.That(Vector3.Angle(driver.transform.forward, Vector3.right), Is.LessThan(1f));
        }

        [Test]
        public void Step_WithoutLivePlayer_ClearsIntentAndDoesNotThrow()
        {
            Initialize();
            BindEnemy();
            var player = CreateUnit(Team.Player, Origin + Vector3.forward * 20f);
            driver.Step(0.1f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));

            player.TakeDamage(new DamageInfo(player.MaxHealth, DamageKind.NormalAttack));
            CreateUnit(Team.Enemy, Origin + Vector3.right);
            driver.Step(0.1f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(driver.LastIntent.Jump, Is.False);
            Assert.That(spawner.SpawnCount, Is.Zero);
        }

        [Test]
        public void Step_ThrowsAtNearestAlivePlayerAndLaunchesSpawnedProjectile()
        {
            Initialize();
            BindEnemy();
            var downed = CreateUnit(Team.Player, Origin + Vector3.left);
            downed.TakeDamage(new DamageInfo(downed.MaxHealth, DamageKind.NormalAttack));
            CreateUnit(Team.Player, Origin + Vector3.forward * 15f);
            var nearest = CreateUnit(Team.Player, Origin + Vector3.right * 12f);

            driver.Step(0.1f);

            Assert.That(spawner.SpawnCount, Is.EqualTo(1));
            Assert.That(spawner.Prefab, Is.SameAs(projectilePrefab));
            Assert.That(spawner.SpawnPosition, Is.EqualTo(Origin));
            Assert.That(nearest.CurrentHealth, Is.EqualTo(nearest.MaxHealth));

            // 이동한 플레이어의 새 위치가 아니라 던질 때의 목표 지점으로 날아간다.
            nearest.Position += System.Numerics.Vector3.UnitZ * 3f;
            spawner.Projectile.Step(0.4f);
            Assert.That(spawner.Projectile.transform.position.x, Is.EqualTo(Origin.x + 6f));
            Assert.That(spawner.Projectile.transform.position.z, Is.EqualTo(Origin.z));
            Assert.That(spawner.Projectile.transform.position.y, Is.GreaterThan(Origin.y));
            Assert.That(spawner.DespawnCount, Is.Zero);
        }

        [Test]
        public void Step_WallBetweenPlayer_ApproachesWithoutThrowing_ThenThrowsWhenClear()
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.forward * 12f);
            var wall = CreateObject("Wall");
            wall.transform.position = Origin + Vector3.forward * 6f;
            wall.transform.localScale = new Vector3(4f, 4f, 0.5f);
            wall.AddComponent<BoxCollider>();
            Physics.SyncTransforms();

            // 좌우로 움직일 거리지만 벽에 가려 보이지 않으니 던지지 않고 다가간다.
            driver.Step(0.1f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));
            Assert.That(spawner.SpawnCount, Is.Zero);

            Object.DestroyImmediate(wall);
            Physics.SyncTransforms();
            driver.Step(0.1f);

            Assert.That(spawner.SpawnCount, Is.EqualTo(1));
            Assert.That(driver.LastIntent.Direction.Z, Is.Zero);
        }

        // 키다리(빌더와 같은 높이 2.8m 몸)의 발 높이는 가리지만 손 높이(약 2.38m)는 가리지 않는 0.6m 벽이면 던지고,
        // 손 높이까지 가리는 3m 벽이면 던지지 않는다.
        [TestCase(0.6f, 1)]
        [TestCase(3f, 0)]
        public void Step_ThrowSightStartsAtHandHeight(float wallHeight, int throwCount)
        {
            var controller = driver.GetComponent<CharacterController>();
            controller.height = 2.8f;
            controller.radius = 0.3f;
            controller.center = new Vector3(0f, 1.4f, 0f);
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.forward * 12f);
            var wall = CreateObject("Wall");
            wall.transform.position = Origin + new Vector3(0f, wallHeight * 0.5f, 6f);
            wall.transform.localScale = new Vector3(4f, wallHeight, 0.5f);
            wall.AddComponent<BoxCollider>();
            Physics.SyncTransforms();

            driver.Step(0.1f);

            Assert.That(spawner.SpawnCount, Is.EqualTo(throwCount));
        }

        [Test]
        public void Step_OtherUnitBetweenPlayer_StillThrows()
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.forward * 12f);
            CreateBlockingEnemy(Origin + Vector3.forward * 6f);
            Physics.SyncTransforms();

            driver.Step(0.1f);

            Assert.That(spawner.SpawnCount, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InitializeAndBind_WorkInEitherOrder_AndRebindWithoutPoolingResetsAttack(bool bindFirst)
        {
            CreateUnit(Team.Player, Origin + Vector3.forward * 12f);
            Unit first;
            if (bindFirst)
            {
                first = BindEnemy();
                Assert.That(driver.Brain, Is.Null);
                Initialize();
            }
            else
            {
                Initialize();
                Assert.That(driver.Brain, Is.Null);
                first = BindEnemy();
            }

            var firstBrain = driver.Brain;
            Assert.That(firstBrain, Is.Not.Null);
            driver.Step(0.1f);
            Assert.That(spawner.SpawnCount, Is.EqualTo(1));
            spawner.Projectile.Step(0.8f);
            Assert.That(spawner.DespawnCount, Is.EqualTo(1));

            first.Remove();
            Assert.That(driver.Brain, Is.Null);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            BindEnemy();
            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.Brain, Is.Not.SameAs(firstBrain));
            driver.Step(0.1f);

            Assert.That(spawner.SpawnCount, Is.EqualTo(2));
        }

        [Test]
        public void Step_AfterMatchEnds_StopsWithoutTickingBrain()
        {
            var match = new Match(100);
            match.Start();
            context.SetMatch(match);
            registry = match.Registry;
            Initialize();
            BindEnemy();
            var player = CreateUnit(Team.Player, Origin + Vector3.forward * 20f);
            driver.Step(0.1f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));

            player.Position = (Origin + Vector3.forward * 12f).ToNumerics();
            match.Base.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            driver.Step(3f);

            Assert.That(driver.LastIntent, Is.EqualTo(MoveIntent.None));
            Assert.That(spawner.SpawnCount, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PoolReturn_RequiresFreshInitializationAndBind(bool initializeFirst)
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.forward * 12f);
            driver.Step(0.1f);
            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(spawner.SpawnCount, Is.EqualTo(1));

            driver.OnDespawned();
            Assert.That(driver.Brain, Is.Null);
            Assert.That(driver.Context, Is.Null);
            Assert.That(driver.LastIntent, Is.EqualTo(MoveIntent.None));
            driver.OnSpawned();
            if (initializeFirst)
            {
                // 아직 이전 유닛이 링크에 남아 있어도 새 연결을 받기 전에는 두뇌가 없다.
                Initialize();
            }

            driver.Step(0.1f);
            Assert.That(driver.Brain, Is.Null);
            Assert.That(spawner.SpawnCount, Is.EqualTo(1));

            var next = BindEnemy();
            if (!initializeFirst)
            {
                driver.Step(0.1f);
                Assert.That(driver.Brain, Is.Null);
                Assert.That(spawner.SpawnCount, Is.EqualTo(1));
                Initialize();
            }

            Assert.That(driver.Brain.Owner, Is.SameAs(next));
        }

        [Test]
        public void EarlierUnboundListenerRebinds_LateUnboundKeepsNewBrain()
        {
            var link = driver.GetComponent<UnitLink>();
            var next = CreateUnit(Team.Enemy, Origin);
            void Rebind(UnitLink unboundLink) => unboundLink.Bind(next);
            link.Unbound += Rebind;
            Initialize();
            BindEnemy();

            link.Unbind();
            link.Unbound -= Rebind;

            Assert.That(link.Unit, Is.SameAs(next));
            Assert.That(driver.Brain.Owner, Is.SameAs(next));
        }

        [Test]
        public void RebindDuringThrow_KeepsNewBrainAndDiscardsOldMovement()
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.right * 12f);
            var previousBrain = driver.Brain;
            var previousRotation = driver.transform.rotation;
            Unit next = null;
            previousBrain.Thrown += (_, _, _) => next = BindEnemy();

            driver.Step(0.25f);

            Assert.That(next, Is.Not.Null);
            Assert.That(driver.Brain.Owner, Is.SameAs(next));
            Assert.That(driver.LastIntent, Is.EqualTo(MoveIntent.None));
            Assert.That(driver.transform.rotation, Is.EqualTo(previousRotation));
        }

        [Test]
        public void OnDisable_ClearsIntent()
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.forward * 20f);
            driver.Step(0.1f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));

            // 에디트 모드에서는 OnDisable이 불리지 않아 직접 부른다.
            typeof(RangedHarasserDriver).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(driver, null);

            Assert.That(driver.LastIntent, Is.EqualTo(MoveIntent.None));
        }

        [Test]
        public void OnDisable_ResetsAvoidanceState_AndReenabledApproachChoosesAgain()
        {
            var avoidance = driver.gameObject.AddComponent<BlockAvoidance>();
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + new Vector3(0f, 30f, 17f));
            var blocker = CreateBlockingEnemy(Origin + new Vector3(-0.1f, 0f, 1.5f));
            Physics.SyncTransforms();

            // 막는 유닛이 살짝 왼쪽이라 오른쪽으로 비킨다.
            driver.Step(0.1f);
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.Right));

            // 에디트 모드에서는 OnDisable이 불리지 않아 직접 부른다.
            typeof(RangedHarasserDriver).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(driver, null);
            Assert.That(driver.LastIntent, Is.EqualTo(MoveIntent.None));
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
            Assert.That(avoidance.State.HoldRemaining, Is.Zero);

            // 꺼진 사이 막는 유닛이 반대편으로 옮겼다. 다시 켜진 뒤 첫 접근은 예전 쪽(오른쪽)이 아니라 왼쪽으로 비킨다.
            blocker.transform.position = Origin + new Vector3(0.1f, 0f, 1.5f);
            Physics.SyncTransforms();
            driver.Step(0.1f);

            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.Left));
            Assert.That(driver.LastIntent.Direction.X, Is.LessThan(0f));
        }

        [Test]
        public void Approach_SteersAroundUnitAhead()
        {
            var avoidance = driver.gameObject.AddComponent<BlockAvoidance>();
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + new Vector3(0f, 30f, 17f));
            CreateBlockingEnemy(Origin + new Vector3(0f, 0f, 1.5f));
            Physics.SyncTransforms();

            driver.Step(0.1f);

            var direction = driver.LastIntent.Direction;
            Assert.That(System.Math.Abs(direction.X), Is.GreaterThan(0.1f));
            Assert.That(direction.Z, Is.GreaterThan(0f));
            Assert.That(avoidance.State.Side, Is.Not.EqualTo(BlockSide.None));
        }

        // 좌우 이동(대상이 오른쪽 12m라 -Z로 감)과 물러남(대상이 앞 10m라 -Z로 감) 모두 가는 쪽 바로 앞에 유닛이 있다.
        [TestCase(12f, 0f)]
        [TestCase(0f, 10f)]
        public void StrafeAndRetreat_DoNotSteer(float targetX, float targetZ)
        {
            var avoidance = driver.gameObject.AddComponent<BlockAvoidance>();
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + new Vector3(targetX, 0f, targetZ));
            CreateBlockingEnemy(Origin + new Vector3(0f, 0f, -1.5f));
            Physics.SyncTransforms();

            driver.Step(0.5f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(-System.Numerics.Vector3.UnitZ));
            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
        }

        [Test]
        public void ApproachThenStrafe_ResetsAvoidanceState()
        {
            var avoidance = driver.gameObject.AddComponent<BlockAvoidance>();
            Initialize();
            BindEnemy();
            var player = CreateUnit(Team.Player, Origin + new Vector3(0f, 30f, 17f));
            CreateBlockingEnemy(Origin + new Vector3(0f, 0f, 1.5f));
            Physics.SyncTransforms();
            driver.Step(0.1f);
            Assert.That(avoidance.State.Side, Is.Not.EqualTo(BlockSide.None));

            player.Position = (Origin + Vector3.right * 12f).ToNumerics();
            driver.Step(0.1f);

            Assert.That(avoidance.State.Side, Is.EqualTo(BlockSide.None));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DestroyedProjectilePrefab_CannotBeUsed(bool bindBeforeDestroy)
        {
            Initialize();
            if (bindBeforeDestroy)
            {
                BindEnemy();
                Assert.That(driver.Brain, Is.Not.Null);
            }

            Object.DestroyImmediate(projectilePrefab);
            if (!bindBeforeDestroy)
            {
                BindEnemy();
                Assert.That(driver.Brain, Is.Null);
            }

            CreateUnit(Team.Player, Origin + Vector3.forward * 12f);
            driver.Step(0.1f);

            Assert.That(spawner.SpawnCount, Is.Zero);
        }

        private void Initialize()
        {
            driver.Initialize(context, new AttackDefinition(10, 2.5f, 16f, 0, 0f),
                new RangedHarasserSettings(12f, 1.5f, 2f, 0.8f, 2f, 1.5f, 0.2f), projectilePrefab, spawner);
        }

        private Unit BindEnemy()
        {
            var unit = CreateUnit(Team.Enemy, Origin);
            driver.GetComponent<UnitLink>().Bind(unit);
            return unit;
        }

        private Unit CreateUnit(Team team, Vector3 position)
        {
            var definition = new UnitDefinition(100, removeOnDowned: team == Team.Enemy, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            return registry.Create(definition, team, position.ToNumerics());
        }

        // 길을 막는 다른 적. 대상으로 뽑히지 않게 적 편이고, 물리 질의가 찾도록 캡슐 콜라이더를 단다.
        private GameObject CreateBlockingEnemy(Vector3 position)
        {
            var blocker = CreateObject("Blocking Enemy");
            blocker.transform.position = position;
            blocker.AddComponent<CapsuleCollider>();
            blocker.AddComponent<UnitLink>().Bind(CreateUnit(Team.Enemy, position));
            return blocker;
        }

        private GameObject CreateObject(string name)
        {
            var gameObject = new GameObject(name);
            created.Add(gameObject);
            return gameObject;
        }

        private sealed class SpawnProbe : IObjectSpawner
        {
            public EnemyProjectile Projectile { get; }
            public GameObject Prefab { get; private set; }
            public Vector3 SpawnPosition { get; private set; }
            public int SpawnCount { get; private set; }
            public int DespawnCount { get; private set; }

            public SpawnProbe(EnemyProjectile projectile)
            {
                Projectile = projectile;
            }

            public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
            {
                Prefab = prefab;
                SpawnPosition = position;
                SpawnCount++;
                Projectile.transform.SetPositionAndRotation(position, rotation);
                Projectile.OnSpawned();
                return Projectile.gameObject;
            }

            public void Despawn(GameObject instance)
            {
                DespawnCount++;
                Projectile.OnDespawned();
            }
        }
    }
}
