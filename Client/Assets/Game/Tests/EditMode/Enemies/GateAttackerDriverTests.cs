using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Enemies.Tests
{
    /// <summary>
    /// 거리 측정(Collider.ClosestPoint)은 에디트 모드에서 물리 장면 동기화에 기대므로,
    /// 거점의 가장 가까운 점을 직접 넘기는 Step(dt, gatePoint)으로 검증한다.
    /// </summary>
    public class GateAttackerDriverTests
    {
        private const int AxeDamage = 15;
        private const float AxeInterval = 2f;
        private const float AxeRange = 1.5f;
        private const int GateDurability = 1000;

        // 열려 있는 씬에 NavMesh가 있어도 닿지 않을 만큼 먼 곳. 길찾기는 직선으로 떨어진다.
        private static readonly Vector3 Origin = new Vector3(100000f, 0f, 100000f);

        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;
        private Gate gate;
        private EnemyContext context;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            gate = new Gate(Team.Player, GateDurability);

            var gateObject = CreateObject("Gate");
            gateObject.transform.position = Origin + new Vector3(0f, 0f, 10f);
            var gateLink = gateObject.AddComponent<GateLink>();
            gateLink.Bind(gate);
            var gateCollider = gateObject.AddComponent<BoxCollider>();

            context = CreateObject("EnemyContext").AddComponent<EnemyContext>();
            context.SetGate(gateLink, gateCollider);
            context.SetRegistry(registry);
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

        private int GateDamageTaken => gate.MaxDurability - gate.CurrentDurability;

        private static AttackDefinition Axe()
        {
            return new AttackDefinition(AxeDamage, AxeInterval, AxeRange, magazineSize: 0, reloadTime: 0f);
        }

        // ---- 이동 의도 ----

        [Test]
        public void OutOfRange_SetsIntentTowardGate_AndDoesNotAttack()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);

            driver.Step(0.1f, Origin + new Vector3(0f, 0f, 9.5f));

            Assert.That(driver.LastIntent.Direction.X, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(driver.LastIntent.Direction.Z, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(driver.LastIntent.Jump, Is.False);
            Assert.That(GateDamageTaken, Is.Zero);
        }

        /// <summary>진입 경로(#362)가 있으면 그 점을 먼저 향하고, 지나면 거점으로 간다. 풀에 돌아가면 이전 경로를 버린다.</summary>
        [Test]
        public void Route_IsFollowedBeforeTheGate_AndDroppedOnDespawn()
        {
            var driver = CreateEnemy(Origin);
            var gatePoint = Origin + new Vector3(0f, 0f, 30f);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f), new[] { Origin + new Vector3(10f, 0f, 0f) });
            Bind(driver);

            driver.Step(0.1f, gatePoint);
            Assert.That(driver.LastIntent.Direction.X, Is.EqualTo(1f).Within(1e-5f));

            driver.transform.position = Origin + new Vector3(9f, 0f, 0f);
            driver.Step(0.1f, gatePoint);
            Assert.That(driver.LastIntent.Direction.Z, Is.GreaterThan(0.9f));

            // 남은 점이 있는 채로 풀에 돌아갔다가, 경로 없는 적으로 다시 나온다.
            driver.transform.position = Origin;
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f), new[] { Origin + new Vector3(10f, 0f, 0f) });
            driver.OnDespawned();
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            driver.Step(0.1f, gatePoint);
            Assert.That(driver.LastIntent.Direction.Z, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void OutOfRange_IgnoresHeightOfGatePoint()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);

            // 수평으로는 사거리 안이다. 높이 차는 거리에 넣지 않는다.
            driver.Step(0.1f, Origin + new Vector3(1f, 5f, 0f));

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage));
        }

        [Test]
        public void InRange_StopsAndDamagesGateAfterArrivalDelay()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(1.5f));
            Bind(driver);
            var gatePoint = Origin + new Vector3(0f, 0f, 1f);

            driver.Step(0.5f, gatePoint); // 도착
            driver.Step(0.5f, gatePoint);
            driver.Step(0.5f, gatePoint);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(GateDamageTaken, Is.Zero);

            driver.Step(0.5f, gatePoint); // 1.5초
            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage));
        }

        [Test]
        public void Attack_IsReported_AtTheGate_EvenWhenAListenerFails()
        {
            var driver = CreateEnemy(Origin);
            var feedback = driver.gameObject.AddComponent<EnemyAttackFeedback>();
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);
            var gatePoint = Origin + new Vector3(0f, 0f, 1f);
            var reports = new List<EnemyAttackView>();
            feedback.Reported += (_, attack) =>
            {
                reports.Add(attack);
                throw new System.InvalidOperationException("표시 실패");
            };
            UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("표시 실패"));

            driver.Step(0.1f, gatePoint);

            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage));
            Assert.That(reports, Has.Count.EqualTo(1));
            Assert.That(reports[0].Kind, Is.EqualTo(EnemyAttackKind.Melee));
            Assert.That(reports[0].To.z, Is.EqualTo(gatePoint.z));
        }

        [Test]
        public void Attack_RaisesAttackedEvent()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);
            var raised = 0;
            driver.Attacked += _ => raised++;

            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));

            Assert.That(raised, Is.EqualTo(1));
        }

        [Test]
        public void InRange_TurnsToFaceGate()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(1.5f));
            Bind(driver);

            // 기본 회전 속도(540도/초)로 0.5초면 90도를 넉넉히 돈다.
            driver.Step(0.5f, Origin + new Vector3(1f, 0f, 0f));

            Assert.That(Vector3.Angle(driver.transform.forward, Vector3.right), Is.LessThan(1f));
        }

        // ---- 초기화 순서와 연결 ----

        [Test]
        public void BindBeforeInitialize_Works()
        {
            var driver = CreateEnemy(Origin);
            Bind(driver);
            Assert.That(driver.Brain, Is.Null);

            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));

            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage));
        }

        [Test]
        public void InitializeBeforeBind_Works()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Assert.That(driver.Brain, Is.Null);

            var unit = Bind(driver);

            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.Brain.Owner, Is.SameAs(unit));
        }

        [Test]
        public void NotInitializedOrNotBound_HoldsStill()
        {
            var uninitialized = CreateEnemy(Origin);
            Bind(uninitialized);
            uninitialized.Step(0.5f, Origin + new Vector3(0f, 0f, 9f));
            Assert.That(uninitialized.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));

            var unbound = CreateEnemy(Origin);
            unbound.Initialize(context, Axe(), new GateAttackerSettings(0f));
            unbound.Step(0.5f, Origin + new Vector3(0f, 0f, 9f));
            Assert.That(unbound.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
        }

        [Test]
        public void UnitRemoved_DropsBrainAndHoldsStill()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            var unit = Bind(driver);
            driver.Step(0.1f, Origin + new Vector3(0f, 0f, 9f));

            unit.Remove();
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));

            Assert.That(driver.Brain, Is.Null);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(GateDamageTaken, Is.Zero);
        }

        [Test]
        public void UnitDownedButNotRemoved_HoldsStillAndDoesNotAttack()
        {
            // 쓰러진 몸이 남는 적(#145): 연결은 유지되지만 움직이거나 거점을 치지 않는다.
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            var unit = registry.Create(LingeringEnemyDefinition(), Team.Enemy, Origin.ToNumerics());
            driver.GetComponent<UnitLink>().Bind(unit);
            driver.Step(0.1f, Origin + new Vector3(0f, 0f, 9f));
            Assert.That(driver.LastIntent.Direction.Z, Is.EqualTo(1f).Within(1e-5f));
            var rotation = driver.transform.rotation;

            unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 9f));
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));

            driver.Step(0.5f, Origin + new Vector3(1f, 0f, 0f));

            Assert.That(unit.IsRemoved, Is.False);
            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(MotorIntent(driver.GetComponent<UnitMotorDriver>()).Direction,
                Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(GateDamageTaken, Is.Zero);
            Assert.That(Quaternion.Angle(driver.transform.rotation, rotation), Is.LessThan(0.01f));
        }

        [Test]
        public void RebindToNewUnit_MakesNewBrainForThatUnit()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            var first = Bind(driver);
            first.Remove();

            var second = Bind(driver);

            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.Brain.Owner, Is.SameAs(second));
        }

        [Test]
        public void GateNotBound_HoldsStillAndDoesNotThrow()
        {
            context.Gate.Unbind();
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);

            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(GateDamageTaken, Is.Zero);
        }

        [Test]
        public void Initialize_NullArguments_Throw()
        {
            var driver = CreateEnemy(Origin);

            Assert.Throws<System.ArgumentNullException>(
                () => driver.Initialize(null, Axe(), new GateAttackerSettings()));
            Assert.Throws<System.ArgumentNullException>(
                () => driver.Initialize(context, null, new GateAttackerSettings()));
            Assert.Throws<System.ArgumentNullException>(() => driver.Initialize(context, Axe(), null));
        }

        // ---- 플레이어는 대상이 아님 ----

        [Test]
        public void PlayerStandingAtGate_IsNotDamaged()
        {
            var player = registry.Create(PlayerDefinition(), Team.Player, Origin.ToNumerics());
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);

            for (var i = 0; i < 20; i++)
            {
                driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));
            }

            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
            Assert.That(GateDamageTaken, Is.GreaterThan(0));
        }

        // ---- Tick 중 연결이 바뀜 ----

        [TestCase(false)]
        [TestCase(true)]
        public void AttackedListenerUnbindsOrRemoves_StepStopsWithoutThrowing(bool removeUnit)
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            var unit = Bind(driver);
            var link = driver.GetComponent<UnitLink>();
            driver.Attacked += _ =>
            {
                if (removeUnit)
                {
                    unit.Remove();
                }
                else
                {
                    link.Unbind();
                }
            };

            Assert.DoesNotThrow(() => driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f)));

            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage));
            Assert.That(driver.Brain, Is.Null);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
        }

        [Test]
        public void AttackedListenerRebindsToNewUnit_KeepsNewBrainAndSkipsTurning()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);
            Unit second = null;
            driver.Attacked += d =>
            {
                if (second == null)
                {
                    second = Bind(d);
                }
            };

            // 거점이 오른쪽에 있어 평소라면 그쪽으로 몸을 돌린다.
            driver.Step(0.5f, Origin + new Vector3(1f, 0f, 0f));

            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.Brain.Owner, Is.SameAs(second));
            Assert.That(driver.Brain.IsInRange, Is.False);
            Assert.That(driver.transform.rotation, Is.EqualTo(Quaternion.identity));
        }

        [Test]
        public void EarlierUnboundListenerRebinds_LateUnboundDoesNotDropNewBrain()
        {
            var driver = CreateEnemy(Origin);
            var link = driver.GetComponent<UnitLink>();
            Unit second = null;
            // 드라이버보다 먼저 구독한다(드라이버는 Initialize에서 구독한다).
            link.Unbound += boundLink =>
            {
                if (second == null)
                {
                    second = Bind(driver);
                }
            };
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            var first = Bind(driver);

            first.Remove();

            Assert.That(link.Unit, Is.SameAs(second));
            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.Brain.Owner, Is.SameAs(second));
        }

        // ---- 거점 콜라이더 ----

        [TestCase(false)]
        [TestCase(true)]
        public void GateColliderOff_TreatsGateAsMissing(bool deactivateObject)
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(1.5f));
            Bind(driver);
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));
            Assert.That(driver.Brain.IsInRange, Is.True);

            if (deactivateObject)
            {
                context.GateCollider.gameObject.SetActive(false);
            }
            else
            {
                context.GateCollider.enabled = false;
            }

            for (var i = 0; i < 10; i++)
            {
                driver.Step(0.5f);
            }

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(driver.Brain.IsInRange, Is.False);
            Assert.That(driver.Brain.ArrivalDelayRemaining, Is.Zero);
            Assert.That(GateDamageTaken, Is.Zero);
        }

        // ---- 판 진행 ----

        [Test]
        public void MatchNotInProgress_HoldsStillAndDoesNotTickBrain()
        {
            var match = new Match(1000);
            context.SetMatch(match);
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);

            // 시작 전
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(driver.Brain.IsInRange, Is.False);
            Assert.That(GateDamageTaken, Is.Zero);

            // 진행 중
            match.Start();
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 9f));
            Assert.That(driver.LastIntent.Direction.Z, Is.EqualTo(1f).Within(1e-5f));

            // 끝남(거점 파괴로 패배)
            match.Base.TakeDamage(new DamageInfo(match.Base.MaxDurability, DamageKind.NormalAttack));
            Assert.That(match.State, Is.EqualTo(MatchState.Lost));
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 9f));
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));
            Assert.That(driver.Brain.IsInRange, Is.False);
            Assert.That(GateDamageTaken, Is.Zero);
        }

        [Test]
        public void NoMatchInfo_CountsAsInProgress()
        {
            Assert.That(context.Match, Is.Null);
            Assert.That(context.IsMatchInProgress, Is.True);
        }

        // ---- 풀 드나듦과 꺼짐 ----

        [Test]
        public void OnDespawned_DropsSpawnValues_SoNextBindHasNoBrainUntilInitialized()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);
            driver.Step(0.1f, Origin + new Vector3(0f, 0f, 9f));

            driver.OnDespawned();

            Assert.That(driver.Brain, Is.Null);
            Assert.That(driver.Context, Is.Null);
            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(MotorIntent(driver.GetComponent<UnitMotorDriver>()).Direction,
                Is.EqualTo(System.Numerics.Vector3.Zero));

            driver.OnSpawned();
            var next = Bind(driver);
            Assert.That(driver.Brain, Is.Null);
            driver.Step(0.5f, Origin + new Vector3(0f, 0f, 1f));
            Assert.That(GateDamageTaken, Is.Zero);

            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Assert.That(driver.Brain.Owner, Is.SameAs(next));
        }

        [Test]
        public void OnDisable_StopsMotor()
        {
            var driver = CreateEnemy(Origin);
            driver.Initialize(context, Axe(), new GateAttackerSettings(0f));
            Bind(driver);
            driver.Step(0.1f, Origin + new Vector3(0f, 0f, 9f));
            var motor = driver.GetComponent<UnitMotorDriver>();
            Assert.That(MotorIntent(motor).Direction, Is.Not.EqualTo(System.Numerics.Vector3.Zero));

            // 에디트 모드에서는 OnDisable이 불리지 않아 직접 부른다.
            typeof(GateAttackerDriver).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(driver, null);

            Assert.That(driver.LastIntent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(MotorIntent(motor).Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
        }

        // ---- 몸(풀 드나듦) ----

        [Test]
        public void EnemyBody_OnSpawned_ReenablesController()
        {
            var driver = CreateEnemy(Origin);
            var body = driver.gameObject.AddComponent<EnemyBody>();
            var motor = driver.GetComponent<UnitMotorDriver>();
            var controller = driver.GetComponent<CharacterController>();
            DirtyMotion(motor);
            controller.enabled = false;

            body.OnSpawned();

            Assert.That(controller.enabled, Is.True);
            AssertMotionReset(motor);
        }

        [Test]
        public void EnemyBody_OnDespawned_ResetsMotion()
        {
            var driver = CreateEnemy(Origin);
            var body = driver.gameObject.AddComponent<EnemyBody>();
            var motor = driver.GetComponent<UnitMotorDriver>();
            DirtyMotion(motor);

            body.OnDespawned();

            AssertMotionReset(motor);
        }

        [Test]
        public void EnemyBody_OnDespawned_DoesNotUnbind()
        {
            var driver = CreateEnemy(Origin);
            var body = driver.gameObject.AddComponent<EnemyBody>();
            var unit = Bind(driver);

            body.OnDespawned();

            Assert.That(body.Link.Unit, Is.SameAs(unit));
        }

        // UnitMotorDriver의 속도·대기 변위·의도는 Update(플레이 중)에서만 바뀌고 읽는 창구가 없어 리플렉션으로 다룬다.
        private static FieldInfo MotorField(string name)
        {
            return typeof(UnitMotorDriver).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        }

        private static MoveIntent MotorIntent(UnitMotorDriver motor)
        {
            return (MoveIntent)MotorField("intent").GetValue(motor);
        }

        private static void DirtyMotion(UnitMotorDriver motor)
        {
            MotorField("state").SetValue(motor, new MotorState(new System.Numerics.Vector3(1f, -2f, 3f), true));
            motor.AddDisplacement(new Vector3(0.5f, 0f, 0.5f));
            motor.SpeedMultiplier = 0.5f;
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), true));

            Assert.That(motor.Velocity, Is.Not.EqualTo(Vector3.zero));
            Assert.That(MotorField("pendingDisplacement").GetValue(motor), Is.Not.EqualTo(Vector3.zero));
        }

        private static void AssertMotionReset(UnitMotorDriver motor)
        {
            Assert.That(motor.Velocity, Is.EqualTo(Vector3.zero));
            Assert.That(MotorField("pendingDisplacement").GetValue(motor), Is.EqualTo(Vector3.zero));
            Assert.That(motor.SpeedMultiplier, Is.EqualTo(1f));
            var intent = MotorIntent(motor);
            Assert.That(intent.Direction, Is.EqualTo(System.Numerics.Vector3.Zero));
            Assert.That(intent.Jump, Is.False);
        }

        private GateAttackerDriver CreateEnemy(Vector3 position)
        {
            var gameObject = CreateObject("Potbelly");
            gameObject.transform.position = position;
            gameObject.AddComponent<CharacterController>();
            gameObject.AddComponent<UnitMotorDriver>();
            gameObject.AddComponent<UnitLink>();
            gameObject.AddComponent<EnemyNavigator>();
            return gameObject.AddComponent<GateAttackerDriver>();
        }

        private Unit Bind(GateAttackerDriver driver)
        {
            var unit = registry.Create(EnemyDefinition(), Team.Enemy, driver.transform.position.ToNumerics());
            driver.GetComponent<UnitLink>().Bind(unit);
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

        private static UnitDefinition LingeringEnemyDefinition()
        {
            return new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
        }

        private static UnitDefinition PlayerDefinition()
        {
            return new UnitDefinition(100, removeOnDowned: false, autoRevive: true, autoReviveDelay: 10f,
                revivePoint: RevivePointRule.TeamRevivePoint, reviveHealthRatio: 0.5f);
        }
    }
}
