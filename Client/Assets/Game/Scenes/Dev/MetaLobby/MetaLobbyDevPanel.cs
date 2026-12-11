using Game.Net;
using Mirror;
using UnityEngine;

namespace Game.Dev.MetaLobby
{
    /// <summary>
    /// 메타 서버 연동을 확인하는 개발용 임시 화면. 실제 로비 화면이 생기면 지운다.
    /// 방 만들기, 방 코드 입장, 빠른 참가를 누르면 받은 방 코드와 방 서버 주소를 보여 주고,
    /// 그 방 서버에 Mirror로 접속한 상태를 보여 준다. 방 서버로 실행된 프로세스에서는 그리지 않는다.
    /// </summary>
    [RequireComponent(typeof(Meta.MetaLobby))]
    public sealed class MetaLobbyDevPanel : MonoBehaviour
    {
        private Meta.MetaLobby lobby;
        private RoomNetworkManager network;
        private string codeInput = string.Empty;

        private void Awake()
        {
            lobby = GetComponent<Meta.MetaLobby>();
            network = FindAnyObjectByType<RoomNetworkManager>();
        }

        private void OnGUI()
        {
            if (NetworkServer.active)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(16, 16, 360, 360), GUI.skin.box);
            GUILayout.Label("메타 서버: " + lobby.ServerUrl);

            GUI.enabled = !lobby.IsBusy;
            if (GUILayout.Button("방 만들기"))
            {
                lobby.CreateRoom();
            }

            GUILayout.BeginHorizontal();
            codeInput = GUILayout.TextField(codeInput, 8, GUILayout.Width(120));
            if (GUILayout.Button("코드로 입장"))
            {
                lobby.JoinByCode(codeInput);
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button("빠른 참가"))
            {
                lobby.QuickMatch();
            }

            GUI.enabled = lobby.IsBusy;
            if (GUILayout.Button("취소"))
            {
                lobby.Cancel();
            }

            GUI.enabled = true;
            GUILayout.Space(8);
            GUILayout.Label(Describe());
            GUILayout.Space(8);
            GUILayout.Label("방 서버 접속: " + DescribeConnection());
            if (NetworkClient.active && GUILayout.Button("방에서 나가기"))
            {
                network.StopClient();
            }

            GUILayout.EndArea();
        }

        private string Describe()
        {
            switch (lobby.Current)
            {
                case Meta.MetaLobby.Status.Busy:
                    return "요청 중… (방 서버가 뜰 때까지 기다릴 수 있음)";
                case Meta.MetaLobby.Status.Found:
                    var room = lobby.Room;
                    return $"방 코드: {room.Code}\n방 서버: {room.Host}:{room.Port}\n"
                           + $"상태: {room.State}, 인원 {room.PlayerCount}/{room.MaxPlayers}";
                case Meta.MetaLobby.Status.Failed:
                    return $"실패: {lobby.ErrorText}\n({lobby.Error})";
                default:
                    return "대기";
            }
        }

        private string DescribeConnection()
        {
            if (network == null)
            {
                return "RoomNetworkManager 없음";
            }

            if (NetworkClient.isConnected)
            {
                return $"연결됨 ({network.networkAddress}, 방 {network.TargetRoom?.Code})";
            }

            return NetworkClient.active ? "연결 중…" : "연결 안 됨";
        }
    }
}
