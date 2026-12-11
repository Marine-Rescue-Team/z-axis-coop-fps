using System;
using System.Threading;
using Game.Shared.Rooms;
using UnityEngine;

namespace Game.Lobby
{
    /// <summary>
    /// 방 만들기, 방 코드 입장, 빠른 참가를 화면에서 쓰기 쉽게 묶는다. 한 번에 요청 하나만 보낸다.
    /// 방 서버 주소를 받으면 <see cref="RoomFound"/>를 알린다. 그 주소로 방 서버에 Mirror 접속하는 일은 구독하는 쪽이 한다.
    /// <para>로비 서버 주소: 실행 인자 <c>-lobbyUrl</c>이 있으면 그 값, 없으면 인스펙터의 값.</para>
    /// </summary>
    public sealed class RoomFinder : MonoBehaviour
    {
        public enum Status
        {
            Idle,
            Busy,
            Found,
            Failed,
        }

        [SerializeField] private string lobbyServerUrl = LobbyServerAddress.Default;
        [SerializeField, Min(1)] private int timeoutSeconds = LobbyClient.DefaultTimeoutSeconds;

        private LobbyClient client;
        private CancellationTokenSource pending;

        /// <summary>방 서버 주소를 받았다. 인자는 방 코드, 방 서버 Host·Port가 든 방 정보.</summary>
        public event Action<RoomInfo> RoomFound;

        public Status Current { get; private set; } = Status.Idle;

        /// <summary>마지막으로 받은 방. <see cref="Status.Found"/>일 때만 있다.</summary>
        public RoomInfo Room { get; private set; }

        /// <summary>마지막 실패의 오류 코드. <see cref="Status.Failed"/>일 때만 있다.</summary>
        public string Error { get; private set; }

        /// <summary>마지막 실패를 사용자에게 보일 문구.</summary>
        public string ErrorText => LobbyErrorText.Describe(Error);

        public string ServerUrl => client?.BaseUrl ?? lobbyServerUrl;

        public bool IsBusy => Current == Status.Busy;

        private void Awake()
        {
            var url = LobbyServerAddress.Resolve(Environment.GetCommandLineArgs(), lobbyServerUrl);
            client = new LobbyClient(url, timeoutSeconds);
        }

        private void OnDestroy()
        {
            Cancel();
        }

        /// <summary>친구용 방(싱글 포함)을 만든다.</summary>
        public void CreateRoom()
        {
            Run(token => client.CreateRoomAsync(token));
        }

        /// <summary>입력한 방 코드로 들어갈 방을 찾는다.</summary>
        public void JoinByCode(string code)
        {
            Run(token => client.FindRoomAsync(code, token));
        }

        /// <summary>빠른 참가.</summary>
        public void QuickMatch()
        {
            Run(token => client.QuickMatchAsync(token));
        }

        /// <summary>보내는 중인 요청을 그만둔다. 결과는 버린다.</summary>
        public void Cancel()
        {
            if (pending == null)
            {
                return;
            }

            pending.Cancel();
            pending.Dispose();
            pending = null;
            if (Current == Status.Busy)
            {
                Current = Status.Idle;
            }
        }

        private async void Run(Func<CancellationToken, Awaitable<LobbyResult<RoomInfo>>> send)
        {
            if (IsBusy)
            {
                return;
            }

            pending = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            var mine = pending;
            Current = Status.Busy;
            Room = null;
            Error = null;

            LobbyResult<RoomInfo> result;
            try
            {
                result = await send(mine.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            // Cancel 뒤에 새 요청이 시작됐다면 이 결과는 버린다.
            if (mine != pending)
            {
                return;
            }

            pending.Dispose();
            pending = null;
            if (!result.IsSuccess)
            {
                Current = Status.Failed;
                Error = result.Error;
                Debug.LogWarning($"[Lobby] {result}");
                return;
            }

            Current = Status.Found;
            Room = result.Value;
            Debug.Log($"[Lobby] 방 {Room.Code} → {Room.Host}:{Room.Port} ({Room.PlayerCount}/{Room.MaxPlayers})");
            RoomFound?.Invoke(Room);
        }
    }
}
