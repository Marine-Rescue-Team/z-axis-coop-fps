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

        // 방울 호령(#261): 내 캐릭터는 1인칭 팔 클립의 내리치는 순간 이벤트가 기준이고, 몸의 이벤트는 넘기지 않는다.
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
        public void HornCall_LocalPlayer_BodyEventIsIgnored_AndTheArmsEventReleasesOnce()
        {
            var ember = NewEmber(local: true);
            var kit = StartHornCall(ember);
            Assert.That(ember.Arms.IsHornCallGesturePlaying, Is.True);
            Assert.That(ember.Arms.State.HornCallStarted, Is.True, "시전을 시작한 Step에 1인칭 호령 동작을 튼다");

            // 몸의 클립 이벤트가 먼저 와도 팔이 내려오기 전이라 걸지 않는다.
            ember.BodyEvents.HornCallRelease();
            Assert.That(kit.IsHornCallCasting, Is.True);
            Assert.That(kit.IsHornCallActive, Is.False);

            ember.ArmsEvents.HornCallRelease();
            Assert.That(kit.IsHornCallCasting, Is.False);
            Assert.That(kit.IsHornCallActive, Is.True);
            var remaining = kit.HornCallRemaining;

            // 늦게 온 다른 쪽 이벤트로 다시 걸지 않는다(지속 시간이 다시 차지 않는다).
            kit.Tick(0.1f);
            ember.BodyEvents.HornCallRelease();
            ember.ArmsEvents.HornCallRelease();
            Assert.That(kit.HornCallRemaining, Is.EqualTo(remaining - 0.1f).Within(1e-4f));
        }

        [Test]
        public void HornCall_OtherPlayer_BodyEventReleases_AsBefore()
        {
            var ember = NewEmber(local: false);
            var kit = StartHornCall(ember);

            ember.BodyEvents.HornCallRelease();
            Assert.That(kit.IsHornCallCasting, Is.False);
            Assert.That(kit.IsHornCallActive, Is.True);
        }

        [Test]
        public void HornCall_ArmsEventOfACutGesture_DoesNotRelease()
        {
            // 새 판(스킬 뷰가 바뀜)에서 앞 판의 1인칭 동작이 보낸 이벤트로 새 시전을 앞당기지 않는다.
            var ember = NewEmber(local: true);
            StartHornCall(ember);
            var second = NewKit(new UnitRegistry());
            ember.KitDriver.Bind(second, ember.Motor);
            ember.Arms.Tick(Dt);
            Assert.That(ember.KitDriver.UseSkill2(), Is.True);
            Assert.That(ember.Arms.IsHornCallGesturePlaying, Is.False);

            ember.ArmsEvents.HornCallRelease();
            Assert.That(second.IsHornCallCasting, Is.True, "끊긴 동작의 이벤트로 새 시전을 마치지 않는다");
        }
    }
}
