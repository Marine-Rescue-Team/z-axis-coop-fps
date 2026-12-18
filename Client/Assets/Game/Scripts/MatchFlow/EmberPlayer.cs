using System;
using System.Collections.Generic;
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
    /// PlayerWeapon.Update → Attack.Tick (발사 간격, 재장전).
    /// </para>
    /// <para>
    /// 판이 끝나면(Match.IsEnded) 이동 입력, 무기, 스킬 입력, EmberKitDriver를 끈다(스킬 시간도 멈춘다). 시점(PlayerLook)은 그대로 둔다.
    /// 새 판이 만들어지면 다시 켠다.
    /// </para>
    /// <para>
    /// HUD: 새 판마다 내 스킬 1, 스킬 2, 궁극기와 게이지의 뷰(CoreAbilitiesView, 이름은 kit 에셋의 Names)를 MatchViews.LocalAbilities에 넣는다(#212).
    /// Kit이 없는 판이나 파괴될 때는 자기가 넣은 뷰가 그대로 있으면 비운다.
    /// </para>
    /// <para>
    /// 내 캐릭터만(PlayerLocality.IsLocalPlayer) 판의 플레이어 유닛(MatchRunner.Player, 이 PC의 플레이어)에 붙는다. 남의 캐릭터는 판에 붙지 않고
    /// 이동·스킬 입력과 무기도 켜지 않는다(그 유닛은 나중에 네트워크가 정한다). 첫 프레임 뒤에 내 캐릭터가 되면 그때 붙는다.
    /// 내 캐릭터에서 남의 캐릭터로 바뀌면 내 캐릭터로서 가졌던 것을 모두 놓는다(ReleaseLocalPlayer): 유닛 연결, Kit, 자기가 넣은 HUD 뷰,
    /// 판 상태 구독, 입력·무기·스킬 시간. 그래서 A를 내려놓고 B를 내 캐릭터로 정하면 B가 판에 붙고 A는 아무것도 하지 않는다.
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

        // 방울 호령 대상 후보(이 판의 플레이어 캐릭터들). M1은 혼자라 엠버 하나에, 씬이 AddAlly로 더한 아군이 붙는다.
        private readonly List<Hero> heroes = new List<Hero>();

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

        /// <summary>새 판에 붙어 Kit이 바뀌었다. 스킬 에셋이 없으면 Kit은 null로 바뀐다.</summary>
        public event Action<EmberPlayer> KitChanged;

        /// <summary>
        /// 지금 판의 방울 호령 대상 후보에 아군 캐릭터를 더한다. 후보는 새 판마다 엠버 하나로 비워지므로(KitChanged 전),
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

            if (heroes.Contains(ally))
            {
                return false;
            }

            heroes.Add(ally);
            return true;
        }

        private void Awake()
        {
            ListenToLocality();
            var target = runner != null ? runner : FindAnyObjectByType<MatchRunner>();
            if (target == null)
            {
                Debug.LogError("EmberPlayer: MatchRunner를 찾지 못했다.", this);
                return;
            }

            // 여기서는 듣기만 한다. 판에 잇는 일은 같은 오브젝트의 다른 컴포넌트(PlayerWeapon 등)의 Awake가 끝난 뒤에 한다.
            // 보통은 MatchRunner.Start가 판을 만들며 MatchCreated로 부른다.
            Subscribe(target);
        }

        private void Start()
        {
            // 판이 이미 있는데 아직 붙지 않았으면(판보다 나중에 만든 오브젝트) 지금 붙는다.
            if (attachedRunner != null && attachedRunner.Current != null && Match != attachedRunner.Current)
            {
                OnMatchCreated(attachedRunner);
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
            DetachMatch();
            SetAbilitiesView(null);
        }

        /// <summary>
        /// MatchRunner에 붙는다. 이후 새 판마다 다시 잇고, 판이 이미 있으면 바로 잇는다.
        /// 씬에서는 Awake·Start가 같은 일을 하므로 부르지 않는다(EditMode 테스트용).
        /// </summary>
        internal void Attach(MatchRunner target)
        {
            ListenToLocality();
            Subscribe(target);
            if (target.Current != null)
            {
                OnMatchCreated(target);
            }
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
            if (!IsLocalPlayer)
            {
                ReleaseLocalPlayer();
                return;
            }

            if (attachedRunner != null && attachedRunner.Current != null && Match != attachedRunner.Current)
            {
                OnMatchCreated(attachedRunner);
                return;
            }

            CacheComponents();
            SetActionInputEnabled(Match != null && !Match.IsEnded);
        }

        /// <summary>
        /// 내 캐릭터로서 가졌던 것을 모두 놓는다(남의 캐릭터가 됐을 때). 판의 플레이어 유닛 연결(이 오브젝트가 더는 Unit.Position을 쓰지 않는다),
        /// Kit과 스킬 연결, 자기가 넣은 HUD 뷰, 판 상태 구독, 에셋 변경 듣기를 풀고 입력·무기·스킬 시간을 끈다. MatchRunner 구독은 남긴다
        /// (다시 내 캐릭터가 되면 그 판에 붙는다). 붙어 있지 않았으면 입력만 끈다.
        /// </summary>
        private void ReleaseLocalPlayer()
        {
            CacheComponents();
            SetActionInputEnabled(false);
            DetachMatch();
#if UNITY_EDITOR
            StopListeningToAssets();
#endif
            var hadKit = Kit != null;
            link.Unbind();
            kitDriver.Unbind();
            motor.SpeedMultiplier = 1f;
            heroes.Clear();
            Kit = null;
            SetAbilitiesView(null);
            if (hadKit)
            {
                KitChanged?.Invoke(this);
            }
        }

        private void OnMatchCreated(MatchRunner createdBy)
        {
            var match = createdBy.Current;
            var player = createdBy.Player;
            if (match == null || player == null)
            {
                return;
            }

            // 판의 플레이어 유닛은 이 PC의 플레이어 것이다. 남의 캐릭터는 붙지 않는다.
            ListenToLocality();
            if (!IsLocalPlayer)
            {
                return;
            }

            CacheComponents();
            DetachMatch();

            // 잇기 전에 오브젝트를 유닛의 출발 위치로 옮긴다. Bind는 오브젝트 위치를 유닛에 쓰기 때문이다.
            // 스킬 에셋이 없어도 이동과 무기(PlayerWeapon이 스스로 만든 Attack)는 쓸 수 있게 먼저 잇는다.
            Teleport(player.Position);
            link.Bind(player);
            Match = match;
            match.StateChanged += OnMatchStateChanged;

            var newKit = CreateKit(match, player);
#if UNITY_EDITOR
            ListenToAssets();
#endif
            if (newKit != null)
            {
                weapon.SetAttack(newKit.Hero.Attack);
                kitDriver.Bind(newKit, motor);
            }
            else
            {
                // 이전 판의 스킬이 남지 않게 비우고, 이전 스킬이 걸어 둔 이동 속도 배율도 되돌린다.
                kitDriver.Unbind();
                motor.SpeedMultiplier = 1f;
            }

            Kit = newKit;
            SetAbilitiesView(newKit != null ? new CoreAbilitiesView(newKit.Hero, kit.Names) : null);
            SetActionInputEnabled(!match.IsEnded);
            KitChanged?.Invoke(this);
        }

        /// <summary>이 판의 EmberKit을 만든다. 에셋이 비었거나 값이 범위를 벗어나면 로그를 남기고 null.</summary>
        private EmberKit CreateKit(Match match, Unit player)
        {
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

            heroes.Clear();
            var newKit = new EmberKit(match.Registry, player, rifleDefinition, kitDefinition, () => heroes);
            heroes.Add(newKit.Hero);
            return newKit;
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
                SetActionInputEnabled(!changed.IsEnded);
            }
        }

        private void DetachMatch()
        {
            if (Match != null)
            {
                Match.StateChanged -= OnMatchStateChanged;
            }

            Match = null;
        }

        /// <summary>이동 입력, 무기, 스킬 입력, 스킬 시간을 켜거나 끈다. 시점은 건드리지 않는다. 입력과 무기는 내 캐릭터일 때만 켠다.</summary>
        private void SetActionInputEnabled(bool enabledNow)
        {
            var inputEnabled = enabledNow && IsLocalPlayer;
            if (moveInput != null)
            {
                moveInput.enabled = inputEnabled;
            }

            if (skillInput != null)
            {
                skillInput.enabled = inputEnabled;
            }

            weapon.enabled = inputEnabled;
            kitDriver.enabled = enabledNow;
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
