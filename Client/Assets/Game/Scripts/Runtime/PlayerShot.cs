using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>PlayerWeapon이 한 발 쏜 결과. 효과와 HUD가 쓴다.</summary>
    public readonly struct PlayerShot
    {
        /// <summary>맞은 지점. 아무것도 맞지 않았으면 null.</summary>
        public Vector3? HitPoint { get; }

        /// <summary>맞은 콜라이더. 아무것도 맞지 않았으면 null.</summary>
        public Collider Collider { get; }

        /// <summary>카메라에서 맞은 지점까지의 거리, m. 맞지 않았으면 0.</summary>
        public float Distance { get; }

        /// <summary>피해 대상을 맞혔을 때 코어가 돌려준 결과. 벽처럼 피해 대상이 아니거나 빗나갔으면 null.</summary>
        public AttackHitResult? Result { get; }

        public PlayerShot(Vector3? hitPoint, Collider collider, float distance, AttackHitResult? result)
        {
            HitPoint = hitPoint;
            Collider = collider;
            Distance = distance;
            Result = result;
        }
    }
}
