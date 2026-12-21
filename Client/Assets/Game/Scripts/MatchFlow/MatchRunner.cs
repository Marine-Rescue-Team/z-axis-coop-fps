using System;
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
    /// 인원별 보정(#197): RoundFlow를 만들 때 판 시작 인원수(StartingPlayerCount)를 넘겨 보정을 한 번 정한다.
    /// 네트워크 전에는 이 판에 넣는 플레이어 수(1명)이고, 개발용으로 인스펙터에서 바꿀 수 있다.
    /// 서버가 생기면 서버가 정한 시작 인원수를 RoundFlow에 넘기면 된다.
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

        [Tooltip("한 판의 라운드 계획(라운드별 웨이브 구성과 보스). 지정하면 마지막 라운드의 보스를 모두 처치할 때 승리한다. " +
            "비우면 라운드 진행과 승리가 없다(개발 씬).")]
        [SerializeField] private MatchPlanAsset plan;

        [Tooltip("개발용. 인원별 보정(적 수, 보스 체력)에 쓸 판 시작 인원수(1~3). 0이면 이 판에 넣는 플레이어 수(지금은 1명). " +
            "새 판(재시작)부터 적용된다.")]
        [SerializeField, Range(0, PlayerCountScaling.FullPlayerCount)] private int playerCountOverride;

        [Tooltip("결과 화면의 '메인으로' 버튼이 불러올 씬 이름(빌드 설정에 있어야 한다). 비우면 버튼이 보이지 않는다. " +
            "메인 화면(접속 화면, #201)이 생기면 그 씬 이름을 넣는다.")]
        [SerializeField] private string mainSceneName = "";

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

        [SerializeField] private Vector3 playerSpawnPosition = new Vector3(0f, 0f, 10f);

        [Tooltip("플레이어 팀 부활 지점(거점 앞).")]
        [SerializeField] private Vector3 playerRevivePoint = Vector3.zero;

        /// <summary>지금 판. Start 전에는 null.</summary>
        public Match Current { get; private set; }

        /// <summary>
        /// 지금 판의 라운드 진행(라운드 번호, 구간, 보스). 판 계획이 없거나 읽을 수 없으면 null.
        /// 새 판마다 새것이며 MatchCreated 전에 바뀐다. 화면은 여기서 지금 라운드와 구간을 읽는다.
        /// </summary>
        public RoundFlow Rounds { get; private set; }

        /// <summary>
        /// 판을 시작할 때의 인원수. 인원별 보정을 정하는 값이다(새 판마다 RoundFlow에 넘긴다).
        /// 인스펙터의 개발용 값이 있으면 그 값, 없으면 이 판에 넣는 플레이어 수(LocalPlayerCount).
        /// </summary>
        public int StartingPlayerCount => playerCountOverride > 0 ? playerCountOverride : LocalPlayerCount;

        /// <summary>이 컴포넌트가 새 판마다 넣는 플레이어 수. M1은 혼자 하는 판이라 한 명이다.</summary>
        public const int LocalPlayerCount = 1;

        /// <summary>인스펙터에서 지정한 판 계획. 없으면 null.</summary>
        public MatchPlanAsset Plan => plan;

        /// <summary>지금 판의 플레이어. M1은 혼자 하는 판이라 한 명이다.</summary>
        public Unit Player { get; private set; }

        /// <summary>
        /// 거점 오브젝트(인스펙터의 baseLink). 지정하지 않았으면 null. 적이 거점의 위치와 콜라이더를 찾을 때 쓴다.
        /// 지정돼 있으면 새 판마다 그 판의 거점(Current.Base)에 이어져 있다.
        /// </summary>
        public GateLink BaseLink => baseLink;

        /// <summary>새 판을 만들어 시작한 직후 불린다. 처음 판과 재시작한 판 모두에서 불린다.</summary>
        public event Action<MatchRunner> MatchCreated;

        // 이 컴포넌트가 MatchViews에 넣은 뷰. 파괴될 때 그대로 있으면 비운다.
        private IUnitView playerView;
        private IGateView baseView;
        private IRoundView roundView;
        private IMatchStateView matchView;

        private void Start()
        {
            StartNewMatch();
        }

        private void OnDestroy()
        {
            if (playerView != null && ReferenceEquals(MatchViews.LocalPlayer, playerView))
            {
                MatchViews.LocalPlayer = null;
            }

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

        /// <summary>처음 상태의 새 판을 만들어 시작한다. 이전 판은 버린다.</summary>
        public void Restart()
        {
            StartNewMatch();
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

        private void StartNewMatch()
        {
            var definition = playerDefinition != null
                ? playerDefinition.ToDefinition()
                : new UnitDefinition(playerMaxHealth, removeOnDowned: false, autoRevive: true,
                    autoReviveDelay: playerReviveDelay, revivePoint: RevivePointRule.TeamRevivePoint,
                    reviveHealthRatio: playerReviveHealthRatio,
                    reviveInvincibleDuration: playerReviveInvincibleDuration);

            // 승리 조건은 라운드 진행이다. 최종전의 보스를 모두 처치한 뒤의 Match.Tick에서 승리한다.
            var rounds = CreateRounds();
            var match = new Match(baseDurability, rounds);
            if (baseLink != null)
            {
                baseLink.Bind(match.Base);
            }

            // 부서진 물체도 새 판에서는 처음 상태로 돌아온다. 물체는 씬에 놓기만 하면 되고 따로 등록하지 않는다.
            foreach (var destructible in FindObjectsByType<DestructibleLink>(FindObjectsSortMode.None))
            {
                destructible.ResetNew();
            }

            match.Registry.SetRevivePoint(Team.Player, ToNumerics(playerRevivePoint));
            Player = match.AddPlayer(definition, ToNumerics(playerSpawnPosition));
            Rounds = rounds;
            Current = match;
            playerView = new CoreUnitView(Player);
            baseView = new CoreGateView(match.Base);
            MatchViews.LocalPlayer = playerView;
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

        private RoundFlow CreateRounds()
        {
            if (plan == null)
            {
                return null;
            }

            try
            {
                return new RoundFlow(plan.ToRounds(), StartingPlayerCount);
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"MatchRunner: 판 계획 '{plan.name}'을 읽을 수 없어 라운드 진행 없이 시작한다. {exception.Message}", this);
                return null;
            }
        }

        private static NumericsVector3 ToNumerics(Vector3 value)
        {
            return new NumericsVector3(value.x, value.y, value.z);
        }
    }
}
