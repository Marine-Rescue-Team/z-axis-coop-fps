using Game.Core;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>서버에 나온 적 하나(#191). 클라가 같은 적을 만드는 데 쓴다.</summary>
    public struct EnemySpawnData
    {
        /// <summary>서버가 나온 순서대로 붙인 번호. 한 방에서 다시 쓰지 않으므로, 풀에서 같은 오브젝트가 다시 나와도 다른 적이다.</summary>
        public uint Id;

        /// <summary>적 종류(EnemyTypeAsset.Id).</summary>
        public string Type;

        public Vector3 Position;

        /// <summary>몸의 좌우 방향, 도.</summary>
        public float Yaw;

        public UnitSnapshot Unit;

        /// <summary>지금 걸려 있는 강화의 표시(#354).</summary>
        public EnemyBoostFlags Boost;
    }

    /// <summary>적 하나의 한 순간 위치(#191). 여러 적을 한 묶음으로 이어 써서 보낸다.</summary>
    public struct EnemyMove
    {
        /// <summary>하나를 쓰는 데 드는 크기, 바이트.</summary>
        public const int Size = 18;

        private const float YawToShort = 65536f / 360f;

        public uint Id;
        public Vector3 Position;
        public float Yaw;

        public void Write(NetworkWriter writer)
        {
            writer.WriteUInt(Id);
            writer.WriteVector3(Position);
            writer.WriteUShort((ushort)(Mathf.RoundToInt(Mathf.Repeat(Yaw, 360f) * YawToShort) & 0xFFFF));
        }

        public static EnemyMove Read(NetworkReader reader)
        {
            return new EnemyMove
            {
                Id = reader.ReadUInt(),
                Position = reader.ReadVector3(),
                Yaw = reader.ReadUShort() / YawToShort,
            };
        }
    }
}
