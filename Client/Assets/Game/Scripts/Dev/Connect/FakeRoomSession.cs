using System;
using System.Collections;
using System.Collections.Generic;
using Game.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Dev.Connect
{
    /// <summary>
    /// 서버 없이 접속 화면을 보는 가짜 방(ConnectDev 씬). 어느 주소든 잠시 뒤 접속되고 나머지 사람이 차례로 들어온다.
    /// 주소에 fail을 넣으면 접속에 실패한다. 시작하면 Match 씬을 연다.
    /// </summary>
    public sealed class FakeRoomSession : MonoBehaviour, IRoomSession
    {
        private const string FailHost = "fail";
        private const string MatchScene = "Match";

        [Tooltip("켜면 내가 방장이다. 끄면 다른 사람이 방장이라 시작 버튼이 보이지 않는다.")]
        [SerializeField] private bool iAmHost = true;

        [SerializeField, Min(1)] private int capacity = 3;

        [Tooltip("접속하는 데와, 한 사람씩 들어오는 데 걸리는 초.")]
        [SerializeField, Min(0f)] private float stepSeconds = 1f;

        private readonly List<RoomMember> members = new List<RoomMember>();

        public RoomSessionState State { get; private set; }

        public RoomSessionEnd LastEnd { get; private set; }

        public IReadOnlyList<RoomMember> Members => members;

        public int Capacity => capacity;

        public event Action Changed;

        public void Connect(string host, ushort port)
        {
            if (State != RoomSessionState.Offline)
            {
                return;
            }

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

        private IEnumerator Run(bool fail)
        {
            yield return new WaitForSeconds(stepSeconds);
            if (fail)
            {
                Set(RoomSessionState.Offline, RoomSessionEnd.CouldNotConnect);
                yield break;
            }

            members.Clear();
            if (!iAmHost)
            {
                members.Add(new RoomMember("플레이어 1", true, false));
            }

            members.Add(new RoomMember($"플레이어 {members.Count + 1}", iAmHost, true));
            Set(RoomSessionState.InRoom, RoomSessionEnd.None);
            while (members.Count < capacity)
            {
                yield return new WaitForSeconds(stepSeconds);
                members.Add(new RoomMember($"플레이어 {members.Count + 1}", false, false));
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
