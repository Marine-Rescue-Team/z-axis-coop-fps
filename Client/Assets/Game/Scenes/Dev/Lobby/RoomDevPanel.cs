using Game.Core;
using Game.Net;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Game.Dev.Lobby
{
    /// <summary>
    /// 방에 들어간 뒤의 개발용 임시 화면: 판 상태, 인원, 방장, 시작(F1), 나가기(F2). 접속 화면(#201)이 생기면 지운다.
    /// RoomNetworkManager와 같은 오브젝트에 두어 게임 씬에서도 남는다. 게임 씬에서는 커서가 잠기므로 키로도 누를 수 있다.
    /// 연결이 끝나면 Lobby 씬을 다시 연다. 이 씬은 빌드 설정에 없으므로 Mirror의 offlineScene을 쓰지 않는다.
    /// </summary>
    [RequireComponent(typeof(RoomNetworkManager))]
    public sealed class RoomDevPanel : MonoBehaviour
    {
        private const string LobbyScenePath = "Assets/Game/Scenes/Dev/Lobby/Lobby.unity";

        private RoomNetworkManager network;
        private bool returning;

        private void Awake()
        {
            network = GetComponent<RoomNetworkManager>();
        }

        private void Update()
        {
            var inMatchScene = SceneManager.GetActiveScene().path == network.onlineScene;
            if (NetworkServer.active || !inMatchScene || returning)
            {
                return;
            }

            if (!NetworkClient.active)
            {
                ReturnToLobby();
                return;
            }

            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.f1Key.wasPressedThisFrame && MatchSync.Current != null)
            {
                MatchSync.Current.RequestStart();
            }

            if (keyboard.f2Key.wasPressedThisFrame)
            {
                network.Leave();
            }
        }

        // 씬에 새 RoomNetworkManager가 있으므로 남아 있던 이 오브젝트는 없앤다.
        private void ReturnToLobby()
        {
            returning = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Destroy(gameObject);
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneAsyncInPlayMode(LobbyScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadSceneAsync(LobbyScenePath);
#endif
        }

#if !UNITY_SERVER || UNITY_EDITOR
        private void OnGUI()
        {
            var sync = MatchSync.Current;
            if (NetworkServer.active || sync == null)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(16, 16, 260, 130), GUI.skin.box);
            GUILayout.Label($"방: {Describe(sync)}, {sync.PlayerCount}명{(sync.IsLocalHost ? ", 내가 방장" : string.Empty)}");
            if (sync.CanStart && GUILayout.Button("시작 (F1)"))
            {
                sync.RequestStart();
            }

            if (GUILayout.Button("나가기 (F2)"))
            {
                network.Leave();
            }

            GUILayout.EndArea();
        }
#endif

        private static string Describe(MatchSync sync)
        {
            switch (sync.State)
            {
                case MatchState.Waiting: return "대기 중";
                case MatchState.InProgress: return "진행 중";
                case MatchState.Won: return "승리";
                default: return $"패배({sync.EndReason})";
            }
        }
    }
}
