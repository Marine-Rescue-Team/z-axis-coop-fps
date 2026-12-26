using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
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
        public void HornCall_AreaSpawnedOnceAtCastPosition_WithRadius_AndBuffOnScreen()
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

            // 호령이 이어지는 동안 다시 띄우지 않고, 엠버가 움직여도 범위는 쓴 자리에 남는다.
            driver.transform.position = new Vector3(8f, 0f, -4f);
            kit.Tick(1f);
            feedback.UpdatePersistent();
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(areaPrefab), Has.Count.EqualTo(1));
            Assert.That(feedback.HornCallAreaInstance, Is.SameAs(area));
            Assert.That(Vector3.Distance(area.transform.position, new Vector3(2f, 0f, 3f)), Is.LessThan(1e-4f));

            kit.Tick(10f);
            feedback.UpdatePersistent();

            Assert.That(buff == null, Is.True, "버프 표시는 호령이 끝나면 지운다");
            Assert.That(FeedbackTestObjects.InstancesOf(areaPrefab), Has.Count.EqualTo(1));
        }

        [Test]
        public void HornCall_AreaIsNotTiedToSkillDuration()
        {
            // 범위는 1회 표시다. 호령이 끝나도 지우지 않는다(사라지는 것은 프리팹의 FeedbackLifetime이 맡는다).
            var areaPrefab = objects.NewPrefab("HornArea");
            FeedbackTestObjects.Set(feedback, "hornCallAreaPrefab", areaPrefab);
            var kit = BindNewKit(KitDefinition(new AbilityDefinition(0f, 0.1f)));

            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            feedback.UpdatePersistent();
            var area = feedback.HornCallAreaInstance;
            Assert.That(area, Is.Not.Null);

            kit.Tick(0.2f);
            Assert.That(kit.Hero.Abilities.Get(AbilitySlot.Skill2).IsActive, Is.False);
            feedback.UpdatePersistent();

            Assert.That(area == null, Is.False, "호령이 끝났다고 범위를 지우지 않는다");
            Assert.That(feedback.InstanceCount, Is.EqualTo(1));
        }

        [Test]
        public void HornCall_AppliedAgainWhilePreviousEffectIsStillOn_ShowsAreaAgain()
        {
            // 효과는 건 순간부터 세서 스킬의 지속보다 시전 시간만큼 늦게 끝난다. 재사용 대기가 없으면(시험 씬의 초기화 모드)
            // 그 사이에 다시 써서, 표시가 보는 프레임들 사이에 켜짐이 끊기지 않은 채 새로 걸릴 수 있다(#234).
            var areaPrefab = objects.NewPrefab("HornArea");
            FeedbackTestObjects.Set(feedback, "hornCallAreaPrefab", areaPrefab);
            var kit = BindNewKit(KitDefinition(new AbilityDefinition(0f, 1f), hornCallWindUp: 0.5f));

            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            feedback.UpdatePersistent();
            Assert.That(feedback.HornCallAreaInstance, Is.Null, "시전 중에는 아직 띄우지 않는다");
            kit.Tick(0.5f);
            feedback.UpdatePersistent();
            var first = feedback.HornCallAreaInstance;
            Assert.That(first, Is.Not.Null);

            // 스킬의 지속(1초)은 끝났고 효과(걸린 뒤 1초)는 남아 있다. 다시 쓴다.
            kit.Tick(0.6f);
            feedback.UpdatePersistent();
            Assert.That(kit.IsHornCallActive, Is.True);
            driver.transform.position = new Vector3(-5f, 0f, 1f);
            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            feedback.UpdatePersistent();
            Assert.That(feedback.HornCallAreaInstance, Is.SameAs(first), "다시 시전하는 동안에는 새로 띄우지 않는다");

            // 이 Tick에 앞 효과가 끝나고 새 효과가 걸린다. 표시가 볼 때는 앞뒤로 계속 켜져 있다.
            kit.Tick(0.5f);
            Assert.That(kit.IsHornCallActive, Is.True);
            feedback.UpdatePersistent();

            var second = feedback.HornCallAreaInstance;
            Assert.That(second, Is.Not.Null);
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(Vector3.Distance(second.transform.position, new Vector3(-5f, 0f, 1f)), Is.LessThan(1e-4f));

            // 그 뒤로는 다시 띄우지 않는다.
            feedback.UpdatePersistent();
            Assert.That(feedback.HornCallAreaInstance, Is.SameAs(second));
            Assert.That(FeedbackTestObjects.InstancesOf(areaPrefab), Has.Count.EqualTo(1));
        }

        [Test]
        public void HornCall_SecondUseWhileAreaShowing_ReplacesWithOneAtNewPosition()
        {
            var areaPrefab = objects.NewPrefab("HornArea");
            FeedbackTestObjects.Set(feedback, "hornCallAreaPrefab", areaPrefab);
            var kit = BindNewKit(KitDefinition(new AbilityDefinition(0f, 0.1f)));

            kit.Hero.Abilities.TryUse(AbilitySlot.Skill2);
            feedback.UpdatePersistent();
            var first = feedback.HornCallAreaInstance;
            Assert.That(first, Is.Not.Null);

            kit.Tick(0.2f);
            feedback.UpdatePersistent();
            driver.transform.position = new Vector3(-5f, 0f, 1f);
            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            feedback.UpdatePersistent();

            var second = feedback.HornCallAreaInstance;
            Assert.That(second, Is.Not.Null);
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(first == null, Is.True, "앞의 범위는 지우고 새로 띄운다");
            Assert.That(FeedbackTestObjects.InstancesOf(areaPrefab), Has.Count.EqualTo(1));
            Assert.That(Vector3.Distance(second.transform.position, new Vector3(-5f, 0f, 1f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void HornCall_AreaGoneBySelf_DoesNotRespawnWhileActive_AndRebindClearsSafely()
        {
            var areaPrefab = objects.NewPrefab("HornArea");
            FeedbackTestObjects.Set(feedback, "hornCallAreaPrefab", areaPrefab);
            var kit = BindNewKit();
            kit.Hero.Abilities.TryUse(AbilitySlot.Skill2);
            feedback.UpdatePersistent();

            // FeedbackLifetime으로 스스로 사라진 것과 같다.
            Object.DestroyImmediate(feedback.HornCallAreaInstance);
            Assert.DoesNotThrow(() => feedback.UpdatePersistent());
            Assert.That(FeedbackTestObjects.InstancesOf(areaPrefab), Is.Empty, "호령이 이어져도 다시 띄우지 않는다");

            Assert.DoesNotThrow(() => BindNewKit());
            Assert.That(feedback.InstanceCount, Is.Zero);
        }

        [Test]
        public void HornCall_AppliedWhileComponentDisabled_IsNotShownLateOnReEnable()
        {
            // 꺼져 있는 동안에는 LateUpdate가 돌지 않는다. 그 사이 걸린 호령의 범위를 다시 켠 프레임에 그때 자리로 띄우지 않는다.
            var areaPrefab = objects.NewPrefab("HornArea");
            FeedbackTestObjects.Set(feedback, "hornCallAreaPrefab", areaPrefab);
            var kit = BindNewKit();

            feedback.enabled = false;
            typeof(EmberKitFeedback).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(feedback, null);
            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            Assert.That(driver.View.IsHornCallActive, Is.True);

            driver.transform.position = new Vector3(6f, 0f, 6f);
            feedback.enabled = true;
            typeof(EmberKitFeedback).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(feedback, null);
            feedback.UpdatePersistent();

            Assert.That(feedback.HornCallAreaInstance, Is.Null);
            Assert.That(FeedbackTestObjects.InstancesOf(areaPrefab), Is.Empty);
        }

        [Test]
        public void HornCall_AppliedAgainWhileComponentDisabled_IsNotShownLateOnReEnable_ButTheNextOneIs()
        {
            // 앞 효과가 남아 있는 채로(켜짐이 끊기지 않고) 꺼져 있는 동안 다시 걸리면, 걸린 횟수만 는다(#234).
            // 다시 켤 때 횟수도 맞춰 두지 않으면 다시 켠 프레임에 그 자리로 늦게 띄운다(#220과 #234를 합친 경우).
            var areaPrefab = objects.NewPrefab("HornArea");
            FeedbackTestObjects.Set(feedback, "hornCallAreaPrefab", areaPrefab);
            var kit = BindNewKit(KitDefinition(new AbilityDefinition(0f, 1f), hornCallWindUp: 0.5f));
            var onEnable = typeof(EmberKitFeedback).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic);
            var onDisable = typeof(EmberKitFeedback).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            kit.Tick(0.5f);
            feedback.UpdatePersistent();
            Assert.That(feedback.HornCallAreaInstance, Is.Not.Null);
            kit.Tick(0.6f);
            feedback.UpdatePersistent();

            feedback.enabled = false;
            onDisable.Invoke(feedback, null);
            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            kit.Tick(0.5f);
            Assert.That(kit.IsHornCallActive, Is.True, "앞뒤로 켜짐이 이어진다");

            driver.transform.position = new Vector3(6f, 0f, 6f);
            feedback.enabled = true;
            onEnable.Invoke(feedback, null);
            feedback.UpdatePersistent();
            Assert.That(feedback.HornCallAreaInstance, Is.Null, "꺼져 있는 동안 걸린 호령은 다시 켠 프레임에 띄우지 않는다");
            Assert.That(FeedbackTestObjects.InstancesOf(areaPrefab), Is.Empty);

            // 켜진 뒤에 다시 걸린 것은 띄운다.
            kit.Tick(0.6f);
            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2), Is.True);
            kit.Tick(0.5f);
            Assert.That(kit.IsHornCallActive, Is.True);
            feedback.UpdatePersistent();
            Assert.That(feedback.HornCallAreaInstance, Is.Not.Null);
            Assert.That(Vector3.Distance(feedback.HornCallAreaInstance.transform.position, new Vector3(6f, 0f, 6f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void HornCall_RealAreaPrefab_RemovesItselfShortly_AndBuffStaysPersistent()
        {
            var area = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Feedback/FB_HornCall_Area.prefab");
            var buff = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Feedback/FB_HornCall_Buff.prefab");
            Assert.That(area, Is.Not.Null);
            Assert.That(buff, Is.Not.Null);

            Assert.That(area.TryGetComponent<FeedbackLifetime>(out var areaLifetime), Is.True);
            Assert.That(areaLifetime.Lifetime, Is.GreaterThan(0f), "범위는 1회 표시: 스스로 사라진다");
            Assert.That(areaLifetime.Lifetime, Is.LessThan(2f), "걸린 순간에만 잠깐 보인다");
            // PR(#226) 본문에서 기획 확인을 요청한 값(기획서에 없음). 옮기면 이 테스트와 기획 확인을 함께 고친다.
            Assert.That(areaLifetime.Lifetime, Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(area.GetComponentsInChildren<IFeedbackRadius>(true), Is.Not.Empty);

            var buffLifetime = buff.GetComponent<FeedbackLifetime>();
            Assert.That(buffLifetime == null || buffLifetime.Lifetime == 0f, Is.True, "버프 표시는 지속 표시 그대로다");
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
        public void Frenzy_OtherPlayer_ShowsOnThirdPersonWeapon_AndMovesWhenItBecomesMine()
        {
            var handWeapon = new GameObject("Ember_Rifle").transform;
            handWeapon.SetParent(driver.transform, false);
            var locality = driver.gameObject.AddComponent<PlayerLocality>();
            locality.IsLocalPlayer = false;

            // PlayerLocality는 Initialize에서 찾으므로 그 뒤에 새로 붙인다.
            Object.DestroyImmediate(feedback);
            feedback = driver.gameObject.AddComponent<EmberKitFeedback>();
            FeedbackTestObjects.Set(feedback, "weaponAnchor", weaponModel);
            FeedbackTestObjects.Set(feedback, "thirdPersonWeaponAnchor", handWeapon);
            FeedbackTestObjects.Set(feedback, "frenzyPrefab", objects.NewPrefab("Frenzy"));
            feedback.Initialize();
            var kit = BindNewKit();
            FillGauge(kit);
            Assert.That(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate), Is.True);

            feedback.UpdatePersistent();
            var onHand = feedback.FrenzyInstance;
            Assert.That(onHand.transform.parent, Is.SameAs(handWeapon));

            locality.IsLocalPlayer = true;
            feedback.UpdatePersistent();
            Assert.That(onHand == null, Is.True);
            Assert.That(feedback.FrenzyInstance.transform.parent, Is.SameAs(weaponModel));

            kit.Tick(10f);
            feedback.UpdatePersistent();
            Assert.That(feedback.InstanceCount, Is.Zero);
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
            return BindNewKit(KitDefinition());
        }

        private EmberKit BindNewKit(EmberKitDefinition definition)
        {
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var heroes = new List<Hero>();
            var kit = new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), definition,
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
            return KitDefinition(new AbilityDefinition(10f, 4f));
        }

        private static EmberKitDefinition KitDefinition(AbilityDefinition hornCall, float hornCallWindUp = 0f)
        {
            return new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, 0.5f), 10f, 1f, 2f, 0.2f, 0,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                hornCall, 1.3f, 1.3f, HornCallRadius, hornCallWindUp: hornCallWindUp);
        }
    }
}
