using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 한 판 전체(약 20분)의 라운드 흐름을 빨리 확인하기 위한 개발용 건너뛰기 키. 누를 때마다 지금 구간을 끝낸다(RoundFlow.SkipSection):
    /// 일반 구간 → 보스 구간, 보스 구간 → 보스를 쓰러뜨리고 전환(최종전이면 승리), 전환 → 다음 라운드.
    /// 에디터와 개발 빌드에서만 동작한다. 그 밖의 빌드에서는 시작할 때 꺼지고 눌러도 아무 일도 없다.
    /// 판이 진행 중이고 라운드 진행이 있을 때만 건너뛴다. 키는 인스펙터의 skipAction에서 바꾼다(기본 F9).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoundSkipInput : MonoBehaviour
    {
        [Tooltip("건너뛸 MatchRunner. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private MatchRunner runner;

        [Tooltip("지금 구간을 끝내는 개발용 키.")]
        [SerializeField] private InputAction skipAction = new InputAction("SkipSection", InputActionType.Button, "<Keyboard>/f9");

        /// <summary>건너뛰기 키. 인스펙터에서 바꾼 바인딩이 들어 있다.</summary>
        public InputAction SkipAction => skipAction;

        private void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                enabled = false;
                return;
            }

            if (runner == null)
            {
                runner = GetComponent<MatchRunner>();
            }
        }

        private void OnEnable()
        {
            if (Debug.isDebugBuild)
            {
                skipAction?.Enable();
            }
        }

        private void OnDisable()
        {
            skipAction?.Disable();
        }

        private void Update()
        {
            if (skipAction != null && skipAction.WasPressedThisFrame())
            {
                TrySkip();
            }
        }

        /// <summary>개발 빌드이고 판이 진행 중이며 라운드 진행이 있으면 지금 구간을 끝내고 true. 그 밖에는 false.</summary>
        internal bool TrySkip()
        {
            if (!Debug.isDebugBuild)
            {
                return false;
            }

            var target = runner != null ? runner : GetComponent<MatchRunner>();
            if (target == null || target.Current == null || target.Current.State != MatchState.InProgress
                || target.Rounds == null)
            {
                return false;
            }

            return target.Rounds.SkipSection();
        }
    }
}
