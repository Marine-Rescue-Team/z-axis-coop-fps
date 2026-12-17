using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // CharacterAnimationDriver(#219): 껐다 켜도 꺼지기 전의 발 수를 반동으로 세지 않는다.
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
    }
}
