using System;
using System.Threading;
using Game.Shared;
using Game.Shared.Rooms;
using UnityEngine;

namespace Game.Lobby
{
    /// <summary>
    /// 방 만들기, 방 코드 입장, 빠른 참가를 화면에서 쓰기 쉽게 묶는다. 한 번에 요청 하나만 보낸다.
    /// 방 서버 주소를 받으면 <see cref="RoomFound"/>를 알린다. 그 주소로 방 서버에 Mirror 접속하는 일은 구독하는 쪽이 한다.
    /// <para>로비 서버 주소: 화면에서 정한 값(<see cref="UseServerUrl"/>), 없으면 실행 인자 <c>-lobbyUrl</c>, 없으면 인스펙터의 값.</para>
    /// </summary>
    public sealed class RoomFinder : MonoBehaviour, IRoomFinder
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

        // UseServerUrl로 화면에서 주소를 정했다. 그 뒤로는 실행 인자보다 이 주소를 쓴다.
        private bool urlChosenOnScreen;

        /// <summary>방 서버 주소를 받았다. 인자는 방 코드, 방 서버 Host·Port가 든 방 정보.</summary>
        public event Action<RoomInfo> RoomFound;

        /// <summary>요청이 실패했다. 인자는 <see cref="ErrorText"/>와 같다.</summary>
        public event Action<string> RequestFailed;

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
            TryCreateClient(out _);
        }

        /// <summary>테스트용: 인스펙터의 로비 서버 주소를 바꾸고 다음 요청에서 클라이언트를 새로 만든다.</summary>
        internal void SetServerUrl(string url)
        {
            lobbyServerUrl = url;
            client = null;
        }

        /// <summary>
        /// 화면에서 입력한 로비 서버 주소로 바꾼다. 실행 인자 <c>-lobbyUrl</c>보다 우선한다.
        /// 보내는 중인 요청은 그만둔다. http(s) 절대 주소가 아니면 바꾸지 않고 false.
        /// </summary>
        public bool UseServerUrl(string url)
        {
            if (!LobbyAddress.TryNormalize(url, out var normalized))
            {
                return false;
            }

            Cancel();
            lobbyServerUrl = normalized;
            urlChosenOnScreen = true;
            client = null;
            return true;
        }

        /// <summary>
        /// 로비 서버 클라이언트를 만든다. 주소가 http(s) 절대 주소가 아니면 만들지 않고 이유를 돌려준다.
        /// Awake에서 실패해도 요청마다 다시 시도하므로, 요청은 실패로 끝나고 요청 중 상태에 남지 않는다.
        /// </summary>
        private bool TryCreateClient(out string reason)
        {
            reason = null;
            if (client != null)
            {
                return true;
            }

            var url = urlChosenOnScreen
                ? lobbyServerUrl
                : LobbyServerAddress.Resolve(Environment.GetCommandLineArgs(), lobbyServerUrl);
            try
            {
                client = new LobbyClient(url, timeoutSeconds);
                return true;
            }
            catch (ArgumentException exception)
            {
                reason = exception.Message;
                Debug.LogWarning($"[Lobby] 로비 서버 클라이언트를 만들지 못했다: {reason}", this);
                return false;
            }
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

        /// <summary>
        /// 요청 하나를 보내고 결과로 상태를 바꾼다. 어떤 경우에도 요청 중 상태로 남지 않는다:
        /// 결과가 오면 Found·Failed, 취소되면 Idle, 예상하지 못한 예외면 Failed(<see cref="LobbyClientErrors.Unexpected"/>).
        /// </summary>
        internal async void Run(Func<CancellationToken, Awaitable<LobbyResult<RoomInfo>>> send)
        {
            if (IsBusy)
            {
                return;
            }

            Room = null;
            Error = null;
            if (!TryCreateClient(out var reason))
            {
                Fail(LobbyClientErrors.InvalidAddress, reason);
                return;
            }

            pending = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            var mine = pending;
            Current = Status.Busy;

            LobbyResult<RoomInfo> result;
            try
            {
                result = await send(mine.Token);
            }
            catch (OperationCanceledException)
            {
                // Cancel로 끝났으면 이미 Idle이다. 오브젝트가 없어지는 중이라 끊겼다면 여기서 Idle로 되돌린다.
                if (ClearPending(mine))
                {
                    Current = Status.Idle;
                }

                return;
            }
            catch (Exception exception)
            {
                if (ClearPending(mine))
                {
                    Debug.LogException(exception, this);
                    Fail(LobbyClientErrors.Unexpected, exception.Message);
                }

                return;
            }

            // Cancel 뒤에 새 요청이 시작됐다면 이 결과는 버린다.
            if (!ClearPending(mine))
            {
                return;
            }

            if (!result.IsSuccess)
            {
                Fail(result.Error, result.Message);
                return;
            }

            Current = Status.Found;
            Room = result.Value;
            Debug.Log($"[Lobby] 방 {Room.Code} → {Room.Host}:{Room.Port} ({Room.PlayerCount}/{Room.MaxPlayers})");
            RoomFound?.Invoke(Room);
        }

        /// <summary>이 요청이 아직 지금 요청이면 정리하고 true. Cancel됐거나 새 요청으로 바뀌었으면 false.</summary>
        private bool ClearPending(CancellationTokenSource mine)
        {
            if (mine != pending)
            {
                return false;
            }

            pending.Dispose();
            pending = null;
            return true;
        }

        private void Fail(string error, string message)
        {
            Current = Status.Failed;
            Error = error;
            Debug.LogWarning($"[Lobby] 실패 {error}: {message}", this);
            RequestFailed?.Invoke(ErrorText);
        }
    }
}
