using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // CharacterAnimationDriver(#219): 껐다 켜도 꺼지기 전의 발 수를 반동으로 세지 않는다.
    // 호령 동작의 애니메이션 이벤트(EmberAnimationEvents)가 EmberKitDriver를 거쳐 코어의 시전을 마치고, 끊긴 동작의 이벤트는 거른다.
    public class CharacterAnimationDriverTests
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
        public void ReEnable_DoesNotCountEarlierShotsAsKicks()
        {
            var gameObject = new GameObject("Player");
            created.Add(gameObject);
            var weapon = gameObject.AddComponent<PlayerWeapon>();
            var link = gameObject.GetComponent<UnitLink>();
            var driver = gameObject.AddComponent<CharacterAnimationDriver>();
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
            Assert.That(driver.KickCount, Is.EqualTo(1));

            // 꺼진 동안 쏜 발은 다시 켠 뒤 반동으로 세지 않는다.
            for (var i = 0; i < 3; i++)
            {
                attack.Tick(0.2f);
                Assert.That(attack.TryFire(), Is.True);
            }

            CallPrivate(driver, "OnEnable");

            Assert.That(weapon.View.ShotCount, Is.EqualTo(4));
            driver.Tick(Dt);
            Assert.That(driver.KickCount, Is.EqualTo(0));
            Assert.That(driver.State.KicksThisFrame, Is.EqualTo(0));

            // 다시 켠 뒤의 발은 센다.
            attack.Tick(0.2f);
            Assert.That(attack.TryFire(), Is.True);
            driver.Tick(Dt);
            Assert.That(driver.KickCount, Is.EqualTo(1));
        }

        [Test]
        public void WithoutMotor_VerticalMovementIsNotAJump()
        {
            // 땅에 닿았는지는 UnitMotorDriver에서 읽는다(#230). 없으면 땅 위로 보므로 위로 옮겨져도 점프 동작을 틀지 않는다.
            var gameObject = new GameObject("Body");
            created.Add(gameObject);
            var driver = gameObject.AddComponent<CharacterAnimationDriver>();
            CallPrivate(driver, "Awake");
            CallPrivate(driver, "OnEnable");
            driver.Tick(Dt);
            gameObject.transform.position += new Vector3(0f, 0.12f, 0f);
            driver.Tick(Dt);
            Assert.That(driver.State.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
            Assert.That(driver.State.Crouched, Is.False);
        }

        private sealed class Ember
        {
            public EmberKitDriver KitDriver;
            public UnitMotorDriver Motor;
            public CharacterAnimationDriver Animation;
            public EmberAnimationEvents Events;
        }

        private Ember NewEmber()
        {
            var gameObject = new GameObject("Player");
            created.Add(gameObject);
            var ember = new Ember
            {
                KitDriver = gameObject.AddComponent<EmberKitDriver>(),
                Motor = gameObject.AddComponent<UnitMotorDriver>(),
                Animation = gameObject.AddComponent<CharacterAnimationDriver>(),
            };
            var body = new GameObject("Body");
            body.transform.SetParent(gameObject.transform, false);
            ember.Events = body.AddComponent<EmberAnimationEvents>();
            CallPrivate(ember.Animation, "Awake");
            CallPrivate(ember.Animation, "OnEnable");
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

        [Test]
        public void HornCallReleaseEvent_DuringGesture_AppliesTheEffectThroughKitDriver()
        {
            var ember = NewEmber();
            var kit = NewKit(new UnitRegistry());
            ember.KitDriver.Bind(kit, ember.Motor);
            ember.Animation.Tick(Dt);

            Assert.That(ember.KitDriver.UseSkill2(), Is.True);
            ember.Animation.Tick(Dt);
            Assert.That(ember.Animation.IsHornCallGesturePlaying, Is.True);
            Assert.That(kit.IsHornCallCasting, Is.True);

            ember.Events.HornCallRelease();
            Assert.That(kit.IsHornCallCasting, Is.False);
            Assert.That(kit.IsHornCallActive, Is.True);
        }

        [Test]
        public void HornCallReleaseEvent_FromThePreviousMatchGesture_DoesNotReleaseTheNewCast()
        {
            // 호령 직후 재시작하면 앞 판의 클립이 아직 돌아 이벤트를 보낸다. 새 판의 시전(동작은 아직 시작 전)을 앞당기면 안 된다.
            var ember = NewEmber();
            var registry = new UnitRegistry();
            var first = NewKit(registry);
            ember.KitDriver.Bind(first, ember.Motor);
            ember.Animation.Tick(Dt);
            Assert.That(ember.KitDriver.UseSkill2(), Is.True);
            ember.Animation.Tick(Dt);
            Assert.That(ember.Animation.IsHornCallGesturePlaying, Is.True);

            var second = NewKit(registry);
            ember.KitDriver.Bind(second, ember.Motor);
            ember.Animation.Tick(Dt);
            Assert.That(ember.KitDriver.UseSkill2(), Is.True);

            ember.Events.HornCallRelease();
            Assert.That(second.IsHornCallCasting, Is.True, "앞 판 동작의 이벤트로 새 시전을 마치지 않는다");
            Assert.That(second.IsHornCallActive, Is.False);
        }
    }
}
