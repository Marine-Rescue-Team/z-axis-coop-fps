using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 네트워크 없이 여러 명인 판을 확인하기 위한 개발용 도구(#295). 서 있는 엠버를 extraCount명 더 넣고 시작한다. 0이면 아무 일도 하지 않는다.
    /// 자동 시작을 끄고 서버가 부를 순서(OpenMatch → AddPlayer → AssignPlayer → StartMatch)를 그대로 부른다.
    /// 더한 엠버는 남의 캐릭터라 입력을 받지 않고 서 있기만 한다. 재시작하면 남아 있는 엠버가 새 판에 다시 이어진다.
    /// <para>
    /// F11: 더한 엠버를 모두 쓰러뜨린다(내 엠버는 RoundSkipInput의 F10. 둘 다 쓰러지면 전원 쓰러짐으로 패배한다).
    /// F12: 더한 엠버 한 명을 판에서 완전히 뺀다(마지막에 넣은 엠버부터, RemovePlayer). 접속이 끊긴 플레이어는 빼지 않으므로 가만히 서 있는 더한 엠버와 같다.
    /// </para>
    /// 에디터와 개발 빌드에서만 동작한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MatchRunner))]
    public sealed class ExtraEmbers : MonoBehaviour
    {
        [Tooltip("개발용. 내 엠버 말고 더 넣고 시작할 서 있는 엠버 수. 플레이 전에 정한다. " +
            "F11: 더한 엠버 모두 쓰러뜨리기(내 엠버는 F10), F12: 더한 엠버 한 명 내보내기.")]
        [SerializeField, Range(0, 2)] private int extraCount;

        [Tooltip("더 넣을 엠버 프리팹(Prefabs/EmberPlayer).")]
        [SerializeField] private EmberPlayer emberPrefab;

        [Tooltip("더한 엠버를 모두 쓰러뜨리는 개발용 키.")]
        [SerializeField] private InputAction downExtrasAction = new InputAction("DownExtraEmbers", InputActionType.Button, "<Keyboard>/f11");

        [Tooltip("더한 엠버 한 명을 내보내는 개발용 키.")]
        [SerializeField] private InputAction removeExtraAction = new InputAction("RemoveExtraEmber", InputActionType.Button, "<Keyboard>/f12");

        private readonly List<EmberPlayer> extras = new List<EmberPlayer>();
        private MatchRunner runner;

        /// <summary>지금 판에 남아 있는 더한 엠버.</summary>
        public IReadOnlyList<EmberPlayer> Extras => extras;

        private void Awake()
        {
            if (extraCount > 0 && emberPrefab == null)
            {
                Debug.LogWarning("ExtraEmbers: emberPrefab이 비어 있어 엠버를 더 넣지 않는다.", this);
            }

            if (!Debug.isDebugBuild || extraCount <= 0 || emberPrefab == null)
            {
                enabled = false;
                return;
            }

            // MatchRunner.Start보다 먼저 끈다. 판은 아래 Start에서 연다.
            runner = GetComponent<MatchRunner>();
            runner.AutoStart = false;
        }

        private void OnEnable()
        {
            if (runner != null)
            {
                downExtrasAction?.Enable();
                removeExtraAction?.Enable();
            }
        }

        private void OnDisable()
        {
            downExtrasAction?.Disable();
            removeExtraAction?.Disable();
        }

        private void Start()
        {
            runner.OpenMatch();
            var mine = PlayerLocality.Local != null ? PlayerLocality.Local.GetComponent<EmberPlayer>() : null;
            if (mine != null)
            {
                mine.AssignPlayer(runner.AddPlayer());
            }

            for (var i = 0; i < extraCount; i++)
            {
                var ember = Instantiate(emberPrefab);
                ember.name = "ExtraEmber" + (i + 1);
                ember.AssignPlayer(runner.AddPlayer());
                extras.Add(ember);
            }

            runner.StartMatch();
        }

        private void Update()
        {
            if (downExtrasAction != null && downExtrasAction.WasPressedThisFrame())
            {
                DownExtras();
            }

            if (removeExtraAction != null && removeExtraAction.WasPressedThisFrame())
            {
                RemoveLastExtra();
            }
        }

        private void DownExtras()
        {
            foreach (var ember in extras)
            {
                var unit = ember.PlayerUnit;
                unit?.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
            }
        }

        private void RemoveLastExtra()
        {
            if (extras.Count == 0)
            {
                return;
            }

            var ember = extras[extras.Count - 1];
            extras.RemoveAt(extras.Count - 1);
            runner.RemovePlayer(ember.PlayerUnit);
            Destroy(ember.gameObject);
        }
    }
}
