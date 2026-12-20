using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.Runtime.Tests
{
    /// <summary>쓰러진 적·플레이어와 제거된 적의 몸을 판정에서 빼는 규칙(UnitLink + DownedBodyColliders)과 꺼진 컨트롤러에서의 UnitMotorDriver.</summary>
    public class DownedBodyCollidersTests
    {
        private FeedbackTestObjects objects;
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void EnemyDowned_BodyAndChildCollidersOff_TriggersAndRenderersUntouched()
        {
            var link = CreateBody("Enemy", out var controller);
            var child = AddChild(link, "Arm");
            var childCollider = child.AddComponent<BoxCollider>();
            var trigger = AddChild(link, "Sense").AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            var renderer = AddChild(link, "Look").AddComponent<MeshRenderer>();
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);

            Assert.That(controller.enabled, Is.True);
            Down(unit);

            Assert.That(controller.enabled, Is.False);
            Assert.That(childCollider.enabled, Is.False);
            Assert.That(trigger.enabled, Is.True);
            Assert.That(renderer.enabled, Is.True);
        }

        [Test]
        public void Revived_RestoresOnlyWhatWasTurnedOff_AndMovesToRevivePoint()
        {
            var link = CreateBody("Enemy", out var controller);
            var motor = link.gameObject.AddComponent<UnitMotorDriver>();
            var offBefore = AddChild(link, "Off").AddComponent<BoxCollider>();
            offBefore.enabled = false;
            var childCollider = AddChild(link, "Arm").AddComponent<BoxCollider>();
            link.transform.position = new Vector3(5f, 0f, 5f);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Down(unit);

            Assert.That(unit.Revive(new System.Numerics.Vector3(-6f, 0f, -8f), unit.MaxHealth), Is.True);

            Assert.That(link.transform.position, Is.EqualTo(new Vector3(-6f, 0f, -8f)));
            Assert.That(controller.enabled, Is.True);
            Assert.That(childCollider.enabled, Is.True);
            Assert.That(offBefore.enabled, Is.False);
            Assert.That(motor.Velocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void DownedAgainAfterRevive_TurnsOffAgain()
        {
            var link = CreateBody("Enemy", out var controller);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Down(unit);
            unit.Revive(System.Numerics.Vector3.Zero, unit.MaxHealth);
            Assert.That(controller.enabled, Is.True);

            // 부활 직후 무적이 있어도 이 정의는 0초라 바로 다시 쓰러진다.
            Down(unit);

            Assert.That(controller.enabled, Is.False);
        }

        [Test]
        public void Unbind_DownedEnemy_Restores()
        {
            var link = CreateBody("Enemy", out var controller);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Down(unit);

            link.Unbind();

            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void Unbind_AliveEnemy_KeepsColliders()
        {
            var link = CreateBody("Enemy", out var controller);
            var childCollider = AddChild(link, "Arm").AddComponent<BoxCollider>();
            link.Bind(CreateUnit(Team.Enemy));

            link.Unbind();

            Assert.That(controller.enabled, Is.True);
            Assert.That(childCollider.enabled, Is.True);
        }

        [Test]
        public void EnemyRemovedAfterDowned_StaysOff()
        {
            var link = CreateBody("Enemy", out var controller);
            var childCollider = AddChild(link, "Arm").AddComponent<BoxCollider>();
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Down(unit);

            unit.Remove();

            Assert.That(link.Unit, Is.Null);
            Assert.That(controller.enabled, Is.False);
            Assert.That(childCollider.enabled, Is.False);
        }

        [Test]
        public void EnemyRemovedOnDowned_ByDefinition_StaysOff()
        {
            var link = CreateBody("Enemy", out var controller);
            var unit = CreateUnit(Team.Enemy, removeOnDowned: true);
            link.Bind(unit);

            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));

            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.Unit, Is.Null);
            Assert.That(controller.enabled, Is.False);
        }

        [Test]
        public void EnemyRemovedWhileAlive_TurnsOff_TriggersUntouched()
        {
            var link = CreateBody("Enemy", out var controller);
            var trigger = AddChild(link, "Sense").AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);

            unit.Remove();

            Assert.That(link.Unit, Is.Null);
            Assert.That(controller.enabled, Is.False);
            Assert.That(trigger.enabled, Is.True);
        }

        [Test]
        public void PlayerRemoved_KeepsColliders()
        {
            var link = CreateBody("Player", out var controller);
            var unit = CreateUnit(Team.Player);
            link.Bind(unit);
            Down(unit);

            unit.Remove();

            Assert.That(link.Unit, Is.Null);
            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void RemovedEnemy_DestroyAfterwards_NoError()
        {
            var link = CreateBody("Enemy", out _);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            unit.Remove();

            Object.DestroyImmediate(link.gameObject);

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void RebindAfterRemoval_AliveUnitRestores_DownedUnitTurnsOff()
        {
            var link = CreateBody("Enemy", out var controller);
            var offBefore = AddChild(link, "Off").AddComponent<BoxCollider>();
            offBefore.enabled = false;
            var first = CreateUnit(Team.Enemy);
            link.Bind(first);
            Down(first);
            first.Remove();
            Assert.That(controller.enabled, Is.False);

            var second = CreateUnit(Team.Enemy);
            link.Bind(second);
            Assert.That(controller.enabled, Is.True);
            Assert.That(offBefore.enabled, Is.False);

            Down(second);
            Assert.That(controller.enabled, Is.False);

            // 이미 쓰러진 유닛을 제거된 몸에 바로 연결해도 뺀 채로 둔다.
            second.Remove();
            var third = CreateUnit(Team.Enemy);
            Down(third);
            link.Bind(third);
            Assert.That(controller.enabled, Is.False);

            third.Revive(System.Numerics.Vector3.Zero, third.MaxHealth);
            Assert.That(controller.enabled, Is.True);
            Assert.That(offBefore.enabled, Is.False);
        }

        [Test]
        public void RebindAfterRemoval_PlayerUnitRestores()
        {
            var link = CreateBody("Body", out var controller);
            var first = CreateUnit(Team.Enemy);
            link.Bind(first);
            first.Remove();
            Assert.That(controller.enabled, Is.False);

            link.Bind(CreateUnit(Team.Player));

            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void RebindToNewAliveUnit_Restores_OldUnitEventsIgnored()
        {
            var link = CreateBody("Enemy", out var controller);
            var first = CreateUnit(Team.Enemy);
            link.Bind(first);
            Down(first);

            link.Bind(CreateUnit(Team.Enemy));
            Assert.That(controller.enabled, Is.True);

            // 앞 판 유닛이 나중에 되살아나도 지금 연결에는 영향이 없다.
            first.Revive(new System.Numerics.Vector3(9f, 0f, 9f), first.MaxHealth);
            Assert.That(controller.enabled, Is.True);
            Assert.That(link.transform.position, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void UnbindInsideRegistryUnitRemoved_RemovedEnemyStaysOff()
        {
            var link = CreateBody("Enemy", out var controller);
            var childCollider = AddChild(link, "Arm").AddComponent<BoxCollider>();
            var unit = CreateUnit(Team.Enemy);
            // UnitRegistry는 Create에서 unit.Removed를 먼저 들으므로 이 Unbind가 UnitLink의 Removed 처리보다 먼저 돈다.
            registry.UnitRemoved += _ => link.Unbind();
            link.Bind(unit);

            unit.Remove();

            Assert.That(link.Unit, Is.Null);
            Assert.That(controller.enabled, Is.False);
            Assert.That(childCollider.enabled, Is.False);
        }

        [Test]
        public void StaleDownedOfReplacedUnit_DoesNotTurnOffNewUnit()
        {
            var link = CreateBody("Enemy", out var controller);
            var first = CreateUnit(Team.Enemy);
            var second = CreateUnit(Team.Enemy);
            // UnitLink보다 먼저 듣는 쪽이 쓰러진 유닛을 제거하고 같은 몸에 새 유닛을 연결한다.
            first.Downed += _ =>
            {
                first.Remove();
                link.Bind(second);
            };
            link.Bind(first);

            Down(first);

            Assert.That(link.Unit, Is.SameAs(second));
            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void StaleRevivedOfReplacedUnit_DoesNotMoveOrTurnOffNewUnit()
        {
            var link = CreateBody("Enemy", out var controller);
            link.transform.position = new Vector3(2f, 0f, 2f);
            var first = CreateUnit(Team.Enemy);
            var second = CreateUnit(Team.Enemy);
            first.Revived += _ =>
            {
                first.Remove();
                link.Bind(second);
            };
            link.Bind(first);
            Down(first);
            Assert.That(controller.enabled, Is.False);

            first.Revive(new System.Numerics.Vector3(9f, 0f, 9f), first.MaxHealth);

            Assert.That(link.Unit, Is.SameAs(second));
            Assert.That(controller.enabled, Is.True);
            Assert.That(link.transform.position, Is.EqualTo(new Vector3(2f, 0f, 2f)));
        }

        [Test]
        public void BindAlreadyDownedEnemy_TurnsOffImmediately_AndRevivedRestores()
        {
            var link = CreateBody("Enemy", out var controller);
            var unit = CreateUnit(Team.Enemy);
            Down(unit);

            link.Bind(unit);
            Assert.That(controller.enabled, Is.False);

            unit.Revive(System.Numerics.Vector3.Zero, unit.MaxHealth);
            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void DownedPlayer_BodyAndChildCollidersOff_RevivedRestores()
        {
            var link = CreateBody("Player", out var controller);
            var childCollider = AddChild(link, "Arm").AddComponent<BoxCollider>();
            var trigger = AddChild(link, "Sense").AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            var unit = CreateUnit(Team.Player);
            link.Bind(unit);

            Down(unit);

            Assert.That(controller.enabled, Is.False);
            Assert.That(childCollider.enabled, Is.False);
            Assert.That(trigger.enabled, Is.True);

            Assert.That(unit.Revive(new System.Numerics.Vector3(2f, 0f, 3f), unit.MaxHealth), Is.True);

            Assert.That(link.transform.position, Is.EqualTo(new Vector3(2f, 0f, 3f)));
            Assert.That(controller.enabled, Is.True);
            Assert.That(childCollider.enabled, Is.True);
        }

        [Test]
        public void DownedPlayerInAir_SettlesOnFloor_UnitPositionFollows_ReviveUnchanged()
        {
            Floor();
            var link = CreateBody("Player", out var controller);
            link.transform.position = new Vector3(1f, 3f, 2f);
            var unit = CreateUnit(Team.Player);
            link.Bind(unit);
            Physics.SyncTransforms();

            Down(unit);

            // 서 있는 높이: 캡슐 바닥(원점)이 바닥 + skinWidth.
            Assert.That(link.transform.position.x, Is.EqualTo(1f));
            Assert.That(link.transform.position.z, Is.EqualTo(2f));
            Assert.That(link.transform.position.y, Is.EqualTo(controller.skinWidth).Within(1e-3f));
            Assert.That(unit.Position.Y, Is.EqualTo(link.transform.position.y));
            Assert.That(controller.enabled, Is.False);

            Assert.That(unit.Revive(new System.Numerics.Vector3(-4f, 2f, 0f), unit.MaxHealth), Is.True);
            Assert.That(link.transform.position, Is.EqualTo(new Vector3(-4f, 2f, 0f)));
            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void DownedPlayerStanding_DoesNotMove()
        {
            Floor();
            var link = CreateBody("Player", out var controller);
            var standing = new Vector3(0f, controller.skinWidth, 0f);
            link.transform.position = standing;
            var unit = CreateUnit(Team.Player);
            link.Bind(unit);
            Physics.SyncTransforms();

            Down(unit);

            Assert.That(link.transform.position, Is.EqualTo(standing));
        }

        [Test]
        public void DownedPlayerInAir_PassesThroughCharacterBelow_NoFloor_StaysInPlace()
        {
            Floor();
            var below = CreateBody("Below", out _);
            below.Bind(CreateUnit(Team.Player));
            var link = CreateBody("Player", out var controller);
            link.transform.position = new Vector3(0f, 3f, 0f);
            var unit = CreateUnit(Team.Player);
            link.Bind(unit);
            Physics.SyncTransforms();

            Down(unit);

            // 밑의 캐릭터 머리 위가 아니라 바닥에 놓인다.
            Assert.That(link.transform.position.y, Is.EqualTo(controller.skinWidth).Within(1e-3f));

            // 바닥이 없는 곳(맵 밖)에서는 제자리에 둔다.
            var away = CreateBody("Away", out _);
            away.transform.position = new Vector3(500f, 3f, 0f);
            var awayUnit = CreateUnit(Team.Player);
            away.Bind(awayUnit);
            Physics.SyncTransforms();
            Down(awayUnit);
            Assert.That(away.transform.position, Is.EqualTo(new Vector3(500f, 3f, 0f)));
        }

        [Test]
        public void DownedEnemyInAir_StaysInPlace()
        {
            Floor();
            var link = CreateBody("Enemy", out _);
            link.transform.position = new Vector3(0f, 3f, 0f);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Physics.SyncTransforms();

            Down(unit);

            Assert.That(link.transform.position, Is.EqualTo(new Vector3(0f, 3f, 0f)));
        }

        [Test]
        public void AlreadyDownedPlayer_Bind_TurnsOff_UnbindRestores()
        {
            var link = CreateBody("Player", out var controller);
            var unit = CreateUnit(Team.Player);
            Down(unit);

            link.Bind(unit);
            Assert.That(controller.enabled, Is.False);

            link.Unbind();
            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void ShouldExclude_ByTeamAndState()
        {
            var alivePlayer = CreateUnit(Team.Player);
            var downedPlayer = CreateUnit(Team.Player);
            Down(downedPlayer);
            var removedAlivePlayer = CreateUnit(Team.Player);
            removedAlivePlayer.Remove();
            var aliveEnemy = CreateUnit(Team.Enemy);
            var removedAliveEnemy = CreateUnit(Team.Enemy);
            removedAliveEnemy.Remove();

            Assert.That(DownedBodyColliders.ShouldExclude(null), Is.False);
            Assert.That(DownedBodyColliders.ShouldExclude(alivePlayer), Is.False);
            Assert.That(DownedBodyColliders.ShouldExclude(downedPlayer), Is.True);
            Assert.That(DownedBodyColliders.ShouldExclude(removedAlivePlayer), Is.False);
            Assert.That(DownedBodyColliders.ShouldExclude(aliveEnemy), Is.False);
            Assert.That(DownedBodyColliders.ShouldExclude(removedAliveEnemy), Is.True);

            // 쓰러진 채 제거된 플레이어(판에서 빠짐)는 되돌린다.
            downedPlayer.Remove();
            Assert.That(DownedBodyColliders.ShouldExclude(downedPlayer), Is.False);
        }

        [Test]
        public void Raycast_PassesThroughDownedPlayer_HitsTargetBehind_UntilRevived()
        {
            var link = CreateBody("Player", out var controller);
            link.transform.position = new Vector3(0f, 0f, 3f);
            var behind = objects.NewGameObject("Behind");
            var behindCollider = behind.AddComponent<BoxCollider>();
            behind.transform.position = new Vector3(0f, 1f, 6f);
            var unit = CreateUnit(Team.Player);
            link.Bind(unit);
            Physics.SyncTransforms();
            var ray = new Ray(new Vector3(0f, 1f, 0f), Vector3.forward);

            Down(unit);
            Assert.That(Physics.Raycast(ray, out var hit, 20f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(behindCollider));
            Assert.That(Physics.CheckCapsule(new Vector3(0f, 0.5f, 3f), new Vector3(0f, 1.5f, 3f), 0.3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.False);

            unit.Revive(new System.Numerics.Vector3(0f, 0f, 3f), unit.MaxHealth);
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(ray, out hit, 20f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(controller));
        }

        [Test]
        public void DownedPlayer_MotorStep_StaysInPlace_DoesNotFall()
        {
            var link = CreateBody("Player", out _);
            link.transform.position = new Vector3(1f, 4f, 1f);
            var motor = link.gameObject.AddComponent<UnitMotorDriver>();
            motor.Initialize(MotorSettings.Default);
            var unit = CreateUnit(Team.Player);
            link.Bind(unit);
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), false));

            Down(unit);
            for (var i = 0; i < 50; i++)
            {
                motor.AddDisplacement(new Vector3(0.1f, 0f, 0f));
                motor.Step(0.02f);
            }

            // 밑에 바닥이 없어도 중력으로 내려가지 않고, 이동·밀어내기도 듣지 않는다.
            Assert.That(link.transform.position, Is.EqualTo(new Vector3(1f, 4f, 1f)));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ChildUnderAnotherUnitLink_LeftToThatLink()
        {
            var link = CreateBody("Enemy", out _);
            var rider = AddChild(link, "Rider");
            var riderCollider = rider.AddComponent<BoxCollider>();
            rider.AddComponent<UnitLink>().Bind(CreateUnit(Team.Enemy));
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);

            Down(unit);

            Assert.That(riderCollider.enabled, Is.True);
        }

        [Test]
        public void Raycast_PassesThroughDownedEnemy_HitsTargetBehind_UntilRevived()
        {
            var link = CreateBody("Enemy", out var controller);
            link.transform.position = new Vector3(0f, 0f, 3f);
            var behind = objects.NewGameObject("Behind");
            var behindCollider = behind.AddComponent<BoxCollider>();
            behind.transform.position = new Vector3(0f, 1f, 6f);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Physics.SyncTransforms();
            var ray = new Ray(new Vector3(0f, 1f, 0f), Vector3.forward);

            Assert.That(Physics.Raycast(ray, out var hit, 20f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(controller));

            Down(unit);
            Assert.That(Physics.Raycast(ray, out hit, 20f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(behindCollider));

            unit.Revive(new System.Numerics.Vector3(0f, 0f, 3f), unit.MaxHealth);
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(ray, out hit, 20f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(controller));
        }

        [Test]
        public void Raycast_PassesThroughRemovedEnemy_UntilNewUnitBound()
        {
            var link = CreateBody("Enemy", out var controller);
            link.transform.position = new Vector3(0f, 0f, 3f);
            var behind = objects.NewGameObject("Behind");
            var behindCollider = behind.AddComponent<BoxCollider>();
            behind.transform.position = new Vector3(0f, 1f, 6f);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Physics.SyncTransforms();
            var ray = new Ray(new Vector3(0f, 1f, 0f), Vector3.forward);

            unit.Remove();
            Assert.That(Physics.Raycast(ray, out var hit, 20f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(behindCollider));

            link.Bind(CreateUnit(Team.Enemy));
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(ray, out hit, 20f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(controller));
        }

        [Test]
        public void MotorStep_AfterRemoval_ControllerOff_NoWarningNoMove()
        {
            var link = CreateBody("Enemy", out var controller);
            var motor = link.gameObject.AddComponent<UnitMotorDriver>();
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), false));
            unit.Remove();
            Assert.That(controller.enabled, Is.False);

            for (var i = 0; i < 10; i++)
            {
                motor.AddDisplacement(new Vector3(0f, 0f, 0.5f));
                motor.Step(0.02f);
            }

            Assert.That(link.transform.position, Is.EqualTo(Vector3.zero));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void MotorStep_ControllerOff_NoWarningNoMove_DisplacementDiscarded()
        {
            var link = CreateBody("Enemy", out var controller);
            var motor = link.gameObject.AddComponent<UnitMotorDriver>();
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Down(unit);
            Assert.That(controller.enabled, Is.False);

            // 쓰러지는 순간 진행 중이던 밀어내기가 계속 들어온다.
            for (var i = 0; i < 10; i++)
            {
                motor.AddDisplacement(new Vector3(0f, 0f, 0.5f));
                motor.Step(0.02f);
            }

            Assert.That(link.transform.position, Is.EqualTo(Vector3.zero));
            LogAssert.NoUnexpectedReceived();

            // 되살아난 뒤에는 쌓인 바깥 이동이 없다.
            motor.AddDisplacement(new Vector3(0f, 0f, 0.5f));
            unit.Revive(System.Numerics.Vector3.Zero, unit.MaxHealth);
            Physics.SyncTransforms();
            motor.Step(0.02f);

            var moved = link.transform.position;
            Assert.That(new Vector2(moved.x, moved.z).magnitude, Is.LessThan(1e-4f));
        }

        [Test]
        public void MotorStep_DisplacementWhileOffThenEnabledWithoutRevive_IsNotApplied()
        {
            var link = CreateBody("Enemy", out var controller);
            var motor = link.gameObject.AddComponent<UnitMotorDriver>();
            motor.Initialize(MotorSettings.Default);
            controller.enabled = false;
            motor.AddDisplacement(new Vector3(0f, 0f, 2f));
            motor.Step(0.02f);

            controller.enabled = true;
            motor.Step(0.02f);

            var moved = link.transform.position;
            Assert.That(new Vector2(moved.x, moved.z).magnitude, Is.LessThan(1e-4f));
            LogAssert.NoUnexpectedReceived();
        }

        private static void Down(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
        }

        private UnitLink CreateBody(string name, out CharacterController controller)
        {
            var gameObject = objects.NewGameObject(name);
            controller = gameObject.AddComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 2f;
            controller.center = new Vector3(0f, 1f, 0f);
            return gameObject.AddComponent<UnitLink>();
        }

        // 윗면이 y=0인 바닥(40 × 40 m).
        private void Floor()
        {
            var floor = objects.NewGameObject("Floor");
            floor.AddComponent<BoxCollider>();
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
        }

        private static GameObject AddChild(UnitLink link, string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(link.transform, false);
            return child;
        }

        private Unit CreateUnit(Team team, bool removeOnDowned = false)
        {
            var definition = new UnitDefinition(100, removeOnDowned: removeOnDowned, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            return registry.Create(definition, team, System.Numerics.Vector3.Zero);
        }
    }
}
