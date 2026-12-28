using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Data;
using Game.Runtime;
using UnityEngine;

namespace Game.MatchFlow
{
    /// <summary>
    /// 엠버 플레이어 오브젝트를 한 판(MatchRunner)에 잇는 연결부. 규칙은 코어(EmberKit, Attack, Match)에 있다.
    /// 새 판이 만들어질 때마다(MatchRunner.MatchCreated) 오브젝트를 판의 플레이어 유닛에 잇고(UnitLink.Bind),
    /// 그 유닛으로 EmberKit을 새로 만들어 무기(PlayerWeapon.SetAttack)와 스킬(EmberKitDriver.Bind)에 넘긴다.
    /// 무기와 스킬이 같은 Attack(Hero.Attack)을 쓰므로 붉은 코 폭주와 방울 호령의 배율이 실제 사격과 재장전에 걸린다.
    /// 재시작하면 유닛과 EmberKit이 새것이라 게이지, 재사용 대기, 효과가 모두 처음부터다. 오브젝트도 출발 위치로 옮긴다.
    /// <para>
    /// 시간은 각자 한 곳에서만 흐른다.
    /// MatchRunner.LateUpdate → Match.Tick → UnitRegistry.Tick (자동 부활, 부활 직후 무적).
    /// EmberKitDriver.Update → EmberKit.Tick (스킬 재사용 대기·지속, 돌진). EmberKit.Tick은 Attack을 Tick하지 않는다.
    /// Attack.Tick (발사 간격, 재장전) → 내 캐릭터는 PlayerWeapon.Update, 남의 캐릭터는 무기를 켜지 않으므로 이 컴포넌트의 Update.
    /// </para>
    /// <para>
    /// 판이 진행 중이 아니면(시작 전 대기 중, 끝난 뒤) 이동 입력, 무기, 스킬 입력, EmberKitDriver를 끈다(스킬 시간도 멈춘다). 시점(PlayerLook)은 그대로 둔다.
    /// 판이 시작되면 켠다.
    /// </para>
    /// <para>
    /// HUD: 새 판마다 내 스킬 1, 스킬 2, 궁극기와 게이지의 뷰(CoreAbilitiesView, 이름은 kit 에셋의 Names)를 MatchViews.LocalAbilities에 넣는다(#212).
    /// Kit이 없는 판이나 파괴될 때는 자기가 넣은 뷰가 그대로 있으면 비운다.
    /// </para>
    /// <para>
    /// 어느 플레이어의 유닛에 붙는지(#295). 유닛을 지정받으면(AssignPlayer) 내 캐릭터가 아니어도 그 유닛에 붙어 체력, 무기, 스킬이 이어지고 시간이 흐른다.
    /// 내 캐릭터가 하나도 없는 헤드리스 서버도 같다. 재시작하면 같은 플레이어의 새 유닛에 다시 붙고, 플레이어가 빠지면(유닛 제거) 모두 놓는다.
    /// 지정받지 않았으면 내 캐릭터일 때만(PlayerLocality.IsLocalPlayer) 이 PC의 플레이어 유닛(MatchRunner.Player)에 붙는다(혼자 하는 판).
    /// 입력(이동, 스킬, 무기)과 HUD 뷰는 어느 쪽이든 내 캐릭터만 쓴다. 남의 캐릭터의 입력·무기 컴포넌트는 켜지 않는다
    /// (공유 입력 액션을 켜고 꺼서 내 입력까지 바뀌기 때문이다).
    /// 내 캐릭터에서 남의 캐릭터로 바뀌면, 지정받은 캐릭터는 유닛에 붙은 채 입력과 HUD만 놓고, 지정받지 않은 캐릭터는 모두 놓는다(Release).
    /// </para>
    /// <para>
    /// 판이 없는 PC(#194). 서버 쪽 캐릭터에서 CaptureSnapshot으로 꺼낸 값을 ApplySnapshot으로 받으면, 받은 값으로만 움직이는 복제 유닛
    /// (Unit.CreateReplica)에 붙는다. 표시(래그돌, 피격, 머리 위, 시점, 캡슐)는 유닛 이벤트를 듣던 그대로 움직인다.
    /// 스킬 상태는 CaptureSkills와 ApplySkills로 따로 오간다(#195, 요청과 돌진 보고는 EmberKitDriver).
    /// EmberKit은 만들지 않으므로 Kit과 Match는 null이다. 내 캐릭터면 HUD의 내 플레이어와 게이지를, 남의 캐릭터면 팀원 줄을 채운다.
    /// 진짜 유닛에 붙은 캐릭터는 받은 값을 무시한다.
    /// </para>
    /// <para>
    /// 팀원 줄(MatchViews.Teammates): 진짜든 복제든 유닛에 붙은 남의 캐릭터가 스스로 더하고, 놓으면 뺀다. 이름은 아직 비어 있다.
    /// </para>
    /// <para>
    /// 에디터에서는 플레이 중 kit·rifle 에셋의 값을 바꾸면 진행 중인 판에 바로 반영한다(#158, ApplyAssetChanges).
    /// 에셋의 Changed(에디터 전용)를 들을 때만 하고, 매 프레임 살피지 않는다. 빌드에는 이 연결이 없다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink), typeof(UnitMotorDriver), typeof(PlayerWeapon))]
    [RequireComponent(typeof(EmberKitDriver), typeof(PlayerLocality))]
    public sealed class EmberPlayer : MonoBehaviour
    {
        [Tooltip("한 판을 만드는 MatchRunner. 비우면 씬에서 찾는다.")]
        [SerializeField] private MatchRunner runner;

        [Tooltip("엠버 돌격소총 수치. Data/Attacks/EmberRifle.")]
        [SerializeField] private AttackDefinitionAsset rifle;

        [Tooltip("엠버 게이지와 스킬 수치. Data/Heroes/EmberKit.")]
        [SerializeField] private EmberKitAsset kit;

        // 씬이 AddAlly로 더한 아군. 방울 호령 대상 후보는 판의 플레이어 캐릭터 전원(MatchRunner.PlayerHeroes)에 이들을 더한 것이다.
        private readonly List<Hero> allies = new List<Hero>();

        // 지정받은 자리(AssignPlayer). 지정받지 않았으면 null. 재시작해도 그대로다.
        private MatchRunner.Seat assignedSeat;

        // 지금 붙어 있는 자리와 그 유닛. 붙어 있지 않으면 null. 복제 유닛이면 자리가 없다(boundSeat null, IsReplica).
        private MatchRunner.Seat boundSeat;
        private Unit boundUnit;

        // 지금 붙어 있는 유닛의 번호(PlayerSnapshot.UnitSerial). 진짜 유닛이면 붙을 때마다 하나 늘고, 복제면 받은 번호다.
        private int unitSerial;

        // 받은 값으로 움직이는 캐릭터인지(ApplySnapshot을 받음). 이 PC의 혼자 하는 판에 스스로 붙지 않는다.
        private bool replicated;

        // 복제일 때 이 캐릭터가 MatchViews에 넣는 뷰. 진짜 유닛의 내 플레이어 뷰는 MatchRunner가 넣는다.
        private ReplicaAbilitiesView replicaAbilities;
        private IUnitView replicaPlayerView;
        private EmberKitDefinition replicaKitDefinition;

        // 마지막으로 받은 스킬 상태(ApplySkills). 플레이어 상태와 따로 오므로 유닛보다 먼저 올 수 있다.
        private EmberKitSnapshot receivedSkills;
        private TeammateView teammateView;

        // 판이 진행 중이라 이 캐릭터의 시간이 흐르는지(SetActing).
        private bool acting;

        private MatchRunner attachedRunner;
        private UnitLink link;
        private UnitMotorDriver motor;
        private PlayerWeapon weapon;
        private EmberKitDriver kitDriver;
        private PlayerMoveInput moveInput;
        private PlayerSkillInput skillInput;
        private PlayerLocality locality;

        // 에셋 값이 범위를 벗어났다고 이미 경고했는지. 값이 다시 범위 안이 되면 지운다(ApplyAssetChanges).
        private bool kitAssetOutOfRange;
        private bool rifleAssetOutOfRange;

        // 이 컴포넌트가 MatchViews.LocalAbilities에 넣은 뷰. 바꾸거나 파괴될 때 그대로 있으면 비운다.
        private IAbilitiesView abilitiesView;

        /// <summary>지금 판의 엠버 스킬. 판에 붙기 전에는 null. HUD는 이것 대신 MatchViews.LocalAbilities로 게이지와 스킬 상태를 읽는다.</summary>
        public EmberKit Kit { get; private set; }

        /// <summary>지금 붙어 있는 판. 판에 붙기 전에는 null.</summary>
        public Match Match { get; private set; }

        /// <summary>지금 붙어 있는 플레이어 유닛(판이 없는 PC에서는 복제 유닛). 없으면 null. 재시작하면 새 유닛으로 바뀌므로 바깥은 기억해 두지 말고 여기서 읽는다.</summary>
        public Unit PlayerUnit => boundUnit;

        /// <summary>새 판에 붙거나 판에서 떨어져 Kit이 바뀌었다. 떨어졌거나 스킬 에셋이 없으면 Kit은 null이다.</summary>
        public event Action<EmberPlayer> KitChanged;

        /// <summary>
        /// 지금 판의 방울 호령 대상 후보에 플레이어가 아닌 아군 캐릭터를 더한다(플레이어 캐릭터는 이미 후보다). 더한 아군은 새 판마다 비워지므로(KitChanged 전),
        /// 씬은 KitChanged를 듣고 그 판의 아군을 다시 더한다. 지금은 시험 씬의 서 있는 아군이 쓴다.
        /// 후보에 더할 뿐이고 호령의 거리·편·생존 조건은 EmberKit이 정한다. 판의 접속 플레이어(패배 판정)와는 관계없다.
        /// Kit이 없으면(판에 붙기 전, 스킬 에셋 없음) 예외. 이미 후보인 Hero면 아무 일도 하지 않고 false.
        /// </summary>
        public bool AddAlly(Hero ally)
        {
            if (ally == null)
            {
                throw new ArgumentNullException(nameof(ally));
            }

            if (Kit == null)
            {
                throw new InvalidOperationException("판에 붙어 Kit이 있을 때만 아군을 더할 수 있다.");
            }

            if (allies.Contains(ally) || (attachedRunner != null && attachedRunner.PlayerHeroes.Contains(ally)))
            {
                return false;
            }

            allies.Add(ally);
            return true;
        }

        /// <summary>
        /// 이 캐릭터를 판의 플레이어로 지정한다. unit은 MatchRunner.AddPlayer가 돌려준 유닛이다. 바로 그 유닛에 붙고(출발 위치로 옮긴다),
        /// 재시작하면 같은 플레이어의 새 유닛에 스스로 다시 붙는다. 내 캐릭터인지(PlayerLocality)와 관계없고, 어느 쪽을 먼저 정해도 된다.
        /// 지금 판에 접속한 플레이어의 유닛이 아니면 예외. 이미 다른 캐릭터가 붙은 유닛이면 예외. 놓는 것은 MatchRunner.RemovePlayer.
        /// </summary>
        public void AssignPlayer(Unit unit)
        {
            if (unit == null)
            {
                throw new ArgumentNullException(nameof(unit));
            }

            var seat = attachedRunner != null ? attachedRunner.FindSeat(unit) : null;
            if (seat == null)
            {
                throw new ArgumentException("지금 판에 접속한 플레이어의 유닛이 아니다.", nameof(unit));
            }

            if (UnitLink.TryFind(unit, out var linked) && linked.gameObject != gameObject)
            {
                throw new InvalidOperationException("이미 '" + linked.name + "'이(가) 붙은 플레이어다.");
            }

            assignedSeat = seat;
            Refresh();
        }

        private void Awake()
        {
            ListenToLocality();
            var target = runner != null ? runner : FindAnyObjectByType<MatchRunner>();
            if (target == null)
            {
                return;
            }

            // 여기서는 듣기만 한다. 판에 잇는 일은 같은 오브젝트의 다른 컴포넌트(PlayerWeapon 등)의 Awake가 끝난 뒤에 한다.
            // 보통은 MatchRunner.Start가 판을 만들며 MatchCreated로 부른다.
            Subscribe(target);
        }

        private void Start()
        {
            // 판이 이미 있는데 아직 붙지 않았으면(판보다 나중에 만든 오브젝트) 지금 붙는다.
            if (attachedRunner != null)
            {
                Refresh();
            }
            else if (!replicated)
            {
                Debug.LogError("EmberPlayer: MatchRunner를 찾지 못했다.", this);
            }
        }

        private void Update()
        {
            ApplySkillMultipliers();
            BlockFireWhileCasting();
            TickWeapon(Time.deltaTime);
        }

        // 방울 호령을 시전하는 동안(누른 프레임부터 방울을 던질 때까지) 쏘지 못하게 한다(#321). 스킬 입력과 EmberKitDriver보다 늦고
        // 무기보다 먼저 돈다. 매 프레임 지금 값으로 맞추므로 시전이 끊기거나(쓰러짐, 거절) 유닛이 바뀌어도 막힌 채로 남지 않는다.
        private void BlockFireWhileCasting()
        {
            if (weapon != null)
            {
                weapon.FireBlocked = kitDriver.View != null && kitDriver.View.IsHornCallCasting;
            }
        }

        /// <summary>
        /// 남의 캐릭터의 Attack 시간을 흘리고, 서버면 그 플레이어의 PC가 보고한 사격을 처리한다(PlayerWeapon.TickRemote, #193).
        /// 내 캐릭터는 PlayerWeapon.Update가 흘리므로 여기서 하지 않는다(한 Attack은 한 곳에서만 Tick한다).
        /// Update가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.
        /// </summary>
        internal void TickWeapon(float deltaTime)
        {
            if (weapon != null && !IsLocalPlayer && !weapon.enabled)
            {
                weapon.TickRemote(deltaTime, acting);
            }
        }

        private void OnDestroy()
        {
            if (attachedRunner != null)
            {
                attachedRunner.MatchCreated -= OnMatchCreated;
            }

            if (locality != null)
            {
                locality.Changed -= OnLocalityChanged;
            }

#if UNITY_EDITOR
            StopListeningToAssets();
#endif
            LeaveSeat();
            SetAbilitiesView(null);
            SetTeammate(false);
        }

        // ---- 서버의 상태를 다른 PC에 보이기(#194) ----

        /// <summary>
        /// 서버 쪽: 이 캐릭터의 지금 상태를 보낼 값으로 꺼낸다. 판의 유닛에 붙어 있지 않으면 default(유닛 없음).
        /// 마지막으로 보낸 값과 EqualsExceptTime이 아닐 때만 보내면 된다. 늦게 들어온 사람에게는 보낸 값을 다시 쓰지 말고 새로 꺼내 보낸다
        /// (남은 무적 시간이 꺼낸 순간의 값이기 때문이다).
        /// </summary>
        public PlayerSnapshot CaptureSnapshot()
        {
            if (boundSeat == null)
            {
                return default;
            }

            var gauge = Kit?.Hero.Gauge;
            return new PlayerSnapshot(unitSerial, boundUnit.CaptureSnapshot(), gauge?.Current ?? 0, gauge?.Max ?? 0);
        }

        /// <summary>
        /// 클라 쪽: 서버에서 받은 상태를 이 캐릭터에 적용한다. 처음이거나 유닛 번호가 바뀌었으면(재시작) 새 복제 유닛에 붙고(이미 쓰러진 상태면 쓰러진 채로),
        /// 유닛이 없다는 값이면 유닛을 빼고 놓는다. 그 밖에는 바뀐 것만 이벤트로 알린다. 같은 값을 다시 받아도 된다.
        /// 위치는 바꾸지 않는다. 내 캐릭터인지(PlayerLocality)는 먼저 정해도 나중에 정해도 된다.
        /// 판의 진짜 유닛에 붙어 있으면 아무 일도 하지 않는다.
        /// </summary>
        public void ApplySnapshot(PlayerSnapshot snapshot)
        {
            if (boundSeat != null)
            {
                return;
            }

            replicated = true;
            ListenToLocality();
            CacheComponents();
            if (!snapshot.HasUnit || snapshot.Unit.Removed)
            {
                // 진짜 유닛이 빠질 때와 같은 길(Removed → Release)로 놓는다.
                boundUnit?.Remove();
                return;
            }

            if (boundUnit == null || snapshot.UnitSerial != unitSerial)
            {
                BindReplica(snapshot);
                return;
            }

            replicaAbilities?.SetGauge(snapshot.GaugeCurrent, snapshot.GaugeMax);
            link.ApplySnapshot(snapshot.Unit);
        }

        /// <summary>
        /// 서버 쪽: 이 캐릭터의 지금 스킬 상태를 보낼 값으로 꺼낸다(#195). 스킬이 없으면 default. 보내는 규칙은 CaptureSnapshot과 같다
        /// (마지막으로 보낸 값과 EqualsExceptTime이 아닐 때만 보내고, 늦게 들어온 사람에게는 새로 꺼내 보낸다).
        /// </summary>
        public EmberKitSnapshot CaptureSkills()
        {
            return boundSeat != null && Kit != null ? Kit.CaptureSnapshot(unitSerial, kitDriver.SettledRequest) : default;
        }

        /// <summary>
        /// 클라 쪽: 서버에서 받은 스킬 상태를 이 캐릭터에 적용한다(#195). 표시와 HUD, 무기 배율을 맞추고, 내 캐릭터면 이동 배율과
        /// 돌진에도 쓰인다. 배율은 받은 값을 그대로 넣는다(내가 쓴 폭주의 연사와 탄만 내 시간으로 켜고 끈다, #298). ApplySnapshot보다 먼저 와도 된다(그 유닛에 붙을 때 적용한다).
        /// 판의 진짜 유닛에 붙어 있으면 아무 일도 하지 않는다.
        /// </summary>
        public void ApplySkills(EmberKitSnapshot skills)
        {
            if (boundSeat != null)
            {
                return;
            }

            receivedSkills = skills;
            ApplyReceivedSkills();
        }

        private void ApplyReceivedSkills()
        {
            if (!IsReplica || !receivedSkills.HasKit || receivedSkills.UnitSerial != unitSerial || replicaKitDefinition == null)
            {
                return;
            }

            kitDriver.ApplyState(receivedSkills, replicaKitDefinition, motor, replicaAbilities);
            ApplySkillMultipliers();
        }

        // 복제 유닛의 무기 배율. 내 캐릭터의 폭주는 받은 값보다 먼저 시작하고 끝나므로(#298) 매 프레임, 무기가 쏘기 전에 맞춘다.
        private void ApplySkillMultipliers()
        {
            var attack = weapon != null ? weapon.Attack : null;
            if (IsReplica && attack != null && kitDriver.View is ReplicaEmberKitView skills)
            {
                attack.ReloadSpeedMultiplier = skills.State.ReloadSpeedMultiplier;
                attack.FireRateMultiplier = skills.FireRateMultiplier;
                attack.DamageMultiplier = skills.State.DamageMultiplier;
                attack.AmmoFreeCount = skills.AmmoFree ? 1 : 0;
            }
        }

        private void BindReplica(PlayerSnapshot snapshot)
        {
            LeaveSeat();
            SetAbilitiesView(null);
            kitDriver.Unbind();
            motor.SpeedMultiplier = 1f;

            // 최대 체력은 받은 값을 쓰고, 정의에서는 이동 수치만 쓴다. MatchRunner가 없는 씬이면 기본 이동 수치다.
            var definition = attachedRunner != null
                ? attachedRunner.CreatePlayerDefinition()
                : new UnitDefinition(Mathf.Max(1, snapshot.Unit.MaxHealth), removeOnDowned: false, autoRevive: false,
                    autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var position = transform.position;
            var unit = Unit.CreateReplica(definition, Team.Player,
                new System.Numerics.Vector3(position.x, position.y, position.z), snapshot.Unit);
            link.Bind(unit);
            boundUnit = unit;
            unitSerial = snapshot.UnitSerial;
            unit.Removed += OnPlayerRemoved;
            if (kit != null)
            {
                replicaAbilities = new ReplicaAbilitiesView(unit, kit.Names);
                replicaAbilities.SetGauge(snapshot.GaugeCurrent, snapshot.GaugeMax);
                try
                {
                    replicaKitDefinition = kit.ToDefinition();
                }
                catch (ArgumentException exception)
                {
                    replicaKitDefinition = null;
                    Debug.LogError("EmberPlayer: 에셋 값이 범위를 벗어났다. 스킬 없이 진행한다. " + exception.Message, this);
                }
            }

            ApplyReceivedSkills();

            RefreshReplica();
        }

        // 판 상태를 아직 받지 않으므로(#189) 복제 캐릭터는 늘 판이 진행 중인 것으로 보고, 내 캐릭터면 입력을 켠다.
        private void RefreshReplica()
        {
            SetActing(true);
            RefreshLocalViews();
        }

        private bool IsReplica => boundUnit != null && boundSeat == null;

        /// <summary>
        /// MatchRunner에 붙는다. 이후 새 판마다 다시 잇고, 판이 이미 있으면 바로 잇는다.
        /// 씬에서는 Awake·Start가 같은 일을 하므로 부르지 않는다(EditMode 테스트용).
        /// </summary>
        internal void Attach(MatchRunner target)
        {
            ListenToLocality();
            Subscribe(target);
            Refresh();
        }

        private void Subscribe(MatchRunner target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (attachedRunner != null)
            {
                attachedRunner.MatchCreated -= OnMatchCreated;
            }

            runner = target;
            attachedRunner = target;
            target.MatchCreated += OnMatchCreated;
        }

        // 내 캐릭터인지. PlayerLocality가 없으면(RequireComponent 이전에 만든 오브젝트) 내 캐릭터가 아니다.
        private bool IsLocalPlayer => locality != null && locality.IsLocalPlayer;

        private void ListenToLocality()
        {
            if (locality != null)
            {
                return;
            }

            locality = GetComponent<PlayerLocality>();
            if (locality != null)
            {
                locality.Changed += OnLocalityChanged;
            }
        }

        private void OnLocalityChanged(PlayerLocality changed)
        {
            if (IsReplica)
            {
                RefreshReplica();
                return;
            }

            // 붙을 곳이 없어졌으면 모두 놓고, 있으면 붙은 채(또는 새로 붙어) 입력과 HUD만 맞춘다.
            if (attachedRunner == null || !TryFindPlayer(out _, out _))
            {
                Release();
                return;
            }

            Refresh();
        }

        private void OnMatchCreated(MatchRunner createdBy)
        {
            ListenToLocality();
            Refresh();
        }

        // 붙을 자리와 판. 지정받은 자리가 먼저이고, 없으면 내 캐릭터일 때 이 PC의 플레이어 자리다(받은 값으로 움직이는 캐릭터는 빼고).
        private bool TryFindPlayer(out MatchRunner.Seat seat, out Match match)
        {
            if (assignedSeat != null && !attachedRunner.HasSeat(assignedSeat))
            {
                assignedSeat = null;
            }

            seat = assignedSeat ?? (IsLocalPlayer && !replicated ? attachedRunner.LocalSeat : null);
            match = attachedRunner.Waiting ?? attachedRunner.Current;
            return seat != null && match != null && seat.Unit != null && !seat.Unit.IsRemoved;
        }

        // 지금 붙어야 할 플레이어에 맞춘다. 이미 붙어 있으면 내 캐릭터인지에 따른 것(입력, HUD)만 맞춘다.
        private void Refresh()
        {
            if (!TryFindPlayer(out var seat, out var match))
            {
                if (IsReplica)
                {
                    RefreshReplica();
                }
                else if (boundUnit != null)
                {
                    Release();
                }

                return;
            }

            if (Match == match && ReferenceEquals(boundUnit, seat.Unit))
            {
                SetActing(match.State == MatchState.InProgress);
                RefreshLocalViews();
                return;
            }

            Bind(seat, match);
        }

        /// <summary>
        /// 플레이어로서 가졌던 것을 모두 놓는다(플레이어가 빠졌거나, 지정받지 않은 채 남의 캐릭터가 됐을 때). 유닛 연결(이 오브젝트가 더는
        /// Unit.Position을 쓰지 않는다), Kit과 스킬 연결, 자기가 넣은 HUD 뷰, 판 상태 구독, 에셋 변경 듣기를 풀고 입력·무기·스킬 시간을 끈다.
        /// MatchRunner 구독은 남긴다(다시 붙을 플레이어가 생기면 붙는다). 붙어 있지 않았으면 입력만 끈다.
        /// </summary>
        private void Release()
        {
            CacheComponents();
            SetActing(false);
            LeaveSeat();
#if UNITY_EDITOR
            StopListeningToAssets();
#endif
            var hadKit = Kit != null;
            link.Unbind();
            kitDriver.Unbind();
            motor.SpeedMultiplier = 1f;
            allies.Clear();
            Kit = null;
            SetAbilitiesView(null);
            SetTeammate(false);
            if (hadKit)
            {
                KitChanged?.Invoke(this);
            }
        }

        private void Bind(MatchRunner.Seat seat, Match match)
        {
            CacheComponents();
            LeaveSeat();

            // 잇기 전에 오브젝트를 유닛의 출발 위치로 옮긴다. Bind는 오브젝트 위치를 유닛에 쓰기 때문이다.
            // 스킬 에셋이 없어도 이동과 무기(PlayerWeapon이 스스로 만든 Attack)는 쓸 수 있게 먼저 잇는다.
            var player = seat.Unit;
            Teleport(player.Position);
            link.Bind(player);
            boundSeat = seat;
            boundUnit = player;
            unitSerial++;
            player.Removed += OnPlayerRemoved;
            Match = match;
            match.StateChanged += OnMatchStateChanged;

            var newKit = CreateKit(match, player);
#if UNITY_EDITOR
            ListenToAssets();
#endif
            if (newKit != null)
            {
                weapon.SetAttack(newKit.Hero.Attack);
                kitDriver.UnitSerial = unitSerial;
                kitDriver.Bind(newKit, motor);
            }
            else
            {
                // 이전 판의 스킬이 남지 않게 비우고, 이전 스킬이 걸어 둔 이동 속도 배율도 되돌린다.
                kitDriver.Unbind();
                motor.SpeedMultiplier = 1f;
            }

            Kit = newKit;
            seat.Hero = newKit?.Hero;
            SetAbilitiesView(null);
            RefreshLocalViews();
            SetActing(match.State == MatchState.InProgress);
            KitChanged?.Invoke(this);
        }

        // HUD가 보는 내 플레이어와 내 스킬은 내 캐릭터일 때만 이 캐릭터의 것이고, 남의 캐릭터면 팀원 줄에 든다.
        private void RefreshLocalViews()
        {
            SetTeammate(!IsLocalPlayer);
            if (!IsLocalPlayer)
            {
                attachedRunner?.ReleaseLocalSeat(boundSeat);
                SetReplicaPlayerView(null);
                SetAbilitiesView(null);
                return;
            }

            if (IsReplica)
            {
                SetReplicaPlayerView(link.View);
                SetAbilitiesView(replicaAbilities);
                return;
            }

            attachedRunner.ClaimLocalSeat(boundSeat);
            if (abilitiesView == null && Kit != null && kit != null)
            {
                SetAbilitiesView(new CoreAbilitiesView(Kit.Hero, kit.Names));
            }
        }

        // 복제인 내 캐릭터의 HUD 뷰를 바꾼다. 다른 곳이 넣은 뷰는 비우지 않는다(SetAbilitiesView와 같다).
        private void SetReplicaPlayerView(IUnitView view)
        {
            if (replicaPlayerView != null && ReferenceEquals(MatchViews.LocalPlayer, replicaPlayerView))
            {
                MatchViews.LocalPlayer = null;
            }

            replicaPlayerView = view;
            if (view != null)
            {
                MatchViews.LocalPlayer = view;
            }
        }

        // 팀원 줄에 이 캐릭터를 더하거나 뺀다. 같은 뷰를 계속 쓰므로 재시작해도 줄의 순서가 바뀌지 않는다.
        private void SetTeammate(bool listed)
        {
            var current = MatchViews.Teammates;
            if (listed == (teammateView != null && current.Contains(teammateView)))
            {
                return;
            }

            teammateView ??= new TeammateView(link);
            MatchViews.Teammates = listed
                ? current.Append(teammateView).ToArray()
                : current.Where(view => !ReferenceEquals(view, teammateView)).ToArray();
        }

        // 이름은 접속 작업에서 온다. 비어 있으면 HUD가 기본 이름을 보인다.
        private sealed class TeammateView : ITeammateView
        {
            private readonly UnitLink link;

            public TeammateView(UnitLink link)
            {
                this.link = link;
            }

            public string Name => string.Empty;

            public IUnitView Unit => link.View;
        }

        private void OnPlayerRemoved(Unit unit)
        {
            if (ReferenceEquals(unit, boundUnit))
            {
                Release();
            }
        }

        /// <summary>이 판의 EmberKit을 만든다. 에셋이 비었거나 값이 범위를 벗어나면 로그를 남기고 null.</summary>
        private EmberKit CreateKit(Match match, Unit player)
        {
            allies.Clear();
            if (rifle == null || kit == null)
            {
                Debug.LogError("EmberPlayer: rifle 또는 kit 에셋이 비어 있다. 스킬 없이 진행한다.", this);
                return null;
            }

            AttackDefinition rifleDefinition;
            EmberKitDefinition kitDefinition;
            try
            {
                rifleDefinition = rifle.ToDefinition();
                kitDefinition = kit.ToDefinition();
            }
            catch (ArgumentException exception)
            {
                Debug.LogError("EmberPlayer: 에셋 값이 범위를 벗어났다. 스킬 없이 진행한다. " + exception.Message, this);
                return null;
            }

            return new EmberKit(match.Registry, player, rifleDefinition, kitDefinition,
                () => attachedRunner.PlayerHeroes.Concat(allies));
        }

        /// <summary>
        /// kit·rifle 에셋의 지금 값을 진행 중인 판의 Kit에 바꿔 끼운다(EmberKit.SetDefinition, Attack.SetDefinition). Kit을 새로 만들지 않으므로
        /// 체력, 게이지, 재사용 대기, 켜져 있는 효과, 끌고 가는 적은 그대로다. 언제부터 새 값인지는 두 SetDefinition의 설명.
        /// 값이 범위를 벗어난 에셋은(인스펙터에 치는 도중의 값 등) 건너뛰어 직전에 반영한 값이 남는다. 경고는 벗어난 동안 한 번만 남긴다.
        /// Kit이 없으면(판에 붙기 전, 에셋 없이 시작한 판) 아무 일도 하지 않는다. 에디터에서는 에셋의 Changed가 부른다.
        /// </summary>
        internal void ApplyAssetChanges()
        {
            if (Kit == null)
            {
                return;
            }

            if (kit != null)
            {
                try
                {
                    Kit.SetDefinition(kit.ToDefinition());
                    kitAssetOutOfRange = false;
                }
                catch (ArgumentException exception)
                {
                    WarnOutOfRange(ref kitAssetOutOfRange, kit, exception);
                }
            }

            if (rifle != null)
            {
                try
                {
                    Kit.Hero.Attack.SetDefinition(rifle.ToDefinition());
                    rifleAssetOutOfRange = false;
                }
                catch (ArgumentException exception)
                {
                    WarnOutOfRange(ref rifleAssetOutOfRange, rifle, exception);
                }
            }
        }

        private void WarnOutOfRange(ref bool warned, UnityEngine.Object asset, ArgumentException exception)
        {
            if (warned)
            {
                return;
            }

            warned = true;
            Debug.LogWarning("EmberPlayer: " + asset.name + " 값이 범위를 벗어나 직전 값을 유지한다. " + exception.Message, this);
        }

#if UNITY_EDITOR
        // 지금 듣고 있는 에셋. 판을 새로 만들 때마다 인스펙터에 지정된 에셋으로 다시 맞춘다.
        private EmberKitAsset listenedKit;
        private AttackDefinitionAsset listenedRifle;

        private void ListenToAssets()
        {
            StopListeningToAssets();
            listenedKit = kit;
            listenedRifle = rifle;
            if (listenedKit != null)
            {
                listenedKit.Changed += OnAssetChanged;
            }

            if (listenedRifle != null)
            {
                listenedRifle.Changed += OnAssetChanged;
            }
        }

        private void StopListeningToAssets()
        {
            if (listenedKit != null)
            {
                listenedKit.Changed -= OnAssetChanged;
            }

            if (listenedRifle != null)
            {
                listenedRifle.Changed -= OnAssetChanged;
            }

            listenedKit = null;
            listenedRifle = null;
        }

        private void OnAssetChanged()
        {
            // OnDestroy가 불리지 않고 없어진 경우(에디트 모드)에도 에셋에 연결이 남지 않게 한다.
            if (this == null)
            {
                StopListeningToAssets();
                return;
            }

            ApplyAssetChanges();
        }
#endif

        // 내 스킬 뷰를 바꾼다. 이전에 넣은 뷰가 MatchViews에 그대로 있을 때만 비우거나 바꾼다(다른 곳이 넣은 뷰는 두고, 새 뷰는 넣는다).
        private void SetAbilitiesView(IAbilitiesView view)
        {
            if (abilitiesView != null && ReferenceEquals(MatchViews.LocalAbilities, abilitiesView))
            {
                MatchViews.LocalAbilities = null;
            }

            abilitiesView = view;
            if (view != null)
            {
                MatchViews.LocalAbilities = view;
            }
        }

        private void OnMatchStateChanged(Match changed, MatchState state)
        {
            // 알림은 이전 상태일 수 있어(Match.StateChanged 설명) 인자가 아니라 지금 상태로 정한다.
            if (changed == Match)
            {
                SetActing(changed.State == MatchState.InProgress);
            }
        }

        // 붙어 있던 자리(복제면 유닛)와 판의 구독을 놓는다. 오브젝트의 연결(UnitLink, Kit)은 부르는 쪽이 푼다.
        private void LeaveSeat()
        {
            if (Match != null)
            {
                Match.StateChanged -= OnMatchStateChanged;
            }

            Match = null;
            if (boundUnit != null)
            {
                boundUnit.Removed -= OnPlayerRemoved;
            }

            if (boundSeat != null)
            {
                boundSeat.Hero = null;
                attachedRunner.ReleaseLocalSeat(boundSeat);
            }

            SetReplicaPlayerView(null);
            replicaAbilities = null;

            boundUnit = null;
            boundSeat = null;
        }

        /// <summary>
        /// 판이 진행 중인지에 맞춰 스킬 시간, 남의 캐릭터의 무기 시간(Update), 이동 입력, 무기, 스킬 입력을 켜거나 끈다.
        /// 시점은 건드리지 않는다. 입력과 무기는 내 캐릭터일 때만 켠다.
        /// </summary>
        private void SetActing(bool actingNow)
        {
            acting = actingNow;
            var inputEnabled = actingNow && IsLocalPlayer;
            if (moveInput != null)
            {
                moveInput.enabled = inputEnabled;
            }

            if (skillInput != null)
            {
                skillInput.enabled = inputEnabled;
            }

            weapon.enabled = inputEnabled;
            kitDriver.enabled = actingNow;
        }

        private void Teleport(System.Numerics.Vector3 position)
        {
            // CharacterController가 켜져 있으면 transform을 직접 옮겨도 이전 위치로 되돌릴 수 있어 잠깐 끈다.
            var controller = GetComponent<CharacterController>();
            var controllerWasEnabled = controller != null && controller.enabled;
            if (controllerWasEnabled)
            {
                controller.enabled = false;
            }

            transform.position = new Vector3(position.X, position.Y, position.Z);

            if (controllerWasEnabled)
            {
                controller.enabled = true;
            }

            motor.ResetMotion();
        }

        // Awake가 불리지 않는 경우(에디트 모드 테스트)에도 쓸 수 있게 판에 붙을 때 찾는다.
        private void CacheComponents()
        {
            if (link != null)
            {
                return;
            }

            link = GetComponent<UnitLink>();
            motor = GetComponent<UnitMotorDriver>();
            weapon = GetComponent<PlayerWeapon>();
            kitDriver = GetComponent<EmberKitDriver>();
            moveInput = GetComponent<PlayerMoveInput>();
            skillInput = GetComponent<PlayerSkillInput>();
        }
    }
}
