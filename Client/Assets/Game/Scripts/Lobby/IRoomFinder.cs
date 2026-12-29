using System;
using Game.Shared.Rooms;

namespace Game.Lobby
{
    /// <summary>
    /// 홈 화면(Game.Connect)이 보는 로비 요청(#363). 실제 요청은 <see cref="RoomFinder"/>, 서버 없이 화면을 보는 개발 씬은 가짜 구현을 쓴다.
    /// </summary>
    public interface IRoomFinder
    {
        /// <summary>요청을 보내고 답을 기다리는 중. 이때 새 요청은 무시된다.</summary>
        bool IsBusy { get; }

        /// <summary>방 서버 주소를 받았다.</summary>
        event Action<RoomInfo> RoomFound;

        /// <summary>요청이 실패했다. 인자는 사용자에게 보일 문구.</summary>
        event Action<string> RequestFailed;

        /// <summary>방을 만든다. 싱글도 같은 요청으로 혼자 쓰는 방을 만든다.</summary>
        void CreateRoom();

        void JoinByCode(string code);

        /// <summary>보내는 중인 요청을 그만둔다. 결과는 버린다.</summary>
        void Cancel();
    }
}
