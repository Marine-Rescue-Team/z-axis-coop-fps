using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Game.Server.Editor
{
    /// <summary>
    /// 방 서버(데디케이트 서버, 헤드리스) 빌드 메뉴. 클라와 같은 프로젝트에서 Server 하위 대상으로 빌드한다.
    /// 결과는 Client/Builds/RoomServer-{플랫폼}/ 아래에 생긴다(git 제외). 로비 서버의 GameServer:ExecutablePath에 이 실행 파일을 넣는다.
    /// </summary>
    public static class RoomServerBuild
    {
        /// <summary>방 서버가 처음 여는 장면. 네트워크 연결을 맡는 오브젝트가 있다. 접속 화면(#201)이 생기면 그 씬으로 바꾼다.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Dev/Lobby/Lobby.unity";

        /// <summary>서버를 열면 이어서 여는 게임 씬(RoomNetworkManager의 onlineScene).</summary>
        public const string MatchScenePath = "Assets/Game/Scenes/Match/Match.unity";

        [MenuItem("Game/Build/Room Server (Windows)")]
        public static void BuildWindows()
        {
            Build(BuildTarget.StandaloneWindows64, "RoomServer-Windows/RoomServer.exe");
        }

        /// <summary>개발용 접속 화면(Lobby.unity)으로 시작하는 클라. 접속 화면(#201)이 생기기 전까지 여러 명 접속을 빌드로 확인할 때 쓴다.</summary>
        [MenuItem("Game/Build/Room Test Client (Windows)")]
        public static void BuildTestClient()
        {
            Build(BuildTarget.StandaloneWindows64, "RoomTestClient-Windows/RoomTestClient.exe", StandaloneBuildSubtarget.Player);
        }

        [MenuItem("Game/Build/Room Server (Linux)")]
        public static void BuildLinux()
        {
            Build(BuildTarget.StandaloneLinux64, "RoomServer-Linux/RoomServer.x86_64");
        }

        /// <summary>배치 모드 빌드용: Unity -batchmode -quit -executeMethod Game.Server.Editor.RoomServerBuild.BuildWindowsBatch</summary>
        public static void BuildWindowsBatch()
        {
            var report = Build(BuildTarget.StandaloneWindows64, "RoomServer-Windows/RoomServer.exe");
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        private static BuildReport Build(BuildTarget target, string relativePath,
            StandaloneBuildSubtarget subtarget = StandaloneBuildSubtarget.Server)
        {
            var location = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", relativePath);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath, MatchScenePath },
                locationPathName = location,
                target = target,
                subtarget = (int)subtarget,
                options = BuildOptions.Development,
            };

            // BuildPlayer는 에디터의 Standalone 하위 대상을 Server로 바꿔 둔다. 그대로 두면 에디터가
            // UNITY_SERVER로 컴파일돼 Play에서 서버 빌드 전용 코드가 돈다. 빌드 뒤 원래 값으로 되돌린다.
            var previousSubtarget = EditorUserBuildSettings.standaloneBuildSubtarget;
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                if (EditorUserBuildSettings.standaloneBuildSubtarget != previousSubtarget)
                {
                    EditorUserBuildSettings.standaloneBuildSubtarget = previousSubtarget;
                }
            }

            var summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[RoomServerBuild] 완료: {location} ({summary.totalSize / (1024 * 1024)} MB, {summary.totalTime.TotalSeconds:F0}초)");
            }
            else
            {
                Debug.LogError($"[RoomServerBuild] 실패({summary.result}): 오류 {summary.totalErrors}개. 콘솔을 확인한다.");
            }

            return report;
        }
    }
}
