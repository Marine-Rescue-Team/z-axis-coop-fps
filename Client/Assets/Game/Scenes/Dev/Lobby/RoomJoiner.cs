using Game.Lobby;
using Game.Net;
using Game.Shared.Rooms;
using UnityEngine;

namespace Game.Dev.Lobby
{
    /// <summary>
    /// 로비 서버가 방 서버 주소를 알려 주면(<see cref="RoomFinder.RoomFound"/>) 그 방 서버에 접속한다.
    /// 클라 쪽 연결이라 Game.Net(서버·클라 공용)에 두지 않는다. 실제 로비 화면이 생기면 그쪽으로 옮긴다.
    /// </summary>
    public sealed class RoomJoiner : MonoBehaviour
    {
        [SerializeField] private RoomFinder lobby;
        [SerializeField] private RoomNetworkManager network;

        private void OnEnable()
        {
            lobby.RoomFound += OnRoomFound;
        }

        private void OnDisable()
        {
            lobby.RoomFound -= OnRoomFound;
        }

        private void OnRoomFound(RoomInfo room)
        {
            network.ConnectTo(room);
        }
    }
}
