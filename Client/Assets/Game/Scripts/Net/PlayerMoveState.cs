using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 플레이어 이동의 한 순간(#190). 움직이는 PC가 서버로, 서버가 다른 PC로 보낸다. 위치와 자세가 어긋나지 않게 한 묶음으로 보낸다.
    /// </summary>
    public struct PlayerMoveState
    {
        // 맵보다 훨씬 큰 값, m. 내려가는 거리는 제한하지 않아서 끝을 따로 둔다.
        private const float MaxCoordinate = 10000f;

        /// <summary>서버가 자리를 정한 횟수. 값이 다르면 자리를 옮기기 전에 떠난 것이다.</summary>
        public byte Placement;

        /// <summary>보낸 순서. 순서가 바뀌어 늦게 온 것을 버린다. 내 PC → 서버에서만 쓴다.</summary>
        public uint Sequence;

        public Vector3 Position;

        /// <summary>몸의 좌우 방향, 도.</summary>
        public float Yaw;

        /// <summary>시선의 위아래 각도, 도. 아래가 양수다(PlayerLook.Pitch).</summary>
        public float Pitch;

        public bool Grounded;
        public bool Crouched;

        /// <summary>쓸 수 있는 값인지. NaN과 무한대, 터무니없이 큰 값은 false.</summary>
        public bool IsValid => IsWithin(Position.x, MaxCoordinate) && IsWithin(Position.y, MaxCoordinate)
            && IsWithin(Position.z, MaxCoordinate) && IsWithin(Yaw, 360f) && IsWithin(Pitch, 90f);

        /// <summary>자리 번호 value가 current보다 나중 것인지. 번호는 255 다음에 0으로 돌아간다.</summary>
        public static bool IsNewerPlacement(byte value, byte current)
        {
            return (sbyte)(value - current) > 0;
        }

        // NaN은 어떤 비교도 false다.
        private static bool IsWithin(float value, float limit)
        {
            return value >= -limit && value <= limit;
        }
    }
}
