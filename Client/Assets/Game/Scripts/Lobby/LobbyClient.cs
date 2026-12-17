using System;
using System.Globalization;
using System.Text;
using System.Threading;
using Game.Shared;
using Game.Shared.Matchmaking;
using Game.Shared.Rooms;
using UnityEngine;
using UnityEngine.Networking;

namespace Game.Lobby
{
    /// <summary>
    /// 로비 서버 HTTP 클라이언트. 방 만들기, 방 코드로 찾기, 빠른 참가를 부르고 방 서버 주소(<see cref="RoomInfo"/>)를 받는다.
    /// 받은 Host와 Port로 방 서버에 Mirror 접속하는 일은 이 클래스 밖에서 한다.
    /// <para>
    /// 메인 스레드에서 부른다(UnityWebRequest). 결과는 늘 <see cref="LobbyResult{T}"/>로 돌려주고 예외를 던지지 않는다.
    /// 다만 cancellationToken이 취소되면 요청을 끊고 <see cref="OperationCanceledException"/>을 던진다.
    /// </para>
    /// <para>
    /// 방 만들기와 빠른 참가는 로비 서버가 방 서버 준비(최대 30초)를 기다린 뒤 응답하므로 시간 제한을 그보다 길게 둔다.
    /// HTTP 주소를 쓰려면 Player Settings의 "Allow downloads over HTTP"가 허용돼 있어야 한다.
    /// </para>
    /// </summary>
    public sealed class LobbyClient
    {
        /// <summary>요청 하나의 기본 시간 제한, 초. 로비 서버의 방 서버 준비 대기(30초)보다 길다.</summary>
        public const int DefaultTimeoutSeconds = 45;

        private readonly int timeoutSeconds;

        public LobbyClient(string baseUrl, int timeoutSeconds = DefaultTimeoutSeconds)
        {
            if (!LobbyServerAddress.TryNormalize(baseUrl, out var normalized))
            {
                throw new ArgumentException("로비 서버 주소는 http(s) 절대 주소여야 한다: " + baseUrl, nameof(baseUrl));
            }

            if (timeoutSeconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            }

            BaseUrl = normalized;
            this.timeoutSeconds = timeoutSeconds;
        }

        /// <summary>끝에 '/'가 없는 로비 서버 주소.</summary>
        public string BaseUrl { get; }

        /// <summary>친구용 방을 만든다. 싱글도 이 요청으로 1인 방을 만든다. 성공하면 방 코드와 방 서버 주소.</summary>
        public Awaitable<LobbyResult<RoomInfo>> CreateRoomAsync(CancellationToken cancellationToken = default)
        {
            var body = JsonUtility.ToJson(new CreateRoomRequest { ProtocolVersion = ProtocolVersion.Current });
            return SendRoomAsync(UnityWebRequest.kHttpVerbPOST, LobbyApiPaths.Rooms, body, cancellationToken);
        }

        /// <summary>
        /// 방 코드로 방을 찾는다. 사용자가 입력한 값을 그대로 넘겨도 된다(앞뒤 공백, 소문자 허용).
        /// 형식이 틀리면 요청을 보내지 않고 <see cref="LobbyErrors.InvalidCode"/>로 실패한다.
        /// </summary>
        public Awaitable<LobbyResult<RoomInfo>> FindRoomAsync(string code, CancellationToken cancellationToken = default)
        {
            if (!RoomCode.TryNormalize(code, out var normalized))
            {
                return Completed(LobbyResult<RoomInfo>.Failure(LobbyErrors.InvalidCode, "방 코드 형식이 틀렸다.", 0));
            }

            return SendRoomAsync(UnityWebRequest.kHttpVerbGET, FindRoomPath(normalized), null, cancellationToken);
        }

        /// <summary>빠른 참가. 자리가 남은 공개 방에 들어가거나 새 공개 방이 열린다.</summary>
        public Awaitable<LobbyResult<RoomInfo>> QuickMatchAsync(CancellationToken cancellationToken = default)
        {
            var body = JsonUtility.ToJson(new QuickMatchRequest { ProtocolVersion = ProtocolVersion.Current });
            return SendRoomAsync(UnityWebRequest.kHttpVerbPOST, LobbyApiPaths.QuickMatch, body, cancellationToken);
        }

        /// <summary>정리된 코드로 찾기 경로(쿼리에 프로토콜 버전 포함).</summary>
        internal static string FindRoomPath(string normalizedCode)
        {
            return LobbyApiPaths.Room(normalizedCode) + "?" + LobbyApiPaths.ProtocolVersionQuery + "="
                   + ProtocolVersion.Current.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>방 정보를 받는 요청. 필수 값(코드, 호스트, 포트)이 빠진 성공 응답은 <see cref="LobbyClientErrors.InvalidResponse"/>.</summary>
        private Awaitable<LobbyResult<RoomInfo>> SendRoomAsync(string method, string path, string jsonBody,
            CancellationToken cancellationToken)
        {
            return SendAsync<RoomInfo>(method, path, jsonBody, LobbyResponseParser.IsCompleteRoom, cancellationToken);
        }

        private async Awaitable<LobbyResult<T>> SendAsync<T>(string method, string path, string jsonBody,
            Func<T, bool> isComplete, CancellationToken cancellationToken) where T : class
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var request = new UnityWebRequest(BaseUrl + path, method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = timeoutSeconds,
            };

            if (jsonBody != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
                request.SetRequestHeader("Content-Type", "application/json");
            }

            try
            {
                using (cancellationToken.Register(request.Abort))
                {
                    await request.SendWebRequest();
                }
            }
            catch (InvalidOperationException exception)
            {
                // 보내기 전에 막혔다(예: HTTP 주소가 Player Settings에서 허용되지 않음).
                return LobbyResult<T>.Failure(LobbyClientErrors.NetworkError, exception.Message, 0);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var transportError = request.result == UnityWebRequest.Result.ConnectionError
                                 || request.result == UnityWebRequest.Result.DataProcessingError
                ? request.error ?? "연결 실패"
                : null;
            return LobbyResponseParser.Parse(request.responseCode, request.downloadHandler?.text, transportError, isComplete);
        }

        private static async Awaitable<LobbyResult<RoomInfo>> Completed(LobbyResult<RoomInfo> result)
        {
            await Awaitable.NextFrameAsync();
            return result;
        }
    }
}
