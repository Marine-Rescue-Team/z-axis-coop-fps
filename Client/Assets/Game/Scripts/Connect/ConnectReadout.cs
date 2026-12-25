using System;
using System.Collections.Generic;
using Game.Net;

namespace Game.Connect
{
    /// <summary>접속 화면이 지금 보여 줄 것. <see cref="IRoomSession"/>의 값만으로 정한다.</summary>
    internal sealed class ConnectReadout
    {
        internal const string ConnectingText = "접속 중...";
        internal const string CouldNotConnectText = "접속하지 못했습니다. 주소와 포트를 확인하세요.";
        internal const string ConnectionLostText = "서버와 연결이 끊겼습니다.";
        internal const string VersionMismatchText = "서버와 게임 버전이 다릅니다.";
        internal const string RoomFullText = "방이 가득 찼습니다.";
        internal const string AlreadyStartedText = "이미 시작한 방입니다.";
        internal const string NotReadyText = "서버가 아직 준비 중입니다. 잠시 뒤 다시 접속하세요.";
        internal const string HostLeftText = "방장이 나가 방이 끝났습니다.";
        internal const string NoMemberListText = "접속했습니다. 서버의 대기 명단을 기다리는 중입니다.";
        internal const string ReadyText = "모두 모였습니다. 시작할 수 있습니다.";
        internal const string WaitingForHostText = "방장이 시작하기를 기다리는 중입니다.";
        internal const string EmptySeatText = "빈자리";

        /// <summary>화면을 보일지. 판이 시작되면 숨는다.</summary>
        public bool Visible { get; private set; } = true;

        /// <summary>주소 입력과 접속 버튼.</summary>
        public bool ShowForm { get; private set; }

        /// <summary>대기 명단 줄. 명단을 받지 못했으면 비어 있다. 정원만큼 빈자리를 채운다.</summary>
        public IReadOnlyList<string> Seats { get; private set; } = Array.Empty<string>();

        /// <summary>시작 버튼은 방장에게만 보인다.</summary>
        public bool ShowStart { get; private set; }

        /// <summary>정원이 모두 모여야 누를 수 있다(기획서: 3명이 모이면 방장이 시작, 2인 플레이 없음).</summary>
        public bool CanStart { get; private set; }

        /// <summary>취소(접속 중) 또는 나가기(방 안) 버튼.</summary>
        public bool ShowLeave { get; private set; }

        public string LeaveText { get; private set; } = string.Empty;

        /// <summary>안내 한 줄. 없으면 빈 글자.</summary>
        public string Status { get; private set; } = string.Empty;

        public static ConnectReadout From(IRoomSession session)
        {
            switch (session.State)
            {
                case RoomSessionState.Connecting:
                    return new ConnectReadout { ShowLeave = true, LeaveText = "취소", Status = ConnectingText };
                case RoomSessionState.InRoom:
                    return InRoom(session.Members, session.Capacity);
                case RoomSessionState.InMatch:
                    return new ConnectReadout { Visible = false };
                default:
                    return new ConnectReadout { ShowForm = true, Status = Describe(session.LastEnd) };
            }
        }

        private static ConnectReadout InRoom(IReadOnlyList<RoomMember> members, int capacity)
        {
            var readout = new ConnectReadout { ShowLeave = true, LeaveText = "나가기" };
            if (members == null)
            {
                readout.Status = NoMemberListText;
                return readout;
            }

            var seats = new List<string>(Math.Max(capacity, members.Count));
            var iAmHost = false;
            foreach (var member in members)
            {
                iAmHost |= member.IsMe && member.IsHost;
                seats.Add(member.Name + (member.IsHost ? "  [방장]" : string.Empty) + (member.IsMe ? "  (나)" : string.Empty));
            }

            while (seats.Count < capacity)
            {
                seats.Add(EmptySeatText);
            }

            var full = members.Count > 0 && members.Count >= capacity;
            readout.Seats = seats;
            readout.ShowStart = iAmHost;
            readout.CanStart = iAmHost && full;
            readout.Status = !full
                ? $"{members.Count}/{capacity}명. {capacity}명이 모이면 시작할 수 있습니다."
                : iAmHost ? ReadyText : WaitingForHostText;
            return readout;
        }

        private static string Describe(RoomSessionEnd end)
        {
            switch (end)
            {
                case RoomSessionEnd.CouldNotConnect: return CouldNotConnectText;
                case RoomSessionEnd.ConnectionLost: return ConnectionLostText;
                case RoomSessionEnd.VersionMismatch: return VersionMismatchText;
                case RoomSessionEnd.RoomFull: return RoomFullText;
                case RoomSessionEnd.AlreadyStarted: return AlreadyStartedText;
                case RoomSessionEnd.NotReady: return NotReadyText;
                case RoomSessionEnd.HostLeft: return HostLeftText;
                default: return string.Empty;
            }
        }
    }
}
