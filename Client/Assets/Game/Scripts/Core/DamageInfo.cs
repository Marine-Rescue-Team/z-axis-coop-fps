using System.Numerics;

namespace Game.Core
{
    /// <summary>한 번의 피해. 가해자는 없을 수 있다(환경 피해 등). 종류는 반드시 정한다.</summary>
    public readonly struct DamageInfo
    {
        public readonly int Amount;
        public readonly DamageKind Kind;
        public readonly Unit Attacker;

        /// <summary>
        /// 피해가 맞은 쪽을 미는 방향(길이 1, #267). 총알·투사체는 날아온 방향, 폭발은 중심에서 바깥쪽, 돌진은 돌진 방향.
        /// 방향이 없는 피해(환경 피해, 시험용 피해 등)는 Vector3.Zero다. 표시(쓰러지는 방향)에만 쓰고 규칙은 이 값을 보지 않는다.
        /// </summary>
        public readonly Vector3 Direction;

        /// <summary>방향이 있는 피해인지.</summary>
        public bool HasDirection => Direction != Vector3.Zero;

        public DamageInfo(int amount, DamageKind kind, Unit attacker = null)
            : this(amount, kind, attacker, Vector3.Zero)
        {
        }

        /// <summary>
        /// 방향이 있는 피해. direction은 길이와 상관없이 길이 1로 맞춘다. 0이거나 NaN·무한대가 섞이면 방향 없음(Vector3.Zero)이다.
        /// </summary>
        public DamageInfo(int amount, DamageKind kind, Unit attacker, Vector3 direction)
        {
            Amount = amount;
            Kind = kind;
            Attacker = attacker;
            Direction = Normalize(direction);
        }

        private static Vector3 Normalize(Vector3 direction)
        {
            var length = direction.Length();
            return length > 1e-6f && !float.IsInfinity(length) && !float.IsNaN(length) ? direction / length : Vector3.Zero;
        }
    }
}
