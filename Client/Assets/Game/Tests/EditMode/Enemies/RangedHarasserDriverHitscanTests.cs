using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace Game.Enemies.Tests
{
    /// <summary>
    /// 투척물 없이 초기화한 원거리 연결부(즉시 명중, 보스의 총, #198)와 멈추는 거리에서 서기(StopsToAttack이 false).
    /// 수치는 장난감 병정(멈추는 거리 6m, 5m 안 45 → 15m에서 15, 6발 / 2.5초, 1.2초 간격).
    /// </summary>
    public class RangedHarasserDriverHitscanTests
    {
        // 열린 씬의 지오메트리와 NavMesh에 닿지 않는 곳.
        private static readonly Vector3 Origin = new Vector3(100000f, 0f, 100000f);
        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;
        private EnemyContext context;
        private RangedHarasserDriver driver;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            context = CreateObject("Enemy Context").AddComponent<EnemyContext>();
            context.SetRegistry(registry);
            var boss = CreateObject("Toy Soldier");
            boss.transform.position = Origin;
            boss.AddComponent<EnemyAttackFeedback>();
            driver = boss.AddComponent<RangedHarasserDriver>();
            var attack = new AttackDefinition(45, 1.2f, 15f, 6, 2.5f, falloff: new DamageFalloff(5f, 15f, 15f / 45f));
            driver.Initialize(context, attack,
                new RangedHarasserSettings(6f, 0f, 0.8f, 1f, 0f, 0f, stopsToAttack: false), null, null);
            var unit = registry.Create(new UnitDefinition(6000, false, false, 0f, RevivePointRule.DownedPosition, 1f,
                immuneToStun: true, immuneToPush: true), Team.Enemy, Origin.ToNumerics());
            driver.GetComponent<UnitLink>().Bind(unit);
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

        private Unit Player(Vector3 offset, int health = 1000)
        {
            return registry.Create(new UnitDefinition(health, false, false, 0f, RevivePointRule.DownedPosition, 1f),
                Team.Player, (Origin + offset).ToNumerics());
        }

        [Test]
        public void Step_InsideStopDistance_HoldsStillFacingTargetAndHitsImmediately()
        {
            var player = Player(Vector3.right * 5f);

            // 돌아서는 속도(540도/초)로 90도를 다 돌 만큼 흘린다.
            driver.Step(0.5f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(Vector3.Angle(driver.transform.forward, Vector3.right), Is.LessThan(1f));
            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(45));
        }

        [Test]
        public void Shot_IsReported_FromTheBossToWhereItStops()
        {
            var reports = new List<EnemyAttackView>();
            driver.GetComponent<EnemyAttackFeedback>().Reported += (_, attack) => reports.Add(attack);
            var player = Player(Vector3.right * 5f);

            driver.Step(0.1f);

            Assert.That(reports, Has.Count.EqualTo(1));
            Assert.That(reports[0].Kind, Is.EqualTo(EnemyAttackKind.Shot));
            Assert.That(Vector3.Distance(reports[0].To, LineOfSight.BodyCenter(player)), Is.LessThan(0.01f));
        }

        [Test]
        public void Step_DamageFallsOffWithHorizontalDistance()
        {
            // 멈추는 거리 밖이라 다가가면서도 사거리 안이면 쏜다. 높이 차는 거리에 넣지 않는다.
            var player = Player(new Vector3(0f, 3f, 10f));

            driver.Step(0.1f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));
            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(30));
        }

        [Test]
        public void Step_BeyondRange_ApproachesWithoutFiring()
        {
            var player = Player(Vector3.forward * 20f);

            driver.Step(0.1f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.UnitZ));
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
        }

        [Test]
        public void Step_SeveralPlayers_ShootsTheNearestOnly()
        {
            var far = Player(Vector3.left * 12f);
            var near = Player(Vector3.right * 4f);

            driver.Step(0.1f);

            Assert.That(near.MaxHealth - near.CurrentHealth, Is.EqualTo(45));
            Assert.That(far.CurrentHealth, Is.EqualTo(far.MaxHealth));
        }

        [Test]
        public void Step_NoPlayers_DoesNothingEvenWithOtherEnemiesAround()
        {
            // 공격 대상은 플레이어뿐이다. 거점(context의 Gate)은 노리지 않고, 플레이어가 없으면 서 있는다.
            var ally = registry.Create(new UnitDefinition(100, false, false, 0f, RevivePointRule.DownedPosition, 1f),
                Team.Enemy, (Origin + Vector3.right * 3f).ToNumerics());

            driver.Step(0.1f);
            driver.Step(2f);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(ally.CurrentHealth, Is.EqualTo(ally.MaxHealth));
        }

        [Test]
        public void Step_SixShotsThenReloadBeforeTheSeventh()
        {
            var player = Player(Vector3.right * 5f, 10000);
            for (var i = 0; i < 6; i++)
            {
                driver.Step(i == 0 ? 0.1f : 1.2f);
            }

            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(6 * 45));

            // 여섯 번째 발로 탄창이 비는 순간 재장전(2.5초)이 시작된다. 간격(1.2초)은 지났지만 재장전 중이다.
            driver.Step(1.2f);
            driver.Step(1.2f);
            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(6 * 45));

            // 여섯 번째 발에서 2.6초: 재장전(2.5초)이 끝나 바로 쏜다(재장전이 빈 탄창으로 쏘려 할 때 시작했다면 3.7초).
            driver.Step(0.2f);
            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(7 * 45));
        }

        // ---- 상자는 엄폐물: 즉시 명중은 길 위에서 처음 만나는 플레이어나 상자를 맞힌다 ----

        [Test]
        public void Step_CrateBetween_CrateTakesTheShotsUntilBroken_ThenPlayer()
        {
            var player = BoundPlayer(Vector3.right * 5f);
            var crate = CreateCrate(Vector3.right * 2.5f);
            Physics.SyncTransforms();

            // 상자는 시야를 가리지 않으므로 상자 뒤의 플레이어에게 쏜다. 거리 배율은 대상까지의 거리(5m)로 본다.
            driver.Step(0.1f);
            Assert.That(crate.Destructible.CurrentHealth, Is.EqualTo(crate.Destructible.MaxHealth - 45));
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));

            // 두 번째 발에 체력 50의 상자가 부서지고(콜라이더가 꺼진다) 세 번째 발은 플레이어가 맞는다.
            driver.Step(1.2f);
            Assert.That(crate.Destructible.IsBroken, Is.True);
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));

            driver.Step(1.2f);
            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(45));
        }

        [Test]
        public void Step_NothingBetween_PlayerTakesTheShot_AndCrateBehindIsUntouched()
        {
            var player = BoundPlayer(Vector3.right * 5f);
            var behind = CreateCrate(Vector3.right * 5f + Vector3.right * 1.5f);
            Physics.SyncTransforms();

            driver.Step(0.1f);

            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(45));
            Assert.That(behind.Destructible.CurrentHealth, Is.EqualTo(behind.Destructible.MaxHealth));
        }

        [Test]
        public void Step_EnemyUnitBetween_DoesNotAbsorbTheShot()
        {
            var player = BoundPlayer(Vector3.right * 5f);
            var ally = registry.Create(new UnitDefinition(100, false, false, 0f, RevivePointRule.DownedPosition, 1f),
                Team.Enemy, (Origin + Vector3.right * 2.5f).ToNumerics());
            Bind(ally, Vector3.right * 2.5f);
            Physics.SyncTransforms();

            driver.Step(0.1f);

            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(45));
            Assert.That(ally.CurrentHealth, Is.EqualTo(ally.MaxHealth));
        }

        [Test]
        public void Step_GateBetween_IsNeverDamaged_PlayerTakesTheShot()
        {
            var player = BoundPlayer(Vector3.right * 5f);
            var gateObject = CreateObject("Gate");
            gateObject.transform.position = Origin + Vector3.right * 2.5f;
            gateObject.AddComponent<BoxCollider>();
            var gate = new Gate(Team.Player, 5000);
            gateObject.AddComponent<GateLink>().Bind(gate);
            Physics.SyncTransforms();

            driver.Step(0.1f);

            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(45));
            Assert.That(gate.CurrentDurability, Is.EqualTo(gate.MaxDurability));
        }

        [Test]
        public void Step_HitNow_DownsAlongTheShotDirection()
        {
            // 쓰러지는 방향 표시(#267): 쏜 방향(던지는 손 높이에서 몸 중심으로)의 수평 성분이 오른쪽이다.
            var player = Player(Vector3.right * 5f, 45);

            driver.Step(0.5f);

            Assert.That(player.State, Is.EqualTo(UnitLifeState.Downed));
            var direction = player.DownedDirection.ToUnity();
            Assert.That(direction.x, Is.GreaterThan(0.9f));
            Assert.That(Mathf.Abs(direction.z), Is.LessThan(1e-3f));
        }

        // 콜라이더(1m 상자)가 있는 플레이어. 몸 중심은 발에서 GroundLift 위다(컨트롤러 없음).
        private Unit BoundPlayer(Vector3 offset)
        {
            var player = Player(offset);
            Bind(player, offset);
            return player;
        }

        private void Bind(Unit unit, Vector3 offset)
        {
            var gameObject = CreateObject("Unit");
            gameObject.transform.position = Origin + offset;
            gameObject.AddComponent<BoxCollider>();
            gameObject.AddComponent<UnitLink>().Bind(unit);
        }

        private DestructibleLink CreateCrate(Vector3 offset)
        {
            var crate = CreateObject("Crate");
            crate.transform.position = Origin + offset;
            crate.AddComponent<BoxCollider>();
            var link = crate.AddComponent<DestructibleLink>();
            link.ResetNew();
            return link;
        }

        private GameObject CreateObject(string name)
        {
            var gameObject = new GameObject(name);
            created.Add(gameObject);
            return gameObject;
        }
    }
}
