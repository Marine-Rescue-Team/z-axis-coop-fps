using System.Collections.Generic;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // EditMode에서는 Awake·Update·LateUpdate가 불리지 않는다. Initialize, kit.Tick, UpdatePersistent를 직접 부른다.
    public class EmberKitFeedbackTests
    {
        private const float HornCallRadius = 6f;

        private FeedbackTestObjects objects;
        private UnitRegistry registry;
        private EmberKitDriver driver;
        private EmberKitFeedback feedback;
        private UnitMotorDriver motor;
        private Transform screen;
        private Transform weaponModel;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();

            var player = objects.NewGameObject("Player");
            player.transform.position = new Vector3(2f, 0f, 3f);
            driver = player.AddComponent<EmberKitDriver>();
            motor = player.AddComponent<UnitMotorDriver>();
            feedback = player.AddComponent<EmberKitFeedback>();
            screen = new GameObject("Camera").transform;
            screen.SetParent(player.transform, false);
            screen.localPosition = new Vector3(0f, 1.6f, 0f);
            weaponModel = new GameObject("WeaponModel").transform;
            weaponModel.SetParent(screen, false);
            FeedbackTestObjects.Set(feedback, "screenAnchor", screen);
            FeedbackTestObjects.Set(feedback, "weaponAnchor", weaponModel);
            feedback.Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void Charge_ShowsScreenAndBody_WhileCharging()
        {
            var screenPrefab = objects.NewPrefab("ChargeScreen");
            var bodyPrefab = objects.NewPrefab("ChargeBody");
            FeedbackTestObjects.Set(feedback, "chargeScreenPrefab", screenPrefab);
            FeedbackTestObjects.Set(feedback, "chargeBodyPrefab", bodyPrefab);
            var kit = BindNewKit();

            Assert.That(kit.TryCharge(System.Numerics.Vector3.UnitZ), Is.True);
            feedback.UpdatePersistent();

            var screenInstance = feedback.ChargeScreenInstance;
            var bodyInstance = feedback.ChargeBodyInstance;
            Assert.That(screenInstance, Is.Not.Null);
            Assert.That(screenInstance.transform.parent, Is.SameAs(screen));
            Assert.That(bodyInstance, Is.Not.Null);
            Assert.That(bodyInstance.transform.parent, Is.SameAs(driver.transform));

            kit.Tick(10f);
            feedback.UpdatePersistent();

            Assert.That(screenInstance == null, Is.True);
            Assert.That(bodyInstance == null, Is.True);
        }

        [Test]
        public void ChargeBody_GetsItsOwnZoomVisibility_FromTheSwitch()
        {
            var bodyPrefab = objects.NewPrefab("ChargeBody");
            FeedbackTestObjects.Set(feedback, "chargeBodyPrefab", bodyPrefab);
            var kit = BindNewKit();
            kit.TryCharge(System.Numerics.Vector3.UnitZ);
            feedback.UpdatePersistent();
            var visibility = feedback.ChargeBodyInstance.GetComponent<OwnZoomVisibility>();
            Assert.That(visibility, Is.Not.Null);
            Assert.That(visibility.showWhenBodyVisible, Is.True, "shown to me once my body is in view, by default");
            Assert.That(bodyPrefab.GetComponent<OwnZoomVisibility>(), Is.Null, "the prefab itself is not changed");
            kit.Tick(10f);
            feedback.UpdatePersistent();

            var serialized = new UnityEditor.SerializedObject(feedback);
            serialized.FindProperty("chargeBodyShownInOwnThirdPerson").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            kit.Hero.Abilities.Get(AbilitySlot.Skill1).ResetCooldown();
            Assert.That(kit.TryCharge(System.Numerics.Vector3.UnitZ), Is.True);
            feedback.UpdatePersistent();
            Assert.That(feedback.ChargeBodyInstance.GetComponent<OwnZoomVisibility>().showWhenBodyVisible, Is.False);
        }

        [Test]
        public void ChargePushed_SpawnsPushedOnTargetObject()
        {
            var prefab = objects.NewPrefab("Pushed");
            FeedbackTestObjects.Set(feedback, "pushedPrefab", prefab);
            var kit = BindNewKit();
            var enemyObject = objects.NewGameObject("Enemy");
            enemyObject.transform.position = new Vector3(0.5f, 0f, 0f);
            var enemyLink = enemyObject.AddComponent<UnitLink>();
            enemyLink.Bind(registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy, default));

            // 닿은 적은 돌진 동안 끌려가고, 끝난 뒤 밀릴 때(ChargePushed, #127) 띄운다.
            kit.TryCharge(System.Numerics.Vector3.UnitZ);
            kit.Tick(0.01f);
            Assert.That(FeedbackTestObjects.SingleInstanceOf(prefab), Is.Null);
            kit.Tick(10f);
            kit.FinishCarry();

            var instance = FeedbackTestObjects.SingleInstanceOf(prefab);
            Assert.That(instance, Is.Not.Null);
            Assert.That(instance.transform.parent, Is.SameAs(enemyObject.transform));
        }

        [Test]
        public void HornCall_AreaFixedInWorldWithRadius_AndBuffOnScreen()
        {
            var areaPrefab = objects.NewPrefab("HornArea");
            areaPrefab.AddComponent<FeedbackRadiusScale>();
            var buffPrefab = objects.NewPrefab("HornBuff");
            FeedbackTestObjects.Set(feedback, "hornCallAreaPrefab", areaPrefab);
            FeedbackTestObjects.Set(feedback, "hornCallBuffPrefab", buffPrefab);
            var kit = BindNewKit();

            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            feedback.UpdatePersistent();

            var area = feedback.HornCallAreaInstance;
            Assert.That(area, Is.Not.Null);
            Assert.That(area.transform.parent, Is.Null, "범위는 쓴 자리에 월드로 고정한다");
            Assert.That(Vector3.Distance(area.transform.position, new Vector3(2f, 0f, 3f)), Is.LessThan(1e-4f));
            Assert.That(area.transform.localScale.x, Is.EqualTo(HornCallRadius * 2f).Within(1e-4f));
            Assert.That(area.transform.localScale.z, Is.EqualTo(HornCallRadius * 2f).Within(1e-4f));
            var buff = feedback.HornCallBuffInstance;
            Assert.That(buff, Is.Not.Null);
            Assert.That(buff.transform.parent, Is.SameAs(screen));

            kit.Tick(10f);
            feedback.UpdatePersistent();

            Assert.That(area == null, Is.True);
            Assert.That(buff == null, Is.True);
        }

        [Test]
        public void Frenzy_ShowsOnWeaponWhileActive()
        {
            var prefab = objects.NewPrefab("Frenzy");
            FeedbackTestObjects.Set(feedback, "frenzyPrefab", prefab);
            var kit = BindNewKit();
            FillGauge(kit);

            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate), Is.True);
            feedback.UpdatePersistent();

            var frenzy = feedback.FrenzyInstance;
            Assert.That(frenzy, Is.Not.Null);
            Assert.That(frenzy.transform.parent, Is.SameAs(weaponModel));

            kit.Tick(10f);
            feedback.UpdatePersistent();

            Assert.That(frenzy == null, Is.True);
        }

        [Test]
        public void KitChanged_DestroysEverything_AndFollowsNewKit()
        {
            var screenPrefab = objects.NewPrefab("ChargeScreen");
            var areaPrefab = objects.NewPrefab("HornArea");
            FeedbackTestObjects.Set(feedback, "chargeScreenPrefab", screenPrefab);
            FeedbackTestObjects.Set(feedback, "hornCallAreaPrefab", areaPrefab);
            var oldKit = BindNewKit();
            oldKit.Hero.Abilities.TryUse(AbilitySlot.Skill2);
            feedback.UpdatePersistent();
            Assert.That(feedback.InstanceCount, Is.EqualTo(1));

            var newKit = BindNewKit();

            Assert.That(feedback.InstanceCount, Is.Zero);
            Assert.That(FeedbackTestObjects.InstancesOf(areaPrefab), Is.Empty);
            feedback.UpdatePersistent();
            Assert.That(feedback.HornCallAreaInstance, Is.Null, "이전 판 Kit의 호령은 보이지 않는다");

            newKit.TryCharge(System.Numerics.Vector3.UnitZ);
            feedback.UpdatePersistent();
            Assert.That(feedback.ChargeScreenInstance, Is.Not.Null);

            driver.Unbind();
            Assert.That(feedback.InstanceCount, Is.Zero);
        }

        [Test]
        public void NullPrefabs_AllStates_SpawnNothing()
        {
            var kit = BindNewKit();
            var enemyObject = objects.NewGameObject("Enemy");
            enemyObject.AddComponent<UnitLink>().Bind(registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy,
                default));
            FillGauge(kit);

            Assert.DoesNotThrow(() =>
            {
                kit.TryCharge(System.Numerics.Vector3.UnitZ);
                kit.Tick(0.01f);
                feedback.UpdatePersistent();
                kit.Tick(10f);
                kit.Hero.Abilities.TryUse(AbilitySlot.Skill2);
                kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate);
                feedback.UpdatePersistent();
                BindNewKit();
            });
            Assert.That(feedback.InstanceCount, Is.Zero);
        }

        [Test]
        public void SwapFrenzySlot_NewPrefabAppearsNextTime()
        {
            var first = objects.NewPrefab("First");
            var second = objects.NewPrefab("Second");
            FeedbackTestObjects.Set(feedback, "frenzyPrefab", first);
            var kit = BindNewKit();
            FillGauge(kit);
            kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate);
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(first), Has.Count.EqualTo(1));

            FeedbackTestObjects.Set(feedback, "frenzyPrefab", second);
            kit = BindNewKit();
            FillGauge(kit);
            kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate);
            feedback.UpdatePersistent();

            Assert.That(FeedbackTestObjects.InstancesOf(first), Is.Empty);
            Assert.That(FeedbackTestObjects.InstancesOf(second), Has.Count.EqualTo(1));
        }

        private EmberKit BindNewKit()
        {
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var heroes = new List<Hero>();
            var kit = new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), KitDefinition(),
                () => heroes);
            driver.Bind(kit, motor);
            return kit;
        }

        private static void FillGauge(EmberKit kit)
        {
            var gauge = kit.Hero.Gauge;
            gauge.Charge(new DamageInfo(gauge.Max, DamageKind.NormalAttack, kit.Hero.Unit));
        }

        private static EmberKitDefinition KitDefinition()
        {
            return new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, 0.5f), 10f, 1f, 2f, 0.2f, 0,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                new AbilityDefinition(10f, 4f), 1.3f, 1.3f, HornCallRadius);
        }
    }
}
