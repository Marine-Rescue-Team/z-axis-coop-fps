using System;
using System.Globalization;

namespace Proto
{
    /// <summary>
    /// 명령줄 인자. 예: -mode server -port 7777 -enemies 60 -duration 120
    ///                 -mode client -address 127.0.0.1 -bot -latency 100
    /// 인자가 없으면 에디터에서 NetworkManagerHUD로 직접 고른다.
    /// </summary>
    public static class ProtoArgs
    {
        public static string Mode = "";          // server | client | "" (클라이언트 접속 화면). Host 모드는 쓰지 않는다
        public static string PlayerName = "";    // 접속 화면에 미리 채울 이름
        public static string Address = "127.0.0.1";
        public static ushort Port = 7777;
        public static int Enemies = 30;
        public static float LatencyMs = 0f;      // 0이면 지연 시뮬레이션 없음
        public static bool Bot;                  // 자동 이동·사격
        public static float Duration;            // 0이면 무한. 초가 지나면 요약을 남기고 종료
        public static string Tag = "";           // 로그 구분용 이름
        public static float ShotAt;              // 0보다 크면 이 초에 화면을 캡처
        public static string ShotPath = "proto-shot.png";

        static bool parsed;

        public static void Parse()
        {
            if (parsed) return;
            parsed = true;

            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length; i++)
            {
                var next = i + 1 < args.Length ? args[i + 1] : "";
                switch (args[i])
                {
                    case "-mode": Mode = next; break;
                    case "-address": Address = next; break;
                    case "-port": Port = ushort.Parse(next, CultureInfo.InvariantCulture); break;
                    case "-enemies": Enemies = int.Parse(next, CultureInfo.InvariantCulture); break;
                    case "-latency": LatencyMs = float.Parse(next, CultureInfo.InvariantCulture); break;
                    case "-duration": Duration = float.Parse(next, CultureInfo.InvariantCulture); break;
                    case "-tag": Tag = next; break;
                    case "-name": PlayerName = next; break;
                    case "-bot": Bot = true; break;
                    case "-shot": ShotAt = float.Parse(next, CultureInfo.InvariantCulture); break;
                    case "-shotpath": ShotPath = next; break;
                }
            }

            if (string.IsNullOrEmpty(Tag)) Tag = string.IsNullOrEmpty(Mode) ? "editor" : Mode;
        }
    }
}
