using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.MatchFlow
{
    /// <summary>
    /// 패배한 판을 키 하나로 다시 시작하는 임시 입력. 기획서의 패배 화면 "재시작 버튼"이 들어오기 전까지 그 자리를 대신한다.
    /// 판이 패배(Lost)로 끝났을 때만 MatchRunner.Restart를 부른다. 진행 중에는 눌러도 아무 일도 없다.
    /// 승리 화면에는 재시작 버튼이 없으므로(기획서) 승리로 끝난 판에서도 다시 시작하지 않는다.
    /// 결과 화면의 재시작 버튼과 같은 경로를 탄다(#202): MatchViews.Requests가 있으면 그 CanRestart/RequestRestart로,
    /// 없으면 runner로 요청한다. 멀티플레이에서 네트워크 쪽이 Requests를 바꿔 넣으면 이 키도 서버에 요청하게 된다.
    /// 키는 인스펙터의 restartAction에서 바꾼다(기본 Enter, 숫자 패드 Enter).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchRestartInput : MonoBehaviour
    {
        [Tooltip("다시 시작할 MatchRunner. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private MatchRunner runner;

        [Tooltip("패배한 판을 다시 시작하는 키. 패배 화면이 생기면 그 화면의 재시작 버튼으로 바꾼다.")]
        [SerializeField] private InputAction restartAction = CreateDefaultAction();

        /// <summary>다시 시작 키. 인스펙터에서 바꾼 바인딩이 들어 있다.</summary>
        public InputAction RestartAction => restartAction;

        private void Awake()
        {
            if (runner == null)
            {
                runner = GetComponent<MatchRunner>();
            }

            if (runner == null)
            {
                Debug.LogWarning("MatchRestartInput: MatchRunner가 비어 있어 다시 시작할 수 없다.", this);
            }
        }

        private void OnEnable()
        {
            restartAction?.Enable();
        }

        private void OnDisable()
        {
            restartAction?.Disable();
        }

        private void Update()
        {
            if (restartAction != null && restartAction.WasPressedThisFrame())
            {
                TryRestart();
            }
        }

        /// <summary>지금 재시작을 요청할 수 있으면(패배로 끝난 판) 요청하고 true. 그 밖에는 아무 일도 하지 않고 false.</summary>
        internal bool TryRestart()
        {
            var requests = MatchViews.Requests ?? (runner != null ? runner : GetComponent<MatchRunner>());
            if (requests == null || !requests.CanRestart)
            {
                return false;
            }

            requests.RequestRestart();
            return true;
        }

        private static InputAction CreateDefaultAction()
        {
            var action = new InputAction("Restart", InputActionType.Button, "<Keyboard>/enter");
            action.AddBinding("<Keyboard>/numpadEnter");
            return action;
        }
    }
}
