using System;
using System.Collections.Generic;
using Game.Net;

namespace Game.Connect
{
    /// <summary>방에 들어가기 전의 화면.</summary>
    internal enum ConnectPage
    {
        /// <summary>홈: 싱글, 멀티.</summary>
        Home,

        /// <summary>멀티: 방 만들기, 방 코드 입장.</summary>
        Multi,

        /// <summary>개발용: 서버 주소를 직접 넣는다.</summary>
        Address,
    }

    /// <summary>캐릭터 고르기 버튼 하나.</summary>
    internal readonly struct HeroChoice
    {
        public readonly RoomHero Hero;

        /// <summary>내가 고른 캐릭터.</summary>
        public readonly bool Mine;

        /// <summary>고른 사람의 이름. 아무도 고르지 않았으면 빈 글자.</summary>
        public readonly string Owner;

        public HeroChoice(RoomHero hero, bool mine, string owner)
        {
            Hero = hero;
            Mine = mine;
            Owner = owner;
        }

        /// <summary>남이 고른 캐릭터는 고를 수 없다.</summary>
        public bool CanPick => Mine || Owner.Length == 0;
    }

    /// <summary>접속 화면이 지금 보여 줄 것. <see cref="IRoomSession"/>의 값과, 방에 들어가기 전이면 지금 페이지로 정한다.</summary>
    internal sealed class ConnectReadout
    {
        internal const string FindingText = "방을 준비하는 중입니다...";
        internal const string ConnectingText = "접속 중...";
        internal const string CouldNotConnectText = "방 서버에 접속하지 못했습니다.";
        internal const string ConnectionLostText = "서버와 연결이 끊겼습니다.";
        internal const string VersionMismatchText = "서버와 게임 버전이 다릅니다.";
        internal const string RoomFullText = "방이 가득 찼습니다.";
        internal const string AlreadyStartedText = "이미 시작한 방입니다.";
        internal const string NotReadyText = "서버가 아직 준비 중입니다. 잠시 뒤 다시 접속하세요.";
        internal const string HostLeftText = "방장이 나가 방이 끝났습니다.";
        internal const string NoMemberListText = "접속했습니다. 서버의 대기 명단을 기다리는 중입니다.";
        internal const string PickHeroText = "캐릭터를 고르세요.";
        internal const string WaitingForPicksText = "모두 캐릭터를 고르기를 기다리는 중입니다.";
        internal const string ReadyText = "시작할 수 있습니다.";
        internal const string WaitingForHostText = "방장이 시작하기를 기다리는 중입니다.";
        internal const string EmptySeatText = "빈자리";

        /// <summary>화면을 보일지. 판이 시작되면 숨는다.</summary>
        public bool Visible { get; private set; } = true;

        /// <summary>보일 입장 전 페이지. 요청 중이거나 방 안이면 null.</summary>
        public ConnectPage? Page { get; private set; }

        /// <summary>친구에게 알려 줄 방 코드. 보이지 않을 때는 빈 글자. 싱글은 알려 줄 사람이 없어 보이지 않는다.</summary>
        public string RoomCode { get; private set; } = string.Empty;

        /// <summary>고를 캐릭터. 고를 수 없으면 비어 있다.</summary>
        public IReadOnlyList<HeroChoice> Heroes { get; private set; } = Array.Empty<HeroChoice>();

        /// <summary>대기 명단 줄. 명단을 받지 못했으면 비어 있다. 정원만큼 빈자리를 채운다.</summary>
        public IReadOnlyList<string> Seats { get; private set; } = Array.Empty<string>();

        /// <summary>시작 버튼은 방장에게만 보인다.</summary>
        public bool ShowStart { get; private set; }

        /// <summary>정원이 모두 모여 캐릭터를 골라야 누를 수 있다(기획서: 3명이 모이면 방장이 시작, 2인 플레이 없음).</summary>
        public bool CanStart { get; private set; }

        /// <summary>뒤로(입장 전), 취소(요청과 접속 중), 나가기(방 안) 버튼.</summary>
        public bool ShowLeave { get; private set; }

        public string LeaveText { get; private set; } = string.Empty;

        /// <summary>안내 한 줄. 없으면 빈 글자.</summary>
        public string Status { get; private set; } = string.Empty;

        /// <param name="session">방 접속.</param>
        /// <param name="page">방에 들어가기 전에 열어 둔 페이지.</param>
        /// <param name="finding">로비 서버의 답을 기다리는 중.</param>
        /// <param name="notice">입장 전 화면에 보일 안내.</param>
        public static ConnectReadout From(IRoomSession session, ConnectPage page, bool finding, string notice)
        {
            switch (session.State)
            {
                case RoomSessionState.Connecting:
                    return new ConnectReadout { ShowLeave = true, LeaveText = "취소", Status = ConnectingText };
                case RoomSessionState.InRoom:
                    return InRoom(session);
                case RoomSessionState.InMatch:
                    return new ConnectReadout { Visible = false };
                default:
                    return finding
                        ? new ConnectReadout { ShowLeave = true, LeaveText = "취소", Status = FindingText }
                        : new ConnectReadout
                        {
                            Page = page, ShowLeave = page != ConnectPage.Home, LeaveText = "뒤로", Status = notice,
                        };
            }
        }

        private static ConnectReadout InRoom(IRoomSession session)
        {
            var members = session.Members;
            var capacity = session.Capacity;
            var readout = new ConnectReadout
            {
                ShowLeave = true, LeaveText = "나가기", RoomCode = capacity > 1 ? session.RoomCode : string.Empty,
            };
            if (members == null)
            {
                readout.Status = NoMemberListText;
                return readout;
            }

            var seats = new List<string>(Math.Max(capacity, members.Count));
            var iAmHost = false;
            var iPicked = !session.CanPickHero;
            var allPicked = true;
            foreach (var member in members)
            {
                iAmHost |= member.IsMe && member.IsHost;
                iPicked |= member.IsMe && member.Hero != RoomHero.None;
                allPicked &= !session.CanPickHero || member.Hero != RoomHero.None;
                seats.Add(member.Name + (member.IsHost ? "  [방장]" : string.Empty) + (member.IsMe ? "  (나)" : string.Empty)
                          + (member.Hero != RoomHero.None ? "  " + HeroText.Name(member.Hero) : string.Empty));
            }

            while (seats.Count < capacity)
            {
                seats.Add(EmptySeatText);
            }

            var full = members.Count > 0 && members.Count >= capacity;
            readout.Seats = seats;
            readout.ShowStart = iAmHost;
            readout.CanStart = iAmHost && full && allPicked;
            readout.Heroes = session.CanPickHero ? Choices(members) : Array.Empty<HeroChoice>();
            readout.Status = !iPicked ? PickHeroText
                : !full ? $"{members.Count}/{capacity}명. {capacity}명이 모이면 시작할 수 있습니다."
                : !allPicked ? WaitingForPicksText
                : iAmHost ? ReadyText : WaitingForHostText;
            return readout;
        }

        private static HeroChoice[] Choices(IReadOnlyList<RoomMember> members)
        {
            var choices = new HeroChoice[HeroText.All.Count];
            for (var i = 0; i < choices.Length; i++)
            {
                var hero = HeroText.All[i];
                var mine = false;
                var owner = string.Empty;
                foreach (var member in members)
                {
                    if (member.Hero == hero)
                    {
                        mine |= member.IsMe;
                        owner = owner.Length == 0 ? member.Name : owner;
                    }
                }

                choices[i] = new HeroChoice(hero, mine, owner);
            }

            return choices;
        }

        /// <summary>접속이 끝난 이유의 문구. 알릴 것이 없으면 빈 글자.</summary>
        internal static string Describe(RoomSessionEnd end)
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
