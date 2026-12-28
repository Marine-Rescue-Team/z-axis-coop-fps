using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 한 PC의 내 캐릭터는 하나(PlayerLocality, #219). 입력 컴포넌트는 공유 입력 액션(InputActionReference)을 켜고 끄므로,
    /// 둘째 엠버가 내 캐릭터가 됐다가 내려놓이거나 없어지면 첫째의 입력까지 꺼진다. 둘째는 거부되어 입력 컴포넌트를 켜지 않아야 한다.
    /// OnEnable·OnDisable이 실제로 도는 플레이 모드에서 본다.
    /// </summary>
    public class PlayerLocalityPlayTests : PlayTestFixture
    {
        private static InputAction SharedAction<T>(GameObject player, string field) where T : Component
        {
            var reference = (InputActionReference)typeof(T).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(player.GetComponent<T>());
            Assert.That(reference, Is.Not.Null, typeof(T).Name + "." + field);
            return reference.action;
        }

        private static void AssertInputStillOn(InputAction look, InputAction move, InputAction fire, CursorLockMode cursor, string when)
        {
            Assert.That(look.enabled, Is.True, "시점 입력이 켜져 있다: " + when);
            Assert.That(move.enabled, Is.True, "이동 입력이 켜져 있다: " + when);
            Assert.That(fire.enabled, Is.True, "사격 입력이 켜져 있다: " + when);
            Assert.That(Cursor.lockState, Is.EqualTo(cursor), "커서 잠금이 그대로다: " + when);
        }

        [UnityTest]
        public IEnumerator SecondLocal_IsRefused_AndRemovingIt_KeepsTheLocalPlayersInput()
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var mine = Ember.gameObject;
            var look = SharedAction<PlayerLook>(mine, "look");
            var move = SharedAction<PlayerMoveInput>(mine, "move");
            var fire = SharedAction<PlayerWeapon>(mine, "fire");
            var cursor = Cursor.lockState;
            AssertInputStillOn(look, move, fire, cursor, "처음");

            // 남의 엠버를 만들고 내 캐릭터로 정하려 한다.
            var other = Object.Instantiate(LoadPrefab(EmberPrefabPath), new Vector3(0f, TestStage.DropHeight, 3f), Quaternion.identity);
            other.name = "OtherEmber";
            yield return null;
            LogAssert.Expect(LogType.Error, new Regex("PlayerLocality: .*'EmberPlayer'.*'OtherEmber'"));
            other.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            yield return null;

            Assert.That(other.GetComponent<PlayerLocality>().IsLocalPlayer, Is.False);
            Assert.That(PlayerLocality.Local.gameObject, Is.SameAs(mine));
            AssertInputStillOn(look, move, fire, cursor, "둘째를 거부한 뒤");

            Object.Destroy(other);
            yield return null;
            AssertInputStillOn(look, move, fire, cursor, "거부된 둘째를 없앤 뒤");
            Assert.That(Ember.Kit, Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator SecondInstanceSerializedLocal_IsRefusedAtAwake_AndRemovingIt_KeepsTheLocalPlayersInput()
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var mine = Ember.gameObject;
            var look = SharedAction<PlayerLook>(mine, "look");
            var move = SharedAction<PlayerMoveInput>(mine, "move");
            var fire = SharedAction<PlayerWeapon>(mine, "fire");
            var cursor = Cursor.lockState;

            // 씬에 내 캐릭터를 둘 켜 둔 것과 같다(직렬화된 값이 켜진 채 깨어난다).
            LogAssert.Expect(LogType.Error, new Regex("PlayerLocality: .*'EmberPlayer'.*'EmberPlayer\\(Clone\\)'"));
            var clone = Object.Instantiate(mine, new Vector3(0f, TestStage.DropHeight, 3f), Quaternion.identity);
            clone.name = "Clone";
            yield return null;

            Assert.That(clone.GetComponent<PlayerLocality>().IsLocalPlayer, Is.False);
            Assert.That(clone.GetComponent<PlayerLook>().enabled, Is.False);
            AssertInputStillOn(look, move, fire, cursor, "둘째가 깨어난 뒤");

            Object.Destroy(clone);
            yield return null;
            AssertInputStillOn(look, move, fire, cursor, "둘째를 없앤 뒤");
        }
    }
}
