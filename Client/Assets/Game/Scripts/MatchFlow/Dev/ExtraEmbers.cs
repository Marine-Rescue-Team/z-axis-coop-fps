using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using Game.Runtime.Feedback;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 네트워크 없이 여러 명인 판을 확인하기 위한 개발용 도구(#295). 서 있는 엠버를 extraCount명 더 넣고 시작한다. 0이고 showReplicas와 loopback도 꺼져 있으면 아무 일도 하지 않는다.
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
    /// 이 PC에서는 내 엠버의 복제도 남의 캐릭터로 보인다. 원본에서 replicaOffset만큼 옆을 따라다니며 걷고, 뛰고, 앉는다(위치 동기화 대신).
    /// 스킬도 값과 표시만 받아(CaptureSkills, EmberKitDriver.Happened) 3인칭으로 보인다(#195).
    /// 원본이 쏘거나 재장전하면 서버가 보낼 결과(PlayerWeapon.Judged)를 받아 3인칭으로 쏘고 재장전한다(#193).
    /// HUD의 팀원 줄에는 더한 엠버 다음에 복제 엠버도 나온다.
    /// </para>
    /// <para>
    /// 사격과 스킬 왕복 확인(#193, #195, loopback): 내 엠버를 접속한 PC의 캐릭터처럼 복제로 만들고, 서버 쪽 진짜 엠버를 같은 자리에 보이지 않게 둔다.
    /// 쏘면 보고가 loopbackDelay만큼 늦게 진짜 엠버에 가서 피해를 주고, 결과가 다시 그만큼 늦게 와 명중 표시가 뜬다(NetworkLoopback).
    /// 스킬은 누르는 즉시 내 엠버에서 시작하고(#298), 요청이 늦게 진짜 엠버에 가서 버프와 피해가 나온다. 진짜 엠버의 위치는 loopbackDelay만큼 늦게 따라온다.
    /// 진짜 엠버는 레이캐스트에 맞지 않는 레이어라 적의 총알에 맞지 않지만 폭발에는 맞고 밀린다. HUD에는 진짜 엠버가 팀원으로도 나온다.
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

        [Tooltip("개발용. 켜면 내 엠버를 복제로 만들어 사격과 스킬을 서버 쪽 진짜 엠버에 보고하고 결과를 받아 보인다(#193, #195). 플레이 전에 정한다.")]
        [SerializeField] private bool loopback;

        [Tooltip("loopback에서 한쪽으로 가는 데 걸리는 시간, 초. 왕복은 두 배다.")]
        [SerializeField, Min(0f)] private float loopbackDelay = 0.1f;

        [Tooltip("loopback에서 한쪽마다 0부터 이만큼까지 더해지는 들쭉날쭉한 지연, 초.")]
        [SerializeField, Min(0f)] private float loopbackJitter = 0.05f;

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
        private EmberPlayer loopbackClient;
        private EmberPlayer loopbackServer;
        private NetworkLoopback loopbackLink;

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
            var wanted = extraCount > 0 || showReplicas || loopback;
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
                var source = loopback ? AddLoopbackServer(mine) : mine;
                source.AssignPlayer(runner.AddPlayer());
                AddReplica(source);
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
            if (loopbackServer != null)
            {
                loopbackLink = new NetworkLoopback(loopbackClient, loopbackServer, loopbackDelay, loopbackJitter)
                {
                    SyncPosition = true,
                };
            }
        }

        private void OnDestroy()
        {
            if (loopbackLink != null && loopbackClient != null && loopbackServer != null)
            {
                loopbackLink.Dispose();
            }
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
            if (loopbackLink != null && loopbackClient != null && loopbackServer != null)
            {
                // 내 엠버와 진짜 엠버는 같은 자리에 겹쳐 있다. 컨트롤러가 꺼졌다 켜지면(쓰러짐, 부활) 풀릴 수 있어 매번 맞춘다.
                Physics.IgnoreCollision(loopbackClient.GetComponent<CharacterController>(),
                    loopbackServer.GetComponent<CharacterController>());
                loopbackLink.Tick(Time.deltaTime);
            }

            foreach (var pair in mirrored)
            {
                Follow(pair);
                var snapshot = pair.Source.CaptureSnapshot();
                if (!snapshot.EqualsExceptTime(pair.Sent))
                {
                    pair.Sent = snapshot;
                    pair.Replica.ApplySnapshot(snapshot);
                }

                var skills = pair.Source.CaptureSkills();
                if (!skills.EqualsExceptTime(pair.SentSkills))
                {
                    pair.SentSkills = skills;
                    pair.Replica.ApplySkills(skills);
                }
            }
        }

        // 서버 쪽 진짜 엠버. 내 엠버와 겹쳐 있으므로 보이지도 부딪히지도 레이에 맞지도 않게 하고 표시를 끈다. 적을 끌 때는 몸이 있어야 하므로 컨트롤러는 켜 둔다.
        private EmberPlayer AddLoopbackServer(EmberPlayer mine)
        {
            var server = Instantiate(emberPrefab, mine.transform.position, mine.transform.rotation);
            server.name = mine.name + " (서버)";
            foreach (var part in server.GetComponentsInChildren<Renderer>(true))
            {
                part.forceRenderingOff = true;
            }

            // Ignore Raycast 레이어. 내 사격과 돌진의 앞 살핌이 겹쳐 선 이 몸에 걸리지 않게 한다.
            foreach (var part in server.GetComponentsInChildren<Transform>(true))
            {
                part.gameObject.layer = 2;
            }

            server.GetComponent<CharacterAnimationDriver>().enabled = false;
            server.GetComponent<PlayerWeaponFeedback>().enabled = false;
            server.GetComponent<EmberKitFeedback>().enabled = false;
            server.GetComponent<UnitFeedback>().enabled = false;
            server.GetComponent<UnitOverheadFeedback>().enabled = false;
            loopbackClient = mine;
            loopbackServer = server;
            return server;
        }

        // 위치 동기화 대신 원본의 옆자리를 따라가고, 땅에 닿음과 앉음, 보는 위아래 각도를 동작에 넣는다. 서버 쪽 진짜 엠버는 접속 중에 모터와 시점이 꺼져 있어 내 엠버의 것을 본다.
        private void Follow(Mirrored pair)
        {
            var source = pair.Source.transform;
            var mover = pair.Source == loopbackServer && loopbackClient != null ? loopbackClient : pair.Source;
            var motor = mover.GetComponent<UnitMotorDriver>();
            pair.Replica.transform.SetPositionAndRotation(source.position + replicaOffset, source.rotation);
            pair.Replica.GetComponent<CharacterAnimationDriver>().SetRemotePose(motor.IsGrounded, motor.IsCrouched,
                mover.GetComponent<PlayerLook>().Pitch);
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
            replica.GetComponent<UnitMotorDriver>().enabled = false;
            var weapon = replica.GetComponent<PlayerWeapon>();
            source.GetComponent<PlayerWeapon>().Judged += verdict =>
            {
                if (weapon != null)
                {
                    weapon.ApplyVerdict(verdict);
                }
            };
            var kitDriver = replica.GetComponent<EmberKitDriver>();
            source.GetComponent<EmberKitDriver>().Happened += (skillEvent, target) =>
            {
                if (kitDriver != null)
                {
                    kitDriver.ApplyEvent(skillEvent, target);
                }
            };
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
            public EmberKitSnapshot SentSkills;
        }
    }
}
