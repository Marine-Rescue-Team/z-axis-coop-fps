using System;
using Game.Runtime.Feedback;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 이 플레이어 오브젝트가 이 PC의 플레이어(내 캐릭터)인지. 프리팹은 누구의 것도 아니다(기본 false). 오브젝트마다 실행 중에 정한다.
    /// 지금은 씬에 놓인 플레이어(씬 인스턴스에서 켠다)와 그걸 만드는 에디터 도구·테스트가 켜고, 나중에 네트워크가 내 캐릭터에만 켠다.
    /// 엠버를 여럿 두어도(시험에서는 세 명 모두 엠버일 수 있다) 오브젝트마다 따로 정해지므로, 캐릭터 종류가 하나뿐이라고 가정하지 않는다.
    /// 규칙: 한 PC의 내 캐릭터는 하나다(Local). 다른 오브젝트가 내 캐릭터인 동안 내 캐릭터가 되려 하면(설정, 또는 씬에 켠 채 놓인 둘째 오브젝트의 Awake)
    /// 거부하고 남의 캐릭터로 남긴 채 두 오브젝트 이름을 적어 오류를 남긴다. 둘이 같이 입력 컴포넌트를 켜면 하나를 내려놓거나 없앨 때
    /// 공유 입력 액션이 꺼지고 커서가 풀려 남은 내 캐릭터가 조작되지 않기 때문이다. 바꾸려면 먼저 지금 내 캐릭터를 내려놓는다(false).
    /// <list type="bullet">
    /// <item>내 캐릭터: 1인칭 보기(firstPersonView: 카메라, 오디오 리스너, 1인칭 무기)를 켜고, 입력·화면 전용 컴포넌트(localOnly)를 켠다.
    /// 3인칭 몸(body)의 렌더러는 LocalBody 레이어로 옮긴다. 1인칭 카메라가 이 레이어를 그리지 않으므로 내 몸은 내 화면에 보이지 않는다.
    /// 머리 위 표시(UnitOverheadFeedback)는 띄우지 않는다(내 체력은 HUD에 있다).</item>
    /// <item>남의 캐릭터: 1인칭 보기를 끄고, localOnly를 끄고, 몸의 렌더러는 Default 레이어(누구의 카메라에나 보인다)에 둔다. 머리 위 표시를 띄운다.</item>
    /// </list>
    /// 이동·스킬 입력과 무기는 localOnly에 넣고, EmberPlayer도 판이 끝나면 끄고 새 판에 켠다(내 캐릭터일 때만). Changed를 들어 다시 맞춘다.
    /// <para>
    /// 입력 컴포넌트는 공유 입력 액션(InputActionReference)을 켜고 끄므로, 남의 캐릭터에서 한 번이라도 켜졌다가 꺼지면 내 입력까지 꺼진다.
    /// 그래서 이 컴포넌트가 가장 먼저(실행 순서 -1000) Awake에서 정해 남의 캐릭터의 입력 컴포넌트가 켜지지 않게 한다.
    /// 내 캐릭터인지는 첫 프레임(Start) 전에 정한다. 그 뒤에 바꿔도 보기와 입력은 따르지만, 판 연결은 EmberPlayer가 정한다(플레이어를 지정받은 캐릭터는 내 캐릭터가 아니어도 판에 붙어 있다).
    /// </para>
    /// <para>
    /// 몸에 렌더러를 나중에 붙이면(손에 든 3인칭 무기 등) ApplyBodyLayer를 불러 레이어를 맞춘다.
    /// 보기와 localOnly는 Awake와 IsLocalPlayer가 바뀔 때만 맞춘다. 그 사이에 다른 쪽(EmberPlayer가 판이 끝나 입력을 끔)이 바꾼 것은 건드리지 않는다.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class PlayerLocality : MonoBehaviour
    {
        /// <summary>내 몸을 내 1인칭 카메라에서 빼는 레이어 이름(TagManager).</summary>
        public const string LocalBodyLayerName = "LocalBody";

        /// <summary>남의 몸이 쓰는 레이어(Default).</summary>
        public const int OtherBodyLayer = 0;

        [Tooltip("이 PC의 플레이어인지. 프리팹은 끈 채로 두고, 씬에 놓은 내 플레이어나 만드는 쪽이 켠다.")]
        [SerializeField] private bool isLocalPlayer;

        [Tooltip("1인칭 보기(카메라 오브젝트). 내 캐릭터에서만 켠다. 그 아래 1인칭 무기와 오디오 리스너도 함께 켜고 꺼진다.")]
        [SerializeField] private GameObject firstPersonView;

        [Tooltip("3인칭 몸 모델의 뿌리. 그 아래 렌더러의 레이어를 내 캐릭터면 LocalBody, 아니면 Default로 둔다.")]
        [SerializeField] private Transform body;

        [Tooltip("내 캐릭터에서만 켜는 컴포넌트(시점, 이동·스킬 입력, 무기, 조준점, 개발용 3인칭 보기 등).")]
        [SerializeField] private Behaviour[] localOnly = Array.Empty<Behaviour>();

        // 지금 내 캐릭터. 없어진 오브젝트는 Unity의 null 비교로 없는 것이 된다.
        private static PlayerLocality local;

        /// <summary>지금 이 PC의 플레이어(내 캐릭터). 없으면 null. 읽기 전용이다(정하는 것은 IsLocalPlayer).</summary>
        public static PlayerLocality Local => local != null ? local : null;

        /// <summary>
        /// 이 PC의 플레이어인지. 바뀌면 바로 보기·입력·몸 레이어·머리 위 표시를 맞추고 Changed를 알린다. 같은 값이면 아무 일도 하지 않는다.
        /// 다른 오브젝트가 내 캐릭터인 동안 true로 하면 거부하고(false로 남는다) 오류를 남긴다.
        /// </summary>
        public bool IsLocalPlayer
        {
            get => isLocalPlayer;
            set
            {
                if (isLocalPlayer == value)
                {
                    return;
                }

                if (value && !TryClaimLocal())
                {
                    return;
                }

                if (!value && ReferenceEquals(local, this))
                {
                    local = null;
                }

                isLocalPlayer = value;
                Apply();
                Changed?.Invoke(this);
            }
        }

        /// <summary>1인칭 보기 오브젝트.</summary>
        public GameObject FirstPersonView => firstPersonView;

        /// <summary>3인칭 몸 모델의 뿌리.</summary>
        public Transform Body => body;

        /// <summary>IsLocalPlayer가 바뀌었다.</summary>
        public event Action<PlayerLocality> Changed;

        private void Awake()
        {
            // 씬에 켠 채 놓인 둘째 내 캐릭터는 입력 컴포넌트가 켜지기 전(실행 순서 -1000)에 남의 캐릭터로 돌린다.
            if (isLocalPlayer && !TryClaimLocal())
            {
                isLocalPlayer = false;
            }

            Apply();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(local, this))
            {
                local = null;
            }
        }

        // 도메인 리로드를 끈 채 플레이를 다시 시작해도 이전 플레이의 내 캐릭터가 남지 않게 비운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            local = null;
        }

        // 내 캐릭터 자리를 차지한다. 다른 오브젝트가 이미 내 캐릭터면 오류를 남기고 false.
        private bool TryClaimLocal()
        {
            var current = Local;
            if (current != null && current != this)
            {
                Debug.LogError("PlayerLocality: 한 PC의 내 캐릭터는 하나다. '" + current.name + "'이(가) 이미 내 캐릭터라 '" + name +
                               "'은(는) 남의 캐릭터로 둔다. 바꾸려면 먼저 '" + current.name + "'의 IsLocalPlayer를 false로 한다.", this);
                return false;
            }

            local = this;
            return true;
        }

        // 지금 IsLocalPlayer에 맞춰 1인칭 보기, localOnly, 몸 렌더러의 레이어, 머리 위 표시를 맞춘다.
        private void Apply()
        {
            var local = isLocalPlayer;
            if (firstPersonView != null && firstPersonView.activeSelf != local)
            {
                firstPersonView.SetActive(local);
            }

            if (localOnly != null)
            {
                foreach (var behaviour in localOnly)
                {
                    if (behaviour != null && behaviour.enabled != local)
                    {
                        behaviour.enabled = local;
                    }
                }
            }

            ApplyBodyLayer();
            var overhead = GetComponent<UnitOverheadFeedback>();
            if (overhead != null)
            {
                overhead.IsLocalPlayer = local;
            }
        }

        /// <summary>몸(body) 아래 모든 렌더러의 레이어를 내 캐릭터면 LocalBody, 아니면 Default로 맞춘다. 몸에 렌더러를 붙인 뒤 부른다.</summary>
        public void ApplyBodyLayer()
        {
            if (body == null)
            {
                return;
            }

            var layer = isLocalPlayer ? LocalBodyLayer() : OtherBodyLayer;
            foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.layer = layer;
            }
        }

        private int LocalBodyLayer()
        {
            var layer = LayerMask.NameToLayer(LocalBodyLayerName);
            if (layer < 0)
            {
                Debug.LogError("PlayerLocality: " + LocalBodyLayerName + " 레이어가 없다(ProjectSettings/TagManager).", this);
                return OtherBodyLayer;
            }

            return layer;
        }
    }
}
