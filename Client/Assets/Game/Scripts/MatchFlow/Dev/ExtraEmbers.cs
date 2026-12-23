using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 네트워크 없이 여러 명인 판을 확인하기 위한 개발용 도구(#295). 서 있는 엠버를 extraCount명 더 넣고 시작한다. 0이고 showReplicas도 꺼져 있으면 아무 일도 하지 않는다.
    /// 자동 시작을 끄고 서버가 부를 순서(OpenMatch → AddPlayer → AssignPlayer → StartMatch)를 그대로 부른다.
    /// 더한 엠버는 남의 캐릭터라 입력을 받지 않고 서 있기만 한다. 재시작하면 남아 있는 엠버가 새 판에 다시 이어진다.
    /// <para>
    /// F11: 더한 엠버를 모두 쓰러뜨린다(내 엠버는 RoundSkipInput의 F10. 둘 다 쓰러지면 전원 쓰러짐으로 패배한다).
    /// F12: 더한 엠버 한 명을 판에서 완전히 뺀다(마지막에 넣은 엠버부터, RemovePlayer). 접속이 끊긴 플레이어는 빼지 않으므로 가만히 서 있는 더한 엠버와 같다.
    /// F6: 판의 엠버 모두(내 엠버 포함)에게 피해 30을 준다.
    /// </para>
    /// <para>
    /// 상태 동기화 확인(#194, showReplicas): 판의 엠버마다 복제 엠버를 하나씩 replicaOffset만큼 옆에 세운다. 복제 엠버는 판에 들어 있지 않고,
    /// 서버가 보낼 값(EmberPlayer.CaptureSnapshot)이 바뀔 때마다 그 값만 받아(ApplySnapshot) 체력, 쓰러짐, 부활, 무적을 보인다.
    /// 이 PC에서는 내 엠버의 복제도 남의 캐릭터로 보인다. 위치와 움직임은 따라 하지 않고 선 자리에 있다.
    /// HUD의 팀원 줄에는 더한 엠버 다음에 복제 엠버도 나온다.
    /// </para>
    /// 에디터와 개발 빌드에서만 동작한다.
    /// </summary>
    // 복제에 넘기는 LateUpdate가 MatchRunner.LateUpdate(부활)보다 뒤에 돌게 한다.
    [DefaultExecutionOrder(10)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MatchRunner))]
    public sealed class ExtraEmbers : MonoBehaviour
    {
        [Tooltip("개발용. 내 엠버 말고 더 넣고 시작할 서 있는 엠버 수. 플레이 전에 정한다. " +
            "F11: 더한 엠버 모두 쓰러뜨리기(내 엠버는 F10), F12: 더한 엠버 한 명 내보내기.")]
        [SerializeField, Range(0, 2)] private int extraCount;

        [Tooltip("더 넣을 엠버 프리팹(Prefabs/EmberPlayer).")]
        [SerializeField] private EmberPlayer emberPrefab;

        [Tooltip("개발용. 켜면 판의 엠버마다 서버가 보낼 값만 받아 따라 하는 복제 엠버를 옆에 세운다(#194). 플레이 전에 정한다. " +
            "F6: 판의 엠버 모두에게 피해 30.")]
        [SerializeField] private bool showReplicas;

        [Tooltip("원본의 출발 위치에서 복제 엠버를 세울 자리까지, m(월드).")]
        [SerializeField] private Vector3 replicaOffset = new Vector3(0f, 0f, -3f);

        [Tooltip("판의 엠버 모두에게 피해 30을 주는 개발용 키.")]
        [SerializeField] private InputAction damageAllAction = new InputAction("DamageEmbers", InputActionType.Button, "<Keyboard>/f6");

        [Tooltip("더한 엠버를 모두 쓰러뜨리는 개발용 키.")]
        [SerializeField] private InputAction downExtrasAction = new InputAction("DownExtraEmbers", InputActionType.Button, "<Keyboard>/f11");

        [Tooltip("더한 엠버 한 명을 내보내는 개발용 키.")]
        [SerializeField] private InputAction removeExtraAction = new InputAction("RemoveExtraEmber", InputActionType.Button, "<Keyboard>/f12");

        private const int DevDamage = 30;

        private readonly List<EmberPlayer> extras = new List<EmberPlayer>();
        private readonly List<Mirrored> mirrored = new List<Mirrored>();
        private MatchRunner runner;

        /// <summary>지금 판에 남아 있는 더한 엠버.</summary>
        public IReadOnlyList<EmberPlayer> Extras => extras;

        /// <summary>원본의 값을 따라 하는 복제 엠버(#194). 내 엠버의 것이 먼저이고 이어서 더한 엠버의 순서다.</summary>
        public IEnumerable<EmberPlayer> Replicas
        {
            get
            {
                foreach (var pair in mirrored)
                {
                    yield return pair.Replica;
                }
            }
        }

        private void Awake()
        {
            var wanted = extraCount > 0 || showReplicas;
            if (wanted && emberPrefab == null)
            {
                Debug.LogWarning("ExtraEmbers: emberPrefab이 비어 있어 엠버를 더 넣지 않는다.", this);
            }

            if (!Debug.isDebugBuild || !wanted || emberPrefab == null)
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
                damageAllAction?.Enable();
                downExtrasAction?.Enable();
                removeExtraAction?.Enable();
            }
        }

        private void OnDisable()
        {
            damageAllAction?.Disable();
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
                AddReplica(mine);
            }

            for (var i = 0; i < extraCount; i++)
            {
                var ember = Instantiate(emberPrefab);
                ember.name = "ExtraEmber" + (i + 1);
                ember.AssignPlayer(runner.AddPlayer());
                extras.Add(ember);
                AddReplica(ember);
            }

            runner.StartMatch();
        }

        private void Update()
        {
            if (damageAllAction != null && damageAllAction.WasPressedThisFrame())
            {
                DamageAll();
            }

            if (downExtrasAction != null && downExtrasAction.WasPressedThisFrame())
            {
                DownExtras();
            }

            if (removeExtraAction != null && removeExtraAction.WasPressedThisFrame())
            {
                RemoveLastExtra();
            }
        }

        // 네트워크가 할 일을 대신한다: 바뀐 값만 넘긴다. 구조체라 값이 복사되어 넘어간다.
        private void LateUpdate()
        {
            foreach (var pair in mirrored)
            {
                var snapshot = pair.Source.CaptureSnapshot();
                if (!snapshot.EqualsExceptTime(pair.Sent))
                {
                    pair.Sent = snapshot;
                    pair.Replica.ApplySnapshot(snapshot);
                }
            }
        }

        private void AddReplica(EmberPlayer source)
        {
            if (!showReplicas)
            {
                return;
            }

            var replica = Instantiate(emberPrefab, source.transform.position + replicaOffset, source.transform.rotation);
            replica.name = source.name + " (복제)";
            mirrored.Add(new Mirrored { Source = source, Replica = replica });
        }

        private void DamageAll()
        {
            if (runner.Current == null)
            {
                return;
            }

            // 마지막 엠버가 쓰러지면 판이 끝나고 듣는 쪽이 목록을 바꿀 수 있어 따로 모은다.
            var units = new List<Unit>();
            runner.Current.Registry.GetUnits(Team.Player, UnitLifeState.Alive, units);
            foreach (var unit in units)
            {
                unit.TakeDamage(new DamageInfo(DevDamage, DamageKind.NormalAttack));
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
            var index = mirrored.FindIndex(pair => pair.Source == ember);
            if (index >= 0)
            {
                var replica = mirrored[index].Replica;
                mirrored.RemoveAt(index);
                replica.ApplySnapshot(ember.CaptureSnapshot());
                Destroy(replica.gameObject);
            }

            Destroy(ember.gameObject);
        }

        private sealed class Mirrored
        {
            public EmberPlayer Source;
            public EmberPlayer Replica;

            // 마지막으로 넘긴 값.
            public PlayerSnapshot Sent;
        }
    }
}
