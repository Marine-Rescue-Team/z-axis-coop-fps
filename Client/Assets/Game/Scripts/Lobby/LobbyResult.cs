using Game.Shared;

namespace Game.Lobby
{
    /// <summary>
    /// 로비 서버 요청의 결과. 성공이면 Value가 있고, 실패면 Error(오류 코드)와 Message가 있다.
    /// Error는 로비 서버가 보낸 <see cref="LobbyErrors"/>의 값이거나, 요청이 서버에 닿지 못했을 때의 <see cref="LobbyClientErrors"/> 값이다.
    /// 화면 문구는 Message가 아니라 Error로 고른다.
    /// </summary>
    public readonly struct LobbyResult<T> where T : class
    {
        private LobbyResult(T value, string error, string message, long statusCode)
        {
            Value = value;
            Error = error;
            Message = message;
            StatusCode = statusCode;
        }

        public T Value { get; }
        public string Error { get; }
        public string Message { get; }

        /// <summary>HTTP 상태 코드. 서버에 닿지 못했으면 0.</summary>
        public long StatusCode { get; }

        public bool IsSuccess => Error == null;

        public static LobbyResult<T> Success(T value, long statusCode)
        {
            return new LobbyResult<T>(value, null, null, statusCode);
        }

        public static LobbyResult<T> Failure(string error, string message, long statusCode)
        {
            return new LobbyResult<T>(null, error, message, statusCode);
        }

        public override string ToString()
        {
            return IsSuccess ? $"성공({StatusCode})" : $"실패({StatusCode}) {Error}: {Message}";
        }
    }

    /// <summary>요청이 로비 서버의 판단까지 가지 못했을 때 클라가 붙이는 오류 코드.</summary>
    public static class LobbyClientErrors
    {
        /// <summary>서버에 연결하지 못했거나 시간 안에 응답이 없었다. 로비 서버 주소와 실행 여부를 확인한다.</summary>
        public const string NetworkError = "network_error";

        /// <summary>응답을 읽지 못했다(로비 서버가 아니거나 형식이 다르거나 필수 값이 없음).</summary>
        public const string InvalidResponse = "invalid_response";

        /// <summary>로비 서버 주소 설정이 http(s) 절대 주소가 아니다. 요청을 보내지 않았다.</summary>
        public const string InvalidAddress = "invalid_address";

        /// <summary>요청을 보내거나 결과를 처리하다 예상하지 못한 예외가 났다. 예외는 로그에 남는다.</summary>
        public const string Unexpected = "unexpected_error";
    }
}
