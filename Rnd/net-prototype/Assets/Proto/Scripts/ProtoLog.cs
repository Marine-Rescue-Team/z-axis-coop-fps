using Mirror;
using UnityEngine;

namespace Proto
{
    /// <summary>측정 로그. 한 줄 형식: [PROTO][태그] t=서버시각 내용 → 여러 PC의 로그를 시각으로 비교한다.</summary>
    public static class ProtoLog
    {
        public static void Write(string message)
        {
            Debug.Log($"[PROTO][{ProtoArgs.Tag}] t={NetworkTime.time:0.000} {message}");
        }
    }
}
