using Game.Meta;
using Game.Shared.Rooms;
using UnityEngine;

namespace Game.Net
{
    /// <summary>메타 서버가 방 서버 주소를 알려 주면(<see cref="MetaLobby.RoomFound"/>) 그 방 서버에 접속한다.</summary>
    public sealed class MetaRoomJoiner : MonoBehaviour
    {
        [SerializeField] private MetaLobby lobby;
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
