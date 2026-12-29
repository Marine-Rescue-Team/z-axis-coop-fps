using System;
using System.Collections;
using System.Collections.Generic;
using Game.Lobby;
using Game.Net;
using Game.Shared;
using Game.Shared.Rooms;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Dev.Connect
{
    /// <summary>
    /// 서버 없이 접속 화면을 보는 가짜 방(ConnectDev 씬). 어느 주소든 잠시 뒤 접속되고 나머지 사람이 차례로 들어온다.
    /// 주소에 fail을 넣으면 접속에 실패한다. 방 코드는 형식만 맞으면 들어가고, 2로 시작하면 없는 방이다. 시작하면 Match 씬을 연다.
    /// 나머지 사람은 들어오면서 남은 캐릭터를 하나씩 고른다.
    /// </summary>
    public sealed class FakeRoomSession : MonoBehaviour, IRoomSession, IRoomFinder
    {
        private const string FailHost = "fail";
        private const string MatchScene = "Match";

        [Tooltip("켜면 내가 방장이다. 끄면 다른 사람이 방장이라 시작 버튼이 보이지 않는다.")]
        [SerializeField] private bool iAmHost = true;

        [SerializeField, Min(1)] private int capacity = 3;

        [Tooltip("접속하는 데와, 한 사람씩 들어오는 데 걸리는 초.")]
        [SerializeField, Min(0f)] private float stepSeconds = 1f;

        private readonly List<RoomMember> members = new List<RoomMember>();
        private bool single;

        public RoomSessionState State { get; private set; }

        public RoomSessionEnd LastEnd { get; private set; }

        public IReadOnlyList<RoomMember> Members => members;

        public int Capacity => single ? 1 : capacity;

        public string RoomCode { get; private set; } = string.Empty;

        public bool CanPickHero => true;

        public bool IsBusy { get; private set; }

        public event Action Changed;

        public event Action<RoomInfo> RoomFound;

        public event Action<string> RequestFailed;

        public void CreateRoom()
        {
            Request("ABCDE");
        }

        public void JoinByCode(string code)
        {
            Request(code);
        }

        public void Cancel()
        {
            if (IsBusy)
            {
                StopAllCoroutines();
                IsBusy = false;
            }
        }

        public void PickHero(RoomHero hero)
        {
            if (members.Exists(member => member.Hero == hero))
            {
                return;
            }

            var mine = members.FindIndex(member => member.IsMe);
            if (mine >= 0)
            {
                members[mine] = new RoomMember(members[mine].Name, members[mine].IsHost, true, hero);
                Changed?.Invoke();
            }
        }

        public void Connect(string host, ushort port, string roomCode = "", bool single = false)
        {
            if (State != RoomSessionState.Offline)
            {
                return;
            }

            RoomCode = roomCode;
            this.single = single;
            Set(RoomSessionState.Connecting, RoomSessionEnd.None);
            StartCoroutine(Run(host == FailHost));
        }

        public void Leave()
        {
            StopAllCoroutines();
            members.Clear();
            Set(RoomSessionState.Offline, RoomSessionEnd.None);
        }

        public void RequestStart()
        {
            SceneManager.LoadScene(MatchScene);
        }

        private void Request(string code)
        {
            if (!IsBusy)
            {
                IsBusy = true;
                StartCoroutine(Answer(code));
            }
        }

        private IEnumerator Answer(string code)
        {
            yield return new WaitForSeconds(stepSeconds);
            IsBusy = false;
            if (!Game.Shared.Rooms.RoomCode.TryNormalize(code, out var normalized))
            {
                RequestFailed?.Invoke(LobbyErrorText.Describe(LobbyErrors.InvalidCode));
            }
            else if (normalized[0] == '2')
            {
                RequestFailed?.Invoke(LobbyErrorText.Describe(LobbyErrors.RoomNotFound));
            }
            else
            {
                RoomFound?.Invoke(new RoomInfo { Code = normalized, Host = "127.0.0.1", Port = 7777 });
            }
        }

        private RoomHero FreeHero()
        {
            foreach (var hero in new[] { RoomHero.Twig, RoomHero.Bobbin, RoomHero.Ember })
            {
                if (!members.Exists(member => member.Hero == hero))
                {
                    return hero;
                }
            }

            return RoomHero.None;
        }

        private IEnumerator Run(bool fail)
        {
            yield return new WaitForSeconds(stepSeconds);
            if (fail)
            {
                Set(RoomSessionState.Offline, RoomSessionEnd.CouldNotConnect);
                yield break;
            }

            members.Clear();
            var host = iAmHost || single;
            if (!host)
            {
                members.Add(new RoomMember("플레이어 1", true, false, FreeHero()));
            }

            members.Add(new RoomMember($"플레이어 {members.Count + 1}", host, true));
            Set(RoomSessionState.InRoom, RoomSessionEnd.None);
            while (members.Count < Capacity)
            {
                yield return new WaitForSeconds(stepSeconds);
                members.Add(new RoomMember($"플레이어 {members.Count + 1}", false, false, FreeHero()));
                Changed?.Invoke();
            }
        }

        private void Set(RoomSessionState state, RoomSessionEnd end)
        {
            State = state;
            LastEnd = end;
            Changed?.Invoke();
        }
    }
}
