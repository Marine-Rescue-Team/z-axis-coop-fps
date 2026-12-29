using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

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
        private NavMeshData navMeshData;
        private NavMeshDataInstance navMesh;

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
            if (navMesh.valid)
            {
                NavMesh.RemoveNavMeshData(navMesh);
            }

            navMesh = default;
            if (navMeshData != null)
            {
                Object.DestroyImmediate(navMeshData);
                navMeshData = null;
            }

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
        [TestCase(13f, 1f, 0)]
        [TestCase(12f, 0f, 1)]
        [TestCase(3f, 0f, 1)]
        public void Step_ApproachesThenStandsStillToThrow(float distance, float directionZ, int throwCount)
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
        public void Step_StandsStillAndFacesTarget()
        {
            BindEnemy();
            Initialize();
            CreateUnit(Team.Player, Origin + Vector3.right * 12f);

            for (var i = 0; i < 10; i++)
            {
                driver.Step(0.5f);
                Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            }

            Assert.That(Vector3.Angle(driver.transform.forward, Vector3.right), Is.LessThan(1f));
            Assert.That(spawner.SpawnCount, Is.EqualTo(2));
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
        public void Step_WhenOwnUnitIsDownedButNotRemoved_HoldsStillAndDoesNotThrow()
        {
            // 쓰러진 몸이 남는 적(#145): 연결은 유지되지만 움직이거나 던지거나 돌아서지 않는다.
            Initialize();
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var unit = registry.Create(definition, Team.Enemy, Origin.ToNumerics());
            driver.GetComponent<UnitLink>().Bind(unit);
            CreateUnit(Team.Player, Origin + Vector3.forward * 20f);
            driver.Step(0.1f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));
            var rotation = driver.transform.rotation;

            unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
            // 살아 있었다면 서서 던지고 돌아설 거리의 플레이어.
            CreateUnit(Team.Player, Origin + Vector3.right * 12f);
            driver.Step(0.5f);

            Assert.That(unit.IsRemoved, Is.False);
            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(driver.LastIntent.Jump, Is.False);
            Assert.That(spawner.SpawnCount, Is.Zero);
            Assert.That(Quaternion.Angle(driver.transform.rotation, rotation), Is.LessThan(0.01f));
        }

        [Test]
        public void Step_WhenOwnUnitIsDowned_DoesNotCheckTargetVisibility()
        {
            Initialize();
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var unit = registry.Create(definition, Team.Enemy, Origin.ToNumerics());
            driver.GetComponent<UnitLink>().Bind(unit);
            CreateUnit(Team.Player, Origin + Vector3.right * 12f);
            // 시야 검사(레이)를 세는 대리자로 바꿔 둔다. 살아 있을 때는 검사 거리 안의 플레이어를 본다.
            var checks = 0;
            typeof(RangedHarasserDriver).GetField("isTargetVisible", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(driver, new System.Func<Unit, bool>(_ =>
                {
                    checks++;
                    return true;
                }));
            driver.Step(0.1f);
            Assert.That(checks, Is.GreaterThan(0));
            var checksWhileAlive = checks;
            var throwsWhileAlive = spawner.SpawnCount;

            unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
            driver.Step(3f);

            Assert.That(checks, Is.EqualTo(checksWhileAlive));
            Assert.That(spawner.SpawnCount, Is.EqualTo(throwsWhileAlive));
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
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
        public void Step_WallBetweenPlayer_DoesNotThrowAndApproachesStraightWithoutNavMesh_ThenThrowsWhenClear()
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.forward * 12f);
            var wall = CreateWall(Origin + Vector3.forward * 6f, new Vector3(4f, 4f, 0.5f));
            Physics.SyncTransforms();

            // 가려져 있으니 다가간다. 이 자리엔 NavMesh가 아예 없어(출발점도 NavMesh 밖) 길이 없다고 단정하지 않고 곧장 간다.
            driver.Step(0.25f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));
            Assert.That(driver.GetComponent<EnemyNavigator>().IsDestinationUnreachable, Is.False);
            Assert.That(spawner.SpawnCount, Is.Zero);

            Object.DestroyImmediate(wall);
            Physics.SyncTransforms();
            driver.Step(0.1f);

            // 다시 보이면 그 자리에 서서 던진다.
            Assert.That(spawner.SpawnCount, Is.EqualTo(1));
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
        }

        [Test]
        public void Step_HiddenCloserPlayer_DoesNotBlockThrowAtVisiblePlayer()
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.forward * 5f);
            CreateWall(Origin + Vector3.forward * 2.5f, new Vector3(4f, 4f, 0.5f));
            CreateUnit(Team.Player, Origin + Vector3.right * 12f);
            Physics.SyncTransforms();

            driver.Step(0.1f);

            // 오른쪽 12m의 보이는 플레이어에게 던지고 그 플레이어 기준으로 좌우(±Z)로 움직인다.
            Assert.That(spawner.SpawnCount, Is.EqualTo(1));
            Assert.That(driver.LastIntent.Direction.X, Is.Zero);
            spawner.Projectile.Step(0.4f);
            Assert.That(spawner.Projectile.transform.position.x, Is.EqualTo(Origin.x + 6f).Within(0.02f));
        }

        [Test]
        public void Step_HiddenPlayerWithoutPath_StandsStill_ThenMovesWhenPathAppears()
        {
            // 키다리 쪽에만 NavMesh 섬이 있다(x ±3, z -2~14).
            BuildNavMeshIsland(Origin + new Vector3(0f, -0.5f, 6f), new Vector3(6f, 1f, 16f));
            Initialize();
            BindEnemy();
            var player = CreateUnit(Team.Player, Origin + new Vector3(10f, 0f, 6f));
            CreateWall(Origin + new Vector3(5f, 0f, 3f), new Vector3(0.5f, 4f, 8f));
            CreateWall(Origin + new Vector3(0f, 0f, 9f), new Vector3(4f, 4f, 0.5f));
            Physics.SyncTransforms();

            // 섬 밖의 가려진 플레이어에게는 길이 없다. 유예가 지나도 벽을 향해 걷지 않고 선다.
            driver.Step(0.2f);
            driver.Step(0.2f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(spawner.SpawnCount, Is.Zero);

            // 플레이어가 섬 위(여전히 벽 뒤)로 옮기면 길이 생겨 다시 다가간다.
            player.Position = (Origin + new Vector3(0f, 0f, 12f)).ToNumerics();
            driver.Step(0.1f);

            Assert.That(driver.GetComponent<EnemyNavigator>().IsDestinationUnreachable, Is.False);
            Assert.That(driver.LastIntent.Direction.Z, Is.GreaterThan(0.5f));
            Assert.That(spawner.SpawnCount, Is.Zero);
        }

        // 섬 두 개(키다리 쪽 z -2~6, 플레이어 쪽 z 10~18)가 떨어져 있어 길은 키다리 섬의 끝까지만 간다(PathPartial).
        // 그 끝까지 걸어간 뒤에는 가려진 플레이어 쪽으로 더 걷지 않고 선다.
        [Test]
        public void Step_HiddenPlayerOnOtherIsland_WalksToPartialPathEndThenStands()
        {
            BuildNavMeshIslands(new[]
            {
                (Origin + new Vector3(0f, -0.5f, 2f), new Vector3(6f, 1f, 8f)),
                (Origin + new Vector3(0f, -0.5f, 14f), new Vector3(6f, 1f, 8f)),
            });
            Initialize();
            var enemy = BindEnemy();
            CreateUnit(Team.Player, Origin + new Vector3(0f, 0f, 14f));
            CreateWall(Origin + new Vector3(0f, 0f, 8f), new Vector3(6f, 4f, 0.5f));
            Physics.SyncTransforms();
            var navigator = driver.GetComponent<EnemyNavigator>();

            var stopped = false;
            for (var step = 0; step < 200; step++)
            {
                driver.Step(0.1f);
                var direction = driver.LastIntent.Direction;
                if (direction == System.Numerics.Vector3.Zero)
                {
                    stopped = true;
                    break;
                }

                // 모터 대신 의도한 방향으로 0.2m씩 옮긴다.
                var moved = driver.transform.position + direction.ToUnity() * 0.2f;
                driver.transform.position = moved;
                enemy.Position = moved.ToNumerics();
                Physics.SyncTransforms();
            }

            Assert.That(stopped, Is.True);
            Assert.That(navigator.IsDestinationUnreachable, Is.True);
            // 섬의 플레이어 쪽 끝(z 6에서 에이전트 반지름만큼 안쪽) 가까이까지 걸어왔다.
            Assert.That(driver.transform.position.z - Origin.z, Is.GreaterThan(4.5f).And.LessThan(6.2f));
            Assert.That(spawner.SpawnCount, Is.Zero);
        }

        // 다른 섬의 보이는 플레이어. 유지 거리(12m)까지 갈 길이 없으면 잠시 뒤 사거리 안에서 서서 던진다.
        [Test]
        public void Step_VisiblePlayerOnOtherIsland_StandsAndThrowsWithinRange()
        {
            BuildNavMeshIslands(new[]
            {
                (Origin + new Vector3(0f, -0.5f, 0f), new Vector3(3f, 1f, 3f)),
                (Origin + new Vector3(0f, -0.5f, 15f), new Vector3(3f, 1f, 3f)),
            });
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + new Vector3(0f, 0f, 15f));
            Physics.SyncTransforms();

            // 이 시험은 몸을 옮기지 않는다. 길 끝에 막혀 더 가지 못하는 것과 같다.
            for (var step = 0; step < 4; step++)
            {
                driver.Step(0.1f);
                Assert.That(spawner.SpawnCount, Is.Zero);
            }

            driver.transform.position += Vector3.forward * 1.2f;
            driver.Brain.Owner.Position = driver.transform.position.ToNumerics();
            for (var step = 0; step < 12; step++)
            {
                driver.Step(0.1f);
            }

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(spawner.SpawnCount, Is.EqualTo(1));
        }

        // 벽 뒤 플레이어 A를 쫓아 다가가다(chase), 가까이 보이는 B로 대상이 바뀌면 그 자리에 서서 B에게 던진다.
        [Test]
        public void Step_TargetSwitchFromHiddenToVisible_StopsAndThrows()
        {
            Initialize();
            BindEnemy();
            CreateUnit(Team.Player, Origin + Vector3.forward * 8f);
            CreateWall(Origin + Vector3.forward * 4f, new Vector3(4f, 4f, 0.5f));
            Physics.SyncTransforms();
            driver.Step(0.4f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));

            CreateUnit(Team.Player, Origin + Vector3.right * 5f);
            // B가 보인 지 0.3초가 되기 전에는 A를 붙잡아 둔다.
            driver.Step(0.2f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));

            driver.Step(0.2f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(spawner.SpawnCount, Is.EqualTo(1));
        }

        // 높이 2.8m 몸(손 높이 규칙을 보는 시험 치수. 키다리 프리팹은 2.0m다, #235)의 손 높이(약 2.38m)에서 본다. 0.6m 벽은 발 높이만 가리고,
        // 0.9m 벽은 몸 중심(1.4m)에서 본 시야까지 가리지만 손 높이는 가리지 않는다. 3m 벽은 손 높이까지 가린다.
        [TestCase(0.6f, 1)]
        [TestCase(0.9f, 1)]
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
            CreateWall(Origin + new Vector3(0f, wallHeight * 0.5f, 6f), new Vector3(4f, wallHeight, 0.5f));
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

        [Test]
        public void ApproachThenHold_ResetsAvoidanceState()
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
                new RangedHarasserSettings(12f, 1.5f, 0.8f, 2f, 1.5f, 0.2f), projectilePrefab, spawner);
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

        // 피해 대상이 없는 맵 지형(벽).
        private GameObject CreateWall(Vector3 position, Vector3 size)
        {
            var wall = CreateObject("Wall");
            wall.transform.position = position;
            wall.transform.localScale = size;
            wall.AddComponent<BoxCollider>();
            return wall;
        }

        // 위가 걸을 수 있는 상자 하나로 NavMesh를 굽는다. TearDown에서 뺀다.
        private void BuildNavMeshIsland(Vector3 center, Vector3 size)
        {
            BuildNavMeshIslands(new[] { (center, size) });
        }

        // 위가 걸을 수 있는 상자 여러 개로 NavMesh 하나를 굽는다. 상자끼리 떨어져 있으면 서로 닿지 않는 섬이 된다.
        private void BuildNavMeshIslands((Vector3 Center, Vector3 Size)[] boxes)
        {
            var sources = new List<NavMeshBuildSource>();
            var bounds = new Bounds(boxes[0].Center, boxes[0].Size);
            foreach (var box in boxes)
            {
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    size = box.Size,
                    transform = Matrix4x4.TRS(box.Center, Quaternion.identity, Vector3.one),
                    area = 0,
                });
                bounds.Encapsulate(new Bounds(box.Center, box.Size));
            }

            bounds.Expand(new Vector3(2f, 4f, 2f));
            navMeshData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources, bounds, Vector3.zero,
                Quaternion.identity);
            Assert.That(navMeshData, Is.Not.Null);
            navMesh = NavMesh.AddNavMeshData(navMeshData);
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
