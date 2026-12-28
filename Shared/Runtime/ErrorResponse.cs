using System;

namespace Game.Shared
{
    /// <summary>로비 서버가 요청을 거절할 때의 응답. Error는 <see cref="LobbyErrors"/>의 값 중 하나다.</summary>
    [Serializable]
    public sealed class ErrorResponse
    {
        public string Error;

        /// <summary>사람이 읽는 설명. 화면에 그대로 보이지 말고 Error로 문구를 고른다.</summary>
        public string Message;
    }
}
