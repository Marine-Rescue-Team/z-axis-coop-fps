using System.Collections.Generic;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// HUD가 지금 판의 표시용 상태를 찾는 곳(#192, #169). HUD는 특정 MatchRunner나 WaveSpawner를 보지 않고 여기서 읽는다.
    /// 그래서 HUD 프리팹은 어느 씬에 놓아도 참조를 이을 필요가 없다. 비어 있는 항목은 HUD에 보이지 않는다.
    /// <para>
    /// 채우는 쪽: 지금은 MatchRunner(새 판마다 내 플레이어, 거점, 라운드 진행)와 WaveSpawner(웨이브 진행이 바뀔 때마다)가 코어 객체를 감싼 뷰를 넣고,
    /// 파괴될 때 자기가 넣은 뷰가 그대로 있으면 비운다. 멀티플레이에서는 클라의 네트워크 쪽이 서버가 보낸 값으로 채운 뷰를 넣는다.
    /// </para>
    /// </summary>
    public static class MatchViews
    {
        /// <summary>내 플레이어(이 PC의 플레이어 캐릭터). 없으면 null.</summary>
        public static IUnitView LocalPlayer { get; set; }

        /// <summary>지금 판의 거점. 판이 없으면 null.</summary>
        public static IGateView Base { get; set; }

        /// <summary>지금 판의 웨이브 진행. 없으면 null.</summary>
        public static IWaveView Waves { get; set; }

        /// <summary>지금 판의 라운드 진행(#211). 판 계획이 없는 판(개발 씬)이면 null.</summary>
        public static IRoundView Rounds { get; set; }

        // 도메인 리로드를 끈 채 플레이를 다시 시작해도 이전 플레이의 뷰가 남지 않게 비운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LocalPlayer = null;
            Base = null;
            Waves = null;
            Rounds = null;
        }

        /// <summary>
        /// 내 플레이어 캐릭터의 스킬 1, 스킬 2, 궁극기와 게이지(#212). 없으면 null. 지금은 EmberPlayer가 새 판마다 넣고,
        /// 파괴될 때 자기가 넣은 뷰가 그대로 있으면 비운다. 캐릭터가 늘면 그 캐릭터의 연결부가 같은 자리에 넣는다.
        /// </summary>
        public static IAbilitiesView LocalAbilities { get; set; }

        // ResetStatics와 같은 이유로 비운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLocalAbilities()
        {
            LocalAbilities = null;
        }

        /// <summary>
        /// 지금 판의 상태(진행 중, 승리, 패배. #202). 판이 없으면 null. 지금은 MatchRunner가 새 판마다 넣고,
        /// 파괴될 때 자기가 넣은 뷰가 그대로 있으면 비운다. 결과 화면과 HUD가 판이 끝났는지 여기서 그릴 때마다 읽는다.
        /// 멀티플레이의 클라에서는 네트워크 쪽이 서버가 보낸 판 상태로 채운다. 그때 그 PC에서 로컬 MatchRunner가 돌면
        /// 새 판마다 이 값과 Requests를 자기 것으로 덮어쓰므로, 클라에서는 MatchRunner가 돌지 않아야 한다.
        /// </summary>
        public static IMatchStateView Match { get; set; }

        /// <summary>
        /// 결과 화면의 버튼과 재시작 키(MatchRestartInput)가 보내는 요청(재시작, 메인으로. #202). 없으면 null(버튼이 보이지 않는다).
        /// 지금은 MatchRunner가 새 판마다 자신을 넣는다. 멀티플레이에서는 클라의 네트워크 쪽이 서버에 요청하는 구현을 넣는다
        /// (Match와 같이 그때는 로컬 MatchRunner가 돌지 않아야 한다).
        /// </summary>
        public static IMatchRequests Requests { get; set; }

        private static readonly ITeammateView[] NoTeammates = new ITeammateView[0];
        private static IReadOnlyList<ITeammateView> teammates = NoTeammates;

        /// <summary>
        /// 내 플레이어를 뺀 팀원 목록(#202). 없으면 빈 목록(null을 넣어도 빈 목록이 된다).
        /// 혼자 하는 판에서는 아무도 채우지 않는다. 남의 캐릭터(EmberPlayer)가 유닛에 이어지면 스스로 더하고 놓으면 뺀다(#194).
        /// 판 중간에 바뀔 수 있으므로(플레이어가 완전히 빠짐) HUD는 그릴 때마다 읽는다.
        /// </summary>
        public static IReadOnlyList<ITeammateView> Teammates
        {
            get => teammates;
            set => teammates = value ?? NoTeammates;
        }

        // ResetStatics와 같은 이유로 비운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetMatchResult()
        {
            Match = null;
            Requests = null;
            Teammates = null;
        }

        /// <summary>
        /// 모든 항목을 비운다. EditMode 테스트처럼 OnDestroy가 불리지 않아 채운 쪽이 스스로 비우지 못하는 곳에서 쓴다.
        /// </summary>
        public static void Clear()
        {
            ResetStatics();
            ResetLocalAbilities();
            ResetMatchResult();
        }
    }
}
