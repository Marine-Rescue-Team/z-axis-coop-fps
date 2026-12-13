using Game.Core;
using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev
{
    /// <summary>
    /// 이동 시험용 임시 키보드 입력. WASD는 월드 기준(W = +Z), Space는 점프.
    /// 정식 플레이어 입력이 생기면 지운다.
    /// </summary>
    [RequireComponent(typeof(UnitMotorDriver))]
    public sealed class DevKeyboardMover : MonoBehaviour
    {
        private UnitMotorDriver driver;

        private void Awake()
        {
            driver = GetComponent<UnitMotorDriver>();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                driver.SetIntent(MoveIntent.None);
                return;
            }

            var x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            var z = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            driver.SetIntent(new MoveIntent(new System.Numerics.Vector3(x, 0f, z), keyboard.spaceKey.isPressed));
        }
    }
}
