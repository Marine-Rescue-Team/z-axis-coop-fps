using System;
using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using NumericsVector3 = System.Numerics.Vector3;

namespace Game.MatchFlow
{
    /// <summary>
    /// 씬에서 한 판(Match)을 만들고 시간을 흘리는 얇은 계층. 판정은 모두 Match가 한다.
    /// 재시작은 Match를 새로 만드는 것이다. 이전 Match는 버리고, 화면 쪽은 MatchCreated를 듣고 새 판에 다시 붙는다.
    /// 시간: LateUpdate에서 Match.Tick을 부르고, Match.Tick이 UnitRegistry.Tick(자동 부활, 부활 직후 무적)을 부른다.
    /// 판이 끝나면 Match.Tick은 아무 일도 하지 않는다.
    /// 새 판마다 씬의 파괴 가능한 물체(켜져 있는 DestructibleLink 모두)를 새 Destructible로 되살린다(ResetNew).
    /// 새 판마다 HUD가 읽을 내 플레이어, 거점, 라운드 진행(계획이 없으면 null)의 뷰를 MatchViews에 넣고, 파괴될 때 자기가 넣은 뷰가 그대로 있으면 비운다.
    /// 판 계획(plan)이 있으면 새 판마다 1라운드부터 시작하는 RoundFlow를 만들어 그 판의 승리 조건으로 넘긴다(Rounds).
    /// RoundFlow의 시간은 적을 내보내는 쪽(WaveSpawner)이 흘린다. 계획이 없으면 승리하지 않는 판이다.
    /// 인원별 보정(#197): 판을 시작하는 순간의 접속 인원(StartingPlayerCount)으로 RoundFlow를 만들어 보정을 한 번 정한다.
    /// 개발용으로 인스펙터에서 인원수를 바꿀 수 있다.
    /// <para>
    /// 플레이어 여러 명(#295). 기본(AutoStart)은 씬이 시작될 때 한 명으로 판을 만들어 바로 시작한다. 바깥(서버)이 판을 여는 순서:
    /// AutoStart를 끈다(이 컴포넌트의 Start 전) → OpenMatch(대기 중인 판) → 접속마다 AddPlayer로 받은 유닛을 캐릭터에 지정(EmberPlayer.AssignPlayer)
    /// → StartMatch → 재시작은 Restart(남아 있는 플레이어 전원이 새 유닛으로 이어진다). 시작 전에 나가면 RemovePlayer.
    /// 진행 중에 접속이 끊기면 아무것도 부르지 않고 캐릭터 오브젝트와 유닛을 남긴다. 입력이 없는 플레이어로 서서 그대로 맞고, 쓰러지고, 부활하고,
    /// 스킬과 무기의 시간도 흐른다. 재접속하면 그 캐릭터를 다시 맡긴다.
    /// 재시작하면 유닛이 새것이 되므로 바깥은 Unit을 기억해 두지 말고 캐릭터의 PlayerUnit에서 읽는다.
    /// </para>
    /// 결과 화면(#202): 새 판마다 판 상태 뷰(MatchViews.Match)와 버튼 요청(MatchViews.Requests, 이 컴포넌트)도 넣는다.
    /// 재시작은 패배로 끝난 판에서만(MatchRestartInput과 같은 조건), 메인으로는 mainSceneName이 있을 때만 된다.
    /// 멀티플레이에서는 클라의 네트워크 쪽이 서버에 요청하는 IMatchRequests를 대신 넣는다.
    /// </summary>
    public sealed class MatchRunner : MonoBehaviour, IMatchRequests
    {
        [Tooltip("거점(창고 문) 최대 체력. 임시 값 2500.")]
        [SerializeField, Min(1)] private int baseDurability = 2500;

        [Tooltip("거점 오브젝트. 지정하면 새 판마다 그 판의 거점(Match.Base)에 잇는다. 비우면 잇지 않는다.")]
        [SerializeField] private GateLink baseLink;

        [Tooltip("한 판의 라운드 계획(라운드별 웨이브 구성과 보스). 지정하면 최종전(마지막 라운드)의 보스 구간이 끝나면 승리한다. " +
            "비우면 라운드 진행과 승리가 없다(개발 씬).")]
        [SerializeField] private MatchPlanAsset plan;

        [Tooltip("개발용. 인원별 보정(적 수, 보스 체력)에 쓸 판 시작 인원수(1~3). 0이면 시작하는 순간의 접속 인원. " +
            "새 판(재시작)부터 적용된다.")]
        [SerializeField, Range(0, PlayerCountScaling.FullPlayerCount)] private int playerCountOverride;

        [Tooltip("결과 화면의 '메인으로' 버튼이 불러올 씬 이름(빌드 설정에 있어야 한다). 비우면 버튼이 보이지 않는다. " +
            "메인 화면(접속 화면, #201)이 생기면 그 씬 이름을 넣는다.")]
        [SerializeField] private string mainSceneName = "";

        [Tooltip("켜면 씬이 시작될 때 한 명으로 판을 만들어 바로 시작한다(혼자 하는 판). " +
            "끄면 바깥에서 OpenMatch, AddPlayer, StartMatch를 부를 때까지 판이 없다.")]
        [SerializeField] private bool autoStart = true;

        [Header("플레이어")]
        [Tooltip("플레이어 유닛 데이터(엠버는 Data/Heroes/Ember). 지정하면 아래의 체력·부활 값 대신 이 에셋을 쓴다. 비우면 아래 값으로 만든다.")]
        [SerializeField] private UnitDefinitionAsset playerDefinition;

        [SerializeField, Min(1)] private int playerMaxHealth = 100;

        [Tooltip("쓰러진 뒤 팀 부활 지점에서 자동 부활하기까지의 초.")]
        [SerializeField, Min(0f)] private float playerReviveDelay = 10f;

        [Tooltip("부활 시 체력. 최대 체력에 대한 비율.")]
        [SerializeField, Range(0.01f, 1f)] private float playerReviveHealthRatio = 1f;

        [Tooltip("부활 직후 피해를 받지 않는 초. 기획서의 3초.")]
        [SerializeField, Min(0f)] private float playerReviveInvincibleDuration = 3f;

        [Tooltip("첫 플레이어의 출발 위치. 둘째부터는 여기서 X축으로 좌우 번갈아 playerSpawnSpacing씩 떨어져 선다.")]
        [SerializeField] private Vector3 playerSpawnPosition = new Vector3(0f, 0f, 10f);

        [Tooltip("플레이어끼리의 출발 위치 간격, m. 몸이 겹치지 않게 1m 이상.")]
        [SerializeField, Min(1f)] private float playerSpawnSpacing = 1.5f;

        [Tooltip("플레이어 팀 부활 지점(거점 앞).")]
        [SerializeField] private Vector3 playerRevivePoint = Vector3.zero;

        // 판에 넣은 플레이어들, 넣은 순서. 재시작해도 남고 Unit만 새것으로 바뀐다. 빠지면(RemovePlayer, 유닛 제거) 없어진다.
        private readonly List<Seat> seats = new List<Seat>();

        // 혼자 하는 판이 스스로 넣은 플레이어. 바깥에서 연 판이면 null.
        private Seat soloSeat;

        // 자리를 지정받은 캐릭터 가운데 이 PC의 것. 없으면 null.
        private Seat localSeat;

        // 바깥에서 OpenMatch로 판을 열었는지. 그 뒤로는 재시작해도 플레이어를 스스로 넣지 않는다.
        private bool openedExternally;

        // 대기 중인 판의 승리 조건. 시작할 때 라운드 진행을 넣는다.
        private RoundVictory waitingVictory;
        private int startingPlayerCount;

        /// <summary>시작한 지금 판(끝난 뒤에도 새 판 전까지 그대로). 시작 전과 대기 중에는 null이다. 대기 중인 판은 Waiting.</summary>
        public Match Current { get; private set; }

        /// <summary>OpenMatch로 열어 아직 시작하지 않은 판. 없으면 null.</summary>
        public Match Waiting { get; private set; }

        /// <summary>씬이 시작될 때 한 명으로 바로 시작할지. 바꾸려면 이 컴포넌트의 Start 전에(다른 오브젝트의 Awake, SceneManager.sceneLoaded) 바꾼다.</summary>
        public bool AutoStart
        {
            get => autoStart;
            set => autoStart = value;
        }

        /// <summary>
        /// 지금 판의 라운드 진행(라운드 번호, 구간, 보스). 판 계획이 없거나 읽을 수 없으면 null.
        /// 새 판마다 새것이며 MatchCreated 전에 바뀐다. 화면은 여기서 지금 라운드와 구간을 읽는다.
        /// </summary>
        public RoundFlow Rounds { get; private set; }

        /// <summary>
        /// 판을 시작할 때의 인원수. 인원별 보정을 정하는 값이며 판 중간에 사람이 빠져도 바뀌지 않는다.
        /// 인스펙터의 개발용 값이 있으면 그 값, 없으면 시작하는 순간의 접속 인원이다. 보정이 1~3명만 다루므로 그 범위로 맞춘다.
        /// 시작한 판이 없으면 지금 시작할 때 쓸 값이다.
        /// </summary>
        public int StartingPlayerCount => Current != null ? startingPlayerCount : CountForScaling();

        /// <summary>인스펙터에서 지정한 판 계획. 없으면 null.</summary>
        public MatchPlanAsset Plan => plan;

        /// <summary>
        /// 이 PC의 플레이어 유닛. 혼자 하는 판이면 그 한 명이다. 바깥에서 연 판이면 이 PC의 캐릭터에 지정한 유닛이고,
        /// 이 PC의 캐릭터가 없으면(헤드리스 서버) null.
        /// </summary>
        public Unit Player => LocalSeat?.Unit;

        /// <summary>Player의 자리. 없으면 null.</summary>
        internal Seat LocalSeat => localSeat ?? soloSeat;

        /// <summary>
        /// 거점 오브젝트(인스펙터의 baseLink). 지정하지 않았으면 null. 적이 거점의 위치와 콜라이더를 찾을 때 쓴다.
        /// 지정돼 있으면 새 판마다 그 판의 거점(Current.Base)에 이어져 있다.
        /// </summary>
        public GateLink BaseLink => baseLink;

        /// <summary>판을 시작한 직후 불린다. 처음 판과 재시작한 판 모두에서 불린다. 대기 중인 판을 열 때(OpenMatch)는 불리지 않는다.</summary>
        public event Action<MatchRunner> MatchCreated;

        // 이 컴포넌트가 MatchViews에 넣은 뷰. 파괴될 때 그대로 있으면 비운다.
        private IUnitView playerView;
        private Unit viewedPlayer;
        private IGateView baseView;
        private IRoundView roundView;
        private IMatchStateView matchView;

        private void Start()
        {
            // 다른 쪽이 먼저 판을 열었거나 시작했으면 그대로 둔다.
            if (autoStart && Waiting == null && Current == null)
            {
                Restart();
            }
        }

        private void OnDestroy()
        {
            // 이 뒤에 파괴되는 캐릭터가 자리를 놓아도 내 플레이어 뷰를 다시 넣지 않게 한다.
            soloSeat = null;
            localSeat = null;
            ClearViews();
        }

        // 이 컴포넌트가 넣은 뷰가 그대로 있으면 비운다.
        private void ClearViews()
        {
            if (playerView != null && ReferenceEquals(MatchViews.LocalPlayer, playerView))
            {
                MatchViews.LocalPlayer = null;
            }

            playerView = null;
            viewedPlayer = null;

            if (baseView != null && ReferenceEquals(MatchViews.Base, baseView))
            {
                MatchViews.Base = null;
            }

            if (roundView != null && ReferenceEquals(MatchViews.Rounds, roundView))
            {
                MatchViews.Rounds = null;
            }

            if (matchView != null && ReferenceEquals(MatchViews.Match, matchView))
            {
                MatchViews.Match = null;
            }

            if (ReferenceEquals(MatchViews.Requests, this))
            {
                MatchViews.Requests = null;
            }
        }

        // Update에서 일어난 피해 처리 뒤에 Tick을 불러, 같은 프레임의 승리와 패배가 겹치면 패배가 되게 한다.
        // 다른 스크립트가 자기 LateUpdate에서 피해를 주면 그 피해는 이 Tick보다 늦을 수 있다(실행 순서는 정하지 않았다).
        private void LateUpdate()
        {
            Current?.Tick(Time.deltaTime);
        }

        /// <summary>
        /// 플레이어가 없는 새 판을 대기 상태로 열고 돌려준다. 이전 판은 버리고 그 판의 플레이어는 모두 뺀다(캐릭터의 연결도 풀린다).
        /// 이어서 AddPlayer로 플레이어를 넣고 StartMatch로 시작한다.
        /// 끝난 판이나 새로 연 씬에서 부른다. 이전 판의 적은 새 판이 시작될 때(MatchCreated) 치워지므로,
        /// 진행 중인 판에서 부르면 이전 판의 웨이브가 StartMatch까지 계속 돈다.
        /// </summary>
        public Match OpenMatch()
        {
            var previous = Waiting ?? Current;
            var previousSeats = seats.ToArray();
            seats.Clear();
            soloSeat = null;
            localSeat = null;
            openedExternally = true;
            Current = null;
            Rounds = null;
            ClearViews();
            CreateWaitingMatch();
            var opened = Waiting;
            foreach (var seat in previousSeats)
            {
                previous.RemovePlayer(seat.Unit);
            }

            return opened;
        }

        /// <summary>
        /// 대기 중인 판에 플레이어를 한 명 넣고 그 유닛을 돌려준다. 대기 중인 판이 없으면(시작한 뒤 포함) 예외.
        /// 유닛은 비어 있는 출발 위치에 선다. 캐릭터에 잇는 것은 EmberPlayer.AssignPlayer.
        /// </summary>
        public Unit AddPlayer()
        {
            if (Waiting == null)
            {
                throw new InvalidOperationException("대기 중인 판이 없다. OpenMatch로 연 판이 시작하기 전에만 플레이어를 넣을 수 있다.");
            }

            var spawnIndex = 0;
            while (seats.Exists(seat => seat.SpawnIndex == spawnIndex))
            {
                spawnIndex++;
            }

            var added = new Seat();
            Place(added, spawnIndex);
            seats.Add(added);
            return added.Unit;
        }

        /// <summary>
        /// 플레이어를 판에서 완전히 뺀다. 시작 전에 나갈 때와, 다시 돌아오지 않게 뺄 때 쓴다. 진행 중에 접속이 끊긴 것만으로는 부르지 않는다
        /// (캐릭터와 유닛을 남겨 재접속 때 다시 잇는다). 언제든 부를 수 있다(대기 중, 진행 중, 끝난 뒤). 유닛이 제거되어 이어져 있던 캐릭터의 연결도 풀리고, 재시작해도 돌아오지 않는다.
        /// 진행 중이면 남은 인원으로 패배를 다시 판정한다. 캐릭터 오브젝트는 없애지 않는다.
        /// 캐릭터 오브젝트를 파괴하기 전에 부른다. 먼저 파괴하면 유닛은 접속한 채 남고 PlayerUnit으로 찾을 수도 없다.
        /// 지금 판의 플레이어가 아니거나 null이면 아무 일도 하지 않고 false.
        /// </summary>
        public bool RemovePlayer(Unit unit)
        {
            var seat = FindSeat(unit);
            if (seat == null)
            {
                return false;
            }

            // 자리를 먼저 뺀다. 패배 알림 안에서 재시작해도 나간 플레이어를 다시 넣지 않는다.
            seats.Remove(seat);
            return (Waiting ?? Current).RemovePlayer(unit);
        }

        /// <summary>
        /// 대기 중인 판을 시작한다. 인원별 보정은 지금 접속해 있는 인원으로 정한다. 인원은 확인하지 않는다(몇 명일 때 시작할지는 부르는 쪽이 정한다).
        /// 대기 중인 판이 없으면 예외.
        /// </summary>
        public void StartMatch()
        {
            if (Waiting == null)
            {
                throw new InvalidOperationException("대기 중인 판이 없다. 먼저 OpenMatch로 연다.");
            }

            StartWaitingMatch();
        }

        /// <summary>
        /// 처음 상태의 새 판을 만들어 바로 시작한다. 이전 판은 버린다. 남아 있는 플레이어 전원이 새 유닛으로 이어진다.
        /// 바깥에서 판을 연 적이 없으면(혼자 하는 판) 플레이어 한 명을 스스로 넣는다.
        /// </summary>
        public void Restart()
        {
            if (!openedExternally && (soloSeat == null || !seats.Contains(soloSeat)))
            {
                soloSeat = new Seat();
                seats.Insert(0, soloSeat);
            }

            CreateWaitingMatch();
            for (var i = 0; i < seats.Count; i++)
            {
                Place(seats[i], i);
            }

            StartWaitingMatch();
        }

        /// <summary>지금 판이 패배로 끝났는지. 결과 화면의 재시작 버튼은 이때만 보인다(MatchRestartInput과 같은 조건).</summary>
        public bool CanRestart => Current != null && Current.State == MatchState.Lost;

        /// <summary>패배로 끝난 판이면 새 판을 시작한다. 그 밖에는 아무 일도 하지 않는다.</summary>
        public void RequestRestart()
        {
            if (CanRestart)
            {
                Restart();
            }
        }

        /// <summary>메인 화면 씬 이름(mainSceneName, 앞뒤 공백 제외)이 있고 빌드 설정에 있어 불러올 수 있는지.</summary>
        public bool CanLeaveToMain =>
            MainSceneName.Length > 0 && (SceneAvailable ?? Application.CanStreamedLevelBeLoaded)(MainSceneName);

        /// <summary>메인 화면 씬을 불러온다. 불러올 수 없으면(CanLeaveToMain false) 아무 일도 하지 않는다.</summary>
        public void RequestLeaveToMain()
        {
            if (CanLeaveToMain)
            {
                (SceneLoader ?? SceneManager.LoadScene)(MainSceneName);
            }
        }

        /// <summary>씬을 불러오는 곳. null이면 SceneManager.LoadScene. 테스트가 실제로 씬을 바꾸지 않고 부른 것을 보려고 바꿔 넣는다.</summary>
        internal Action<string> SceneLoader { get; set; }

        /// <summary>
        /// 씬을 불러올 수 있는지 보는 곳. null이면 Application.CanStreamedLevelBeLoaded.
        /// 에디터의 플레이 밖(EditMode 테스트)에서는 빌드 설정의 씬도 false라 테스트가 바꿔 넣는다.
        /// </summary>
        internal Func<string, bool> SceneAvailable { get; set; }

        private string MainSceneName => mainSceneName == null ? string.Empty : mainSceneName.Trim();

        // 플레이어가 없는 새 판을 대기 상태로 만든다. 지금 판(Current)은 시작할 때 바뀐다.
        private void CreateWaitingMatch()
        {
            // 승리 조건은 라운드 진행이다. 최종전의 보스 구간이 끝나면 그 뒤의 Match.Tick에서 승리한다.
            waitingVictory = new RoundVictory();
            var match = new Match(baseDurability, waitingVictory);
            match.Registry.SetRevivePoint(Team.Player, ToNumerics(playerRevivePoint));
            match.Registry.UnitRemoved += OnUnitRemoved;
            Waiting = match;
        }

        /// <summary>인스펙터 값으로 만든 플레이어 유닛의 정의. 판을 돌리지 않는 PC의 복제 캐릭터도 이동 수치를 여기서 읽는다(#194).</summary>
        internal UnitDefinition CreatePlayerDefinition()
        {
            return playerDefinition != null
                ? playerDefinition.ToDefinition()
                : new UnitDefinition(playerMaxHealth, removeOnDowned: false, autoRevive: true,
                    autoReviveDelay: playerReviveDelay, revivePoint: RevivePointRule.TeamRevivePoint,
                    reviveHealthRatio: playerReviveHealthRatio,
                    reviveInvincibleDuration: playerReviveInvincibleDuration);
        }

        // 자리에 대기 중인 판의 새 유닛을 넣는다.
        private void Place(Seat seat, int spawnIndex)
        {
            seat.Unit = Waiting.AddPlayer(CreatePlayerDefinition(), ToNumerics(SpawnPosition(spawnIndex)));
            seat.SpawnIndex = spawnIndex;
            seat.Hero = null;
        }

        // 0은 출발 위치 그대로, 1부터는 +X, -X로 번갈아 한 칸씩 멀어진다.
        private Vector3 SpawnPosition(int index)
        {
            var side = index % 2 == 1 ? 1f : -1f;
            return playerSpawnPosition + Vector3.right * (side * ((index + 1) / 2) * playerSpawnSpacing);
        }

        private void StartWaitingMatch()
        {
            var match = Waiting;
            var count = CountForScaling();
            var rounds = CreateRounds(count);
            waitingVictory.Rounds = rounds;
            waitingVictory = null;
            if (baseLink != null)
            {
                baseLink.Bind(match.Base);
            }

            // 부서진 물체도 새 판에서는 처음 상태로 돌아온다. 물체는 씬에 놓기만 하면 되고 따로 등록하지 않는다.
            foreach (var destructible in FindObjectsByType<DestructibleLink>(FindObjectsSortMode.None))
            {
                destructible.ResetNew();
            }

            startingPlayerCount = count;
            Rounds = rounds;
            Current = match;
            Waiting = null;
            RefreshPlayerView();
            baseView = new CoreGateView(match.Base);
            MatchViews.Base = baseView;

            // 계획이 없는 판이면 라운드 표시를 비운다. 이전 판의 라운드 진행이 남지 않게 한다.
            roundView = rounds != null ? new CoreRoundView(rounds) : null;
            MatchViews.Rounds = roundView;
            matchView = new CoreMatchStateView(match);
            MatchViews.Match = matchView;
            MatchViews.Requests = this;
            match.Start();
            MatchCreated?.Invoke(this);
        }

        private int CountForScaling()
        {
            return playerCountOverride > 0
                ? playerCountOverride
                : Mathf.Clamp(seats.Count, 1, PlayerCountScaling.FullPlayerCount);
        }

        private RoundFlow CreateRounds(int playerCount)
        {
            if (plan == null)
            {
                return null;
            }

            try
            {
                return new RoundFlow(plan.ToRounds(), playerCount);
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"MatchRunner: 판 계획 '{plan.name}'을 읽을 수 없어 라운드 진행 없이 시작한다. {exception.Message}", this);
                return null;
            }
        }

        // ---- 캐릭터(EmberPlayer)가 쓰는 자리 ----

        /// <summary>지금 판(대기 중이면 그 판)에서 그 유닛의 자리. 접속한 플레이어의 유닛이 아니면 null.</summary>
        internal Seat FindSeat(Unit unit)
        {
            return unit != null ? seats.Find(seat => ReferenceEquals(seat.Unit, unit)) : null;
        }

        internal bool HasSeat(Seat seat)
        {
            return seats.Contains(seat);
        }

        /// <summary>지금 판에 접속해 있는 플레이어 캐릭터들의 Hero(방울 호령 대상 후보). 아직 캐릭터에 이어지지 않은 플레이어는 빠진다.</summary>
        internal IEnumerable<Hero> PlayerHeroes
        {
            get
            {
                foreach (var seat in seats)
                {
                    if (seat.Hero != null)
                    {
                        yield return seat.Hero;
                    }
                }
            }
        }

        /// <summary>이 PC의 캐릭터가 이 자리에 이어졌다. Player와 HUD의 내 플레이어 뷰가 이 자리를 따른다.</summary>
        internal void ClaimLocalSeat(Seat seat)
        {
            localSeat = seat;
            RefreshPlayerView();
        }

        /// <summary>이 자리의 캐릭터가 더는 이 PC의 것이 아니다. 지금 내 자리가 아니면 아무 일도 하지 않는다.</summary>
        internal void ReleaseLocalSeat(Seat seat)
        {
            if (seat != null && ReferenceEquals(localSeat, seat))
            {
                localSeat = null;
                RefreshPlayerView();
            }
        }

        // 내 플레이어 뷰를 지금 Player에 맞춘다. 내 플레이어가 없으면 자기가 넣은 뷰만 비운다.
        private void RefreshPlayerView()
        {
            var player = Player;
            if (ReferenceEquals(player, viewedPlayer))
            {
                return;
            }

            if (playerView != null && ReferenceEquals(MatchViews.LocalPlayer, playerView))
            {
                MatchViews.LocalPlayer = null;
            }

            viewedPlayer = player;
            playerView = player != null ? new CoreUnitView(player) : null;
            if (playerView != null)
            {
                MatchViews.LocalPlayer = playerView;
            }
        }

        // RemovePlayer가 아닌 길로 플레이어 유닛이 제거돼도 자리를 비운다. 이전 판의 유닛은 자리가 없어 지나간다.
        private void OnUnitRemoved(Unit unit)
        {
            var seat = FindSeat(unit);
            if (seat != null)
            {
                seats.Remove(seat);
            }
        }

        /// <summary>판에 넣은 플레이어 한 명의 자리. 재시작해도 같은 자리에 새 유닛이 들어간다.</summary>
        internal sealed class Seat
        {
            public Unit Unit { get; set; }

            /// <summary>이 자리의 캐릭터가 만든 Hero. 이어진 캐릭터가 없으면 null.</summary>
            public Hero Hero { get; set; }

            /// <summary>몇 번째 출발 위치인지. 0부터.</summary>
            public int SpawnIndex { get; set; }
        }

        // 라운드 진행은 시작하는 순간의 인원으로 만드는데 Match는 만들 때 승리 조건을 받는다. 그래서 시작할 때 채워 넣는다.
        // 판 계획이 없으면 비어 있고 승리하지 않는다.
        private sealed class RoundVictory : IVictoryCondition
        {
            public RoundFlow Rounds { get; set; }

            public bool IsMet(Match match)
            {
                return Rounds != null && Rounds.IsMet(match);
            }
        }

        private static NumericsVector3 ToNumerics(Vector3 value)
        {
            return new NumericsVector3(value.x, value.y, value.z);
        }
    }
}
