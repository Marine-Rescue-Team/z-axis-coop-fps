using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Runtime
{
    /// <summary>
    /// 플레이어의 Skill1·Skill2·Ultimate 입력을 EmberKitDriver에 넘긴다. 쓸 수 있는지는 코어(AbilitySet)가 정한다.
    /// 진짜 유닛이면 그 프레임에 쓰고, 복제 유닛이면 EmberKitDriver가 서버에 요청을 보내고 바로 시작한다(#298).
    /// 뿔 들이받기 방향은 조준 카메라의 정면을 수평으로 편 방향이다(카메라가 없거나 똑바로 위·아래를 보면 몸의 정면).
    /// 무기와 같이 커서가 잠겨 있을 때만 받는다.
    /// 보기(PlayerLook, -20) 다음, EmberKitDriver(-10)보다 먼저 돌아 이번 프레임의 시점으로 쓰고 같은 프레임 Tick에 반영된다.
    /// </summary>
    [DefaultExecutionOrder(-15)]
    [RequireComponent(typeof(EmberKitDriver))]
    public sealed class PlayerSkillInput : MonoBehaviour
    {
        [Tooltip("PlayerControls의 Player/Skill1 (버튼). 뿔 들이받기.")]
        [SerializeField] private InputActionReference skill1;

        [Tooltip("PlayerControls의 Player/Skill2 (버튼). 방울 호령.")]
        [SerializeField] private InputActionReference skill2;

        [Tooltip("PlayerControls의 Player/Ultimate (버튼). 붉은 코 폭주.")]
        [SerializeField] private InputActionReference ultimate;

        [Tooltip("돌진 방향을 정할 조준 카메라. 비우면 몸의 정면.")]
        [SerializeField] private Camera viewCamera;

        [Tooltip("커서가 잠겨 있을 때만 받는다. 비우면 같은 오브젝트에서 찾고, 그래도 없으면 늘 받는다.")]
        [SerializeField] private PlayerLook look;

        private EmberKitDriver driver;
        private InputAction skill1Action;
        private InputAction skill2Action;
        private InputAction ultimateAction;

        private void Awake()
        {
            driver = GetComponent<EmberKitDriver>();
            if (look == null)
            {
                look = GetComponent<PlayerLook>();
            }
        }

        private void OnEnable()
        {
            skill1Action = skill1.ActionOrNull();
            skill2Action = skill2.ActionOrNull();
            ultimateAction = ultimate.ActionOrNull();
            skill1Action?.Enable();
            skill2Action?.Enable();
            ultimateAction?.Enable();
        }

        private void OnDisable()
        {
            skill1Action?.Disable();
            skill2Action?.Disable();
            ultimateAction?.Disable();
        }

        private void Update()
        {
            if (look != null && !look.IsCursorLocked)
            {
                return;
            }

            if (skill1Action != null && skill1Action.WasPressedThisFrame())
            {
                driver.UseSkill1(ChargeDirection());
            }

            if (skill2Action != null && skill2Action.WasPressedThisFrame())
            {
                driver.UseSkill2();
            }

            if (ultimateAction != null && ultimateAction.WasPressedThisFrame())
            {
                driver.UseUltimate();
            }
        }

        private Vector3 ChargeDirection()
        {
            if (viewCamera != null)
            {
                var flat = Vector3.ProjectOnPlane(viewCamera.transform.forward, Vector3.up);
                if (flat.sqrMagnitude > 1e-6f)
                {
                    return flat.normalized;
                }
            }

            return Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        }
    }
}
