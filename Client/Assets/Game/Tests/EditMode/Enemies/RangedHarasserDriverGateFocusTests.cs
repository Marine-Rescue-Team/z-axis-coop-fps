using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace Game.Enemies.Tests
{
    /// <summary>
    /// 거점을 주 목표로 삼는 원거리 연결부(보스, #353). 수치는 장난감 병정(멈추는 거리 6m, 사거리 15m, 시작 12m, 포기 18m)이고
    /// 거점 피해는 플레이어 피해와 구분되게 7로 둔다. 거점 앞면은 보스에서 +Z로 gateDistance만큼 떨어져 있다.
    /// </summary>
    public class RangedHarasserDriverGateFocusTests
    {
        private const int GateDamage = 7;
        private const int PlayerDamage = 45;

        // 열린 씬의 지오메트리와 NavMesh에 닿지 않는 곳.
        private static readonly Vector3 Origin = new Vector3(-20000f, 0f, 20000f);
        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;
        private Gate gate;
        private EnemyContext context;
        private RangedHarasserDriver driver;
        private Unit boss;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            gate = new Gate(Team.Player, 1000);
            context = CreateObject("Enemy Context").AddComponent<EnemyContext>();
            context.SetRegistry(registry);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in created)
            {
                if (gameObject != null)
                {
                    if (gameObject.TryGetComponent<UnitLink>(out var link))
                    {
                        link.Unbind();
                    }

                    Object.DestroyImmediate(gameObject);
                }
            }

            created.Clear();
        }

        private GameObject CreateObject(string name)
        {
            var gameObject = new GameObject(name);
            created.Add(gameObject);
            return gameObject;
        }

        private GameObject Box(string name, Vector3 offset, Vector3 size)
        {
            var box = CreateObject(name);
            box.transform.position = Origin + offset;
            box.AddComponent<BoxCollider>().size = size;
            return box;
        }

        private void SetUpScene(float gateDistance, bool immune = true, GameObject projectile = null,
            IObjectSpawner spawner = null)
        {
            var gateObject = Box("Gate", new Vector3(0f, 1.5f, gateDistance + 0.5f), new Vector3(8f, 3f, 1f));
            var gateLink = gateObject.AddComponent<GateLink>();
            gateLink.Bind(gate);
            context.SetGate(gateLink, gateObject.GetComponent<BoxCollider>());

            var bossObject = CreateObject("Boss");
            bossObject.transform.position = Origin;
            bossObject.AddComponent<EnemyAttackFeedback>();
            driver = bossObject.AddComponent<RangedHarasserDriver>();
            driver.Initialize(context, new AttackDefinition(PlayerDamage, 1.2f, 15f, 6, 2.5f),
                new RangedHarasserSettings(6f, 0f, 0.8f, 1f, 0f, 0f, stopsToAttack: false, singleTarget: projectile != null),
                projectile, spawner, new GateFocusSettings(12f, 18f, 5f, GateDamage));
            boss = registry.Create(new UnitDefinition(6000, false, false, 0f, RevivePointRule.DownedPosition, 1f,
                immuneToStun: immune, immuneToPush: immune), Team.Enemy, Origin.ToNumerics());
            driver.GetComponent<UnitLink>().Bind(boss);
            Physics.SyncTransforms();
        }

        private Unit Player(Vector3 offset)
        {
            return registry.Create(new UnitDefinition(1000, false, false, 0f, RevivePointRule.DownedPosition, 1f),
                Team.Player, (Origin + offset).ToNumerics());
        }

        private int GateTaken => gate.MaxDurability - gate.CurrentDurability;
        private static int Taken(Unit unit) => unit.MaxHealth - unit.CurrentHealth;

        [Test]
        public void WithoutPlayers_WalksToGate_ThenStopsAndDamagesIt()
        {
            SetUpScene(30f);
            driver.Step(0.1f);
            Assert.That(driver.LastIntent.Direction.Z, Is.GreaterThan(0.9f));
            Assert.That(GateTaken, Is.Zero);

            driver.transform.position = Origin + Vector3.forward * 25f;
            boss.Position = driver.transform.position.ToNumerics();
            Physics.SyncTransforms();
            driver.Step(0.1f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(GateTaken, Is.EqualTo(GateDamage));
        }

        [Test]
        public void NearbyPlayer_IsAttackedInsteadOfGate_AndGateAgainAfterItLeaves()
        {
            SetUpScene(5f);
            var player = Player(Vector3.back * 10f);
            driver.Step(0.1f);
            Assert.That(Taken(player), Is.EqualTo(PlayerDamage));
            Assert.That(GateTaken, Is.Zero);
            Assert.That(driver.LastIntent.Direction.Z, Is.LessThan(-0.9f));

            player.Position = (Origin + Vector3.back * 30f).ToNumerics();
            driver.Step(1.3f);

            Assert.That(Taken(player), Is.EqualTo(PlayerDamage));
            Assert.That(GateTaken, Is.EqualTo(GateDamage));
        }

        [Test]
        public void DistantPlayer_IsIgnored()
        {
            SetUpScene(5f);
            var player = Player(Vector3.back * 14f);

            driver.Step(0.1f);

            Assert.That(Taken(player), Is.Zero);
            Assert.That(GateTaken, Is.EqualTo(GateDamage));
        }

        [Test]
        public void SwitchingTargets_DoesNotSkipFireInterval()
        {
            SetUpScene(5f);
            driver.Step(0.1f);
            var player = Player(Vector3.back * 5f);

            driver.Step(0.1f);

            Assert.That(Taken(player), Is.Zero);
            driver.Step(1.2f);
            Assert.That(Taken(player), Is.EqualTo(PlayerDamage));
        }

        [Test]
        public void WallBeforeGate_KeepsApproachingWithoutDamage()
        {
            SetUpScene(5f);
            Box("Wall", new Vector3(0f, 1.5f, 3f), new Vector3(40f, 20f, 0.2f));
            Physics.SyncTransforms();

            driver.Step(0.5f);

            Assert.That(GateTaken, Is.Zero);
            Assert.That(driver.LastIntent.Direction.Z, Is.GreaterThan(0.9f));
        }

        [Test]
        public void PlayerBehindWall_IsNotChased()
        {
            SetUpScene(5f);
            var player = Player(Vector3.back * 5f);
            Box("Wall", new Vector3(0f, 1.5f, -3f), new Vector3(40f, 20f, 0.2f));
            Physics.SyncTransforms();

            driver.Step(0.1f);

            Assert.That(Taken(player), Is.Zero);
            Assert.That(GateTaken, Is.EqualTo(GateDamage));
        }

        [Test]
        public void Stun_StopsBoss_AndForgetsPlayerBeyondStartDistance()
        {
            SetUpScene(5f, immune: false);
            var player = Player(Vector3.back * 10f);
            driver.Step(0.1f);
            player.Position = (Origin + Vector3.back * 15f).ToNumerics();
            Assert.That(boss.Stun(2f), Is.True);

            driver.Step(0.5f);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(GateTaken, Is.Zero);

            registry.Tick(2.5f);
            Assert.That(boss.IsStunned, Is.False);
            driver.Step(1.3f);

            Assert.That(Taken(player), Is.EqualTo(PlayerDamage), "풀린 뒤에는 시작 거리 밖의 플레이어를 이어서 쫓지 않는다");
            Assert.That(GateTaken, Is.EqualTo(GateDamage));
        }

        [Test]
        public void DestroyedGate_FallsBackToPlayers()
        {
            SetUpScene(5f);
            gate.TakeDamage(new DamageInfo(1000, DamageKind.NormalAttack, null));
            var player = Player(Vector3.back * 14f);

            driver.Step(0.1f);

            Assert.That(Taken(player), Is.EqualTo(PlayerDamage));
        }

        [Test]
        public void ShotAtGate_IsReportedToTheGateSurface()
        {
            SetUpScene(5f);
            var reports = new List<EnemyAttackView>();
            driver.GetComponent<EnemyAttackFeedback>().Reported += (_, attack) => reports.Add(attack);

            driver.Step(0.1f);

            Assert.That(reports, Has.Count.EqualTo(1));
            Assert.That(reports[0].To.z - Origin.z, Is.EqualTo(5f).Within(0.02f));
        }

        [Test]
        public void Bulb_ThrownAtGate_DamagesGateOnLanding()
        {
            var prefab = CreateObject("Bulb");
            prefab.AddComponent<EnemyProjectile>();
            var spawner = new SceneSpawner(created);
            SetUpScene(5f, projectile: prefab, spawner: spawner);

            driver.Step(0.1f);
            Assert.That(GateTaken, Is.Zero);
            spawner.Last.GetComponent<EnemyProjectile>().Step(0.9f);

            Assert.That(GateTaken, Is.EqualTo(GateDamage));
        }

        private sealed class SceneSpawner : IObjectSpawner
        {
            private readonly List<GameObject> created;
            public GameObject Last { get; private set; }

            public SceneSpawner(List<GameObject> created)
            {
                this.created = created;
            }

            public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
            {
                Last = Object.Instantiate(prefab, position, rotation);
                created.Add(Last);
                return Last;
            }

            public void Despawn(GameObject instance)
            {
            }
        }
    }
}
