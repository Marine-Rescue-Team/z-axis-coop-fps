using Game.Runtime;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 사격과 스킬이 가리키는 대상을 다른 PC에 보내는 값(#193, #195). 적은 EnemySync의 번호로, 거점과 상자는 MapSync의 번호로(#200), 플레이어는 NetworkIdentity의 netId로 가리킨다.
    /// 받은 PC에서 찾지 못하면(이미 사라짐, 네트워크 오브젝트가 아님) 대상이 없는 것으로 본다.
    /// </summary>
    public struct NetTarget
    {
        private static EnemySync enemies;
        private static MapSync map;

        /// <summary>적의 번호. 적이 아니면 0.</summary>
        public uint Enemy;

        /// <summary>거점이나 상자의 번호. 아니면 0.</summary>
        public ushort MapObject;

        /// <summary>그 밖의 대상의 netId. 없으면 0.</summary>
        public uint Object;

        /// <summary>대상이 없거나 다른 PC가 알 수 없는 오브젝트면 빈 값이다.</summary>
        public static NetTarget Of(Component target)
        {
            if (target == null)
            {
                return default;
            }

            if (target.TryGetComponent<UnitLink>(out var link) && Enemies != null && Enemies.TryGetId(link, out var id))
            {
                return new NetTarget { Enemy = id };
            }

            if (Map != null && Map.TryGetId(target, out var mapId))
            {
                return new NetTarget { MapObject = mapId };
            }

            return target.TryGetComponent<NetworkIdentity>(out var identity) ? new NetTarget { Object = identity.netId } : default;
        }

        /// <summary>이 PC의 같은 대상. 없으면 null.</summary>
        public Component Find()
        {
            if (Enemy != 0)
            {
                return Enemies != null && Enemies.TryGetEnemy(Enemy, out var link) ? link : null;
            }

            if (MapObject != 0)
            {
                return Map != null && Map.TryGet(MapObject, out var mapObject) ? mapObject : null;
            }

            if (Object == 0)
            {
                return null;
            }

            var spawned = NetworkServer.active ? NetworkServer.spawned : NetworkClient.spawned;
            return spawned.TryGetValue(Object, out var identity) ? identity : null;
        }

        // 방마다 하나이고 방이 새로 열리면 바뀐다. 파괴됐으면 다시 찾는다.
        private static EnemySync Enemies => enemies != null ? enemies : enemies = UnityEngine.Object.FindAnyObjectByType<EnemySync>();

        private static MapSync Map => map != null ? map : map = UnityEngine.Object.FindAnyObjectByType<MapSync>();
    }
}
