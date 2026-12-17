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
    }
}
