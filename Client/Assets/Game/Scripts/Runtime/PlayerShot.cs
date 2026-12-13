using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>PlayerWeapon이 한 발 쏜 결과. 효과와 HUD가 쓴다.</summary>
    public readonly struct PlayerShot
    {
        /// <summary>사격 레이의 원점(조준 카메라 위치). 카메라가 없으면 Vector3.zero.</summary>
        public Vector3 Origin { get; }

        /// <summary>
        /// 사격 레이의 방향(길이 1). 탄 퍼짐으로 흩뜨린 뒤의 실제 방향이다.
        /// 빗나가도 들어 있어, 표시가 궤적 끝(원점 + 방향 × 길이)을 정할 수 있다.
        /// 카메라가 없으면 Vector3.zero.
        /// </summary>
        public Vector3 Direction { get; }

        /// <summary>맞은 지점. 아무것도 맞지 않았으면 null.</summary>
        public Vector3? HitPoint { get; }

        /// <summary>맞은 콜라이더. 아무것도 맞지 않았으면 null.</summary>
        public Collider Collider { get; }

        /// <summary>카메라에서 맞은 지점까지의 거리, m. 맞지 않았으면 0.</summary>
        public float Distance { get; }

        /// <summary>피해 대상을 맞혔을 때 코어가 돌려준 결과. 벽처럼 피해 대상이 아니거나 빗나갔으면 null.</summary>
        public AttackHitResult? Result { get; }

        /// <summary>코어에 넘긴 명중 부위. 피해 대상을 맞히지 않았으면 Body.</summary>
        public HitZone Zone { get; }

        public PlayerShot(Vector3 origin, Vector3 direction, Vector3? hitPoint, Collider collider, float distance,
            AttackHitResult? result, HitZone zone = HitZone.Body)
        {
            Origin = origin;
            Direction = direction;
            HitPoint = hitPoint;
            Collider = collider;
            Distance = distance;
            Result = result;
            Zone = zone;
        }
    }
}
