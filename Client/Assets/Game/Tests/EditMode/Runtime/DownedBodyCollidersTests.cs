using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.Runtime.Tests
{
    /// <summary>쓰러진 적의 몸을 판정에서 빼는 규칙(UnitLink + DownedBodyColliders)과 꺼진 컨트롤러에서의 UnitMotorDriver.</summary>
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
        public void Unbind_Restores()
        {
            var link = CreateBody("Enemy", out var controller);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Down(unit);

            link.Unbind();

            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void UnitRemovedWhileDowned_Restores()
        {
            var link = CreateBody("Enemy", out var controller);
            var unit = CreateUnit(Team.Enemy);
            link.Bind(unit);
            Down(unit);

            unit.Remove();

            Assert.That(link.Unit, Is.Null);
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
        public void DownedPlayer_KeepsColliders()
        {
            var link = CreateBody("Player", out var controller);
            var childCollider = AddChild(link, "Arm").AddComponent<BoxCollider>();
            var unit = CreateUnit(Team.Player);
            link.Bind(unit);

            Down(unit);

            Assert.That(controller.enabled, Is.True);
            Assert.That(childCollider.enabled, Is.True);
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

        private static GameObject AddChild(UnitLink link, string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(link.transform, false);
            return child;
        }

        private Unit CreateUnit(Team team)
        {
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            return registry.Create(definition, team, System.Numerics.Vector3.Zero);
        }
    }
}
