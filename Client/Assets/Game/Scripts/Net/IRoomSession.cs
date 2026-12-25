using System;
using System.Collections.Generic;

namespace Game.Net
{
    /// <summary>방 접속의 단계.</summary>
    public enum RoomSessionState
    {
        /// <summary>접속하지 않음. 주소를 입력할 수 있다.</summary>
        Offline,

        /// <summary>접속 중.</summary>
        Connecting,

        /// <summary>방에 들어와 시작을 기다리는 중.</summary>
        InRoom,

        /// <summary>판이 시작됐다. 결과 화면까지 포함한다. 접속 화면은 보이지 않는다.</summary>
        InMatch,
    }

    /// <summary>마지막 접속이 왜 끝났는지.</summary>
    public enum RoomSessionEnd
    {
        /// <summary>아직 접속한 적이 없거나 내가 나갔다.</summary>
        None,

        /// <summary>접속하지 못했다(주소가 틀림, 서버가 꺼짐).</summary>
        CouldNotConnect,

        /// <summary>방에 있다가 연결이 끊겼다.</summary>
        ConnectionLost,

        /// <summary>서버와 게임 버전이 다르다.</summary>
        VersionMismatch,

        /// <summary>방의 정원이 찼다.</summary>
        RoomFull,

        /// <summary>이미 시작한 방이다.</summary>
        AlreadyStarted,

        /// <summary>서버가 아직 방을 열지 못했다.</summary>
        NotReady,

        /// <summary>방장이 나가 방이 끝났다.</summary>
        HostLeft,
    }

    /// <summary>대기 중인 방의 한 사람.</summary>
    public readonly struct RoomMember
    {
        public readonly string Name;

        /// <summary>방장(방을 만든 사람). 시작 권한만 가진다.</summary>
        public readonly bool IsHost;

        /// <summary>이 PC의 사람인지.</summary>
        public readonly bool IsMe;

        public RoomMember(string name, bool isHost, bool isMe)
        {
            Name = name;
            IsHost = isHost;
            IsMe = isMe;
        }
    }

    /// <summary>
    /// 접속 화면(Game.Connect)이 보는 방 접속(#201). 화면은 Mirror를 모르고 이 값만 읽고 이 요청만 보낸다.
    /// 실제 연결은 <see cref="MirrorRoomSession"/>, 서버 없이 화면을 보는 개발 씬은 가짜 구현을 쓴다.
    /// </summary>
    public interface IRoomSession
    {
        RoomSessionState State { get; }

        /// <summary>마지막 접속이 끝난 이유. 새로 접속을 시작하면 None.</summary>
        RoomSessionEnd LastEnd { get; }

        /// <summary>방에 있는 사람. 서버가 아직 명단을 보내지 않았으면 null(빈 목록과 다르다).</summary>
        IReadOnlyList<RoomMember> Members { get; }

        /// <summary>방의 정원. 이만큼 모여야 시작할 수 있다. 싱글은 1.</summary>
        int Capacity { get; }

        /// <summary>위 값 가운데 하나라도 바뀌었다.</summary>
        event Action Changed;

        /// <summary>방 서버에 접속한다. Offline이 아니면 아무것도 하지 않는다.</summary>
        void Connect(string host, ushort port);

        /// <summary>접속을 취소하거나 방에서 나간다. 방에서 나갈 때는 연결이 끝난 뒤에 Offline이 된다.</summary>
        void Leave();

        /// <summary>시작을 요청한다. 방장인지와 인원은 서버가 다시 확인한다.</summary>
        void RequestStart();
    }
}
