using System.Numerics;

namespace Game.Core
{
    /// <summary>쏜 PC가 권한 쪽에 알리는 무기 동작.</summary>
    public enum WeaponAction
    {
        /// <summary>한 발을 쐈다. 빗나간 발도 알린다.</summary>
        Shot,

        /// <summary>재장전을 시작했다.</summary>
        Reload,
    }

    /// <summary>
    /// 쏜 PC가 정한 것을 권한 쪽(서버)에 알리는 값(#193). 발사와 재장전 시작을 한 번호열로 순서대로 알린다.
    /// 맞은 대상은 여기 없다. 씬의 오브젝트라 네트워크가 netId로 바꿔 함께 보낸다(PlayerWeapon.Reported의 둘째 인자).
    /// 맞은 거리도 없다. 권한 쪽은 자기가 아는 위치로 거리를 다시 재고, 표시하는 쪽은 Origin과 HitPoint로 구한다.
    /// 네트워크 직렬화가 공개 필드만 보므로 속성이 아니라 필드로 둔다.
    /// </summary>
    public readonly struct WeaponReport
    {
        /// <summary>이 캐릭터의 몇 번째 동작인지, 1부터 하나씩 는다. 결과와 탄 보정이 이 번호로 짝을 맞춘다.</summary>
        public readonly int Number;

        public readonly WeaponAction Action;

        /// <summary>사격 레이의 원점과 방향(퍼짐까지 적용한 실제 방향). 재장전이면 0.</summary>
        public readonly Vector3 Origin;

        public readonly Vector3 Direction;

        /// <summary>무엇이든(벽 포함) 맞았는지. false면 HitPoint와 Zone은 의미 없다.</summary>
        public readonly bool HasHit;

        public readonly Vector3 HitPoint;

        /// <summary>쏜 PC가 판정한 부위.</summary>
        public readonly HitZone Zone;

        public WeaponReport(int number, WeaponAction action, Vector3 origin = default, Vector3 direction = default,
            bool hasHit = false, Vector3 hitPoint = default, HitZone zone = HitZone.Body)
        {
            Number = number;
            Action = action;
            Origin = origin;
            Direction = direction;
            HasHit = hasHit;
            HitPoint = hitPoint;
            Zone = zone;
        }

        /// <summary>벡터에 NaN이나 무한대가 없는지. 다른 PC에서 온 값이라 쓰기 전에 본다.</summary>
        public bool IsFinite => Finite(Origin) && Finite(Direction) && Finite(HitPoint);

        private static bool Finite(Vector3 v)
        {
            return float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
        }
    }
}
