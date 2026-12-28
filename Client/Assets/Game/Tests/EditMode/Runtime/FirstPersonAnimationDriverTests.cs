using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // FirstPersonAnimationDriver(#245): 무기 뷰의 재장전 진행과 발 수를 그대로 읽는다.
    public class FirstPersonAnimationDriverTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> created = new List<GameObject>();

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

        private static void CallPrivate(object target, string method)
        {
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        }

        [Test]
        public void Reload_FollowsTheWeaponReloadProgress_UntilTheMagazineIsFull()
        {
            var gameObject = new GameObject("Player");
            created.Add(gameObject);
            var weapon = gameObject.AddComponent<PlayerWeapon>();
            var link = gameObject.GetComponent<UnitLink>();
            var driver = gameObject.AddComponent<FirstPersonAnimationDriver>();
            CallPrivate(driver, "Awake");
            CallPrivate(driver, "OnEnable");

            var registry = new UnitRegistry();
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            link.Bind(unit);
            var attack = new Attack(unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f));
            weapon.SetAttack(attack);
            driver.Tick(Dt);

            Assert.That(attack.TryFire(), Is.True);
            driver.Tick(Dt);
            Assert.That(driver.State.TotalKicks, Is.EqualTo(1));

            Assert.That(attack.StartReload(), Is.True);
            attack.Tick(0.5f);
            attack.ReloadSpeedMultiplier = 1.3f;
            attack.Tick(0.5f);
            driver.Tick(Dt);
            Assert.That(driver.State.ReloadWeight, Is.EqualTo(1f));
            Assert.That(driver.State.ReloadTime, Is.EqualTo(attack.ReloadProgress).Within(1e-6f));
            Assert.That(driver.State.ReloadTime, Is.EqualTo(0.575f).Within(1e-4f));

            attack.Tick(1f);
            driver.Tick(Dt);
            Assert.That(attack.IsReloading, Is.False);
            Assert.That(driver.State.ReloadWeight, Is.EqualTo(0f));
        }

        // 방울 호령(#261): 내 캐릭터는 1인칭 팔도 호령 동작을 한다.
        private sealed class Ember
        {
            public EmberKitDriver KitDriver;
            public UnitMotorDriver Motor;
            public CharacterAnimationDriver Body;
            public FirstPersonAnimationDriver Arms;
            public PlayerLocality Locality;
            public EmberAnimationEvents BodyEvents;
            public EmberAnimationEvents ArmsEvents;
        }

        private Ember NewEmber(bool local)
        {
            var gameObject = new GameObject("Player");
            created.Add(gameObject);
            var ember = new Ember
            {
                Locality = gameObject.AddComponent<PlayerLocality>(),
                KitDriver = gameObject.AddComponent<EmberKitDriver>(),
                Motor = gameObject.AddComponent<UnitMotorDriver>(),
                Body = gameObject.AddComponent<CharacterAnimationDriver>(),
                Arms = gameObject.AddComponent<FirstPersonAnimationDriver>(),
            };
            var body = new GameObject("Body");
            body.transform.SetParent(gameObject.transform, false);
            body.AddComponent<Animator>();
            ember.BodyEvents = body.AddComponent<EmberAnimationEvents>();
            var arms = new GameObject("Arms");
            arms.transform.SetParent(gameObject.transform, false);
            var armsAnimator = arms.AddComponent<Animator>();
            ember.ArmsEvents = arms.AddComponent<EmberAnimationEvents>();
            typeof(FirstPersonAnimationDriver).GetField("animator", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(ember.Arms, armsAnimator);
            foreach (var behaviour in new MonoBehaviour[] { ember.Body, ember.Arms })
            {
                CallPrivate(behaviour, "Awake");
                CallPrivate(behaviour, "OnEnable");
            }

            ember.Locality.IsLocalPlayer = local;
            // 남의 캐릭터는 1인칭 팔(카메라 아래)과 그 드라이버가 꺼져 있다(PlayerLocality가 끈다).
            arms.SetActive(local);
            ember.Arms.enabled = local;
            return ember;
        }

        private static EmberKit NewKit(UnitRegistry registry)
        {
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var definition = new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, 0.5f), 10f, 1f, 2f, 0.2f, 0,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                new AbilityDefinition(10f, 4f), 1.3f, 1.3f, 6f, hornCallWindUp: 1f);
            return new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), definition,
                () => System.Array.Empty<Hero>());
        }

        private static EmberKit StartHornCall(Ember ember)
        {
            var kit = NewKit(new UnitRegistry());
            ember.KitDriver.Bind(kit, ember.Motor);
            ember.Body.Tick(Dt);
            ember.Arms.Tick(Dt);
            Assert.That(ember.KitDriver.UseSkill2(), Is.True);
            ember.Body.Tick(Dt);
            ember.Arms.Tick(Dt);
            Assert.That(kit.IsHornCallCasting, Is.True);
            Assert.That(ember.Body.IsHornCallGesturePlaying, Is.True);
            return kit;
        }

        [Test]
        public void HornCall_LocalPlayer_StartsTheArmsGesture_AndEventsDoNotApplyTheEffect()
        {
            var ember = NewEmber(local: true);
            var kit = StartHornCall(ember);
            Assert.That(ember.Arms.IsHornCallGesturePlaying, Is.True);
            Assert.That(ember.Arms.State.HornCallStarted, Is.True, "시전을 시작한 Step에 1인칭 호령 동작을 튼다");

            ember.BodyEvents.HornCallRelease();
            ember.ArmsEvents.HornCallRelease();
            Assert.That(kit.IsHornCallCasting, Is.True, "효과는 코어의 시전 시간이 건다(#195)");
        }
    }
}
