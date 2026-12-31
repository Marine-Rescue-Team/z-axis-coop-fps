using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 유닛 하나의 상태를 서버에서 클라로 보내는 값(#194). Unit.CaptureSnapshot으로 꺼내고 복제 유닛에 Unit.ApplySnapshot으로 적용한다.
    /// 플레이어와 적이 함께 쓴다. 위치는 들어 있지 않다(위치 동기화가 따로 맞춘다).
    /// 네트워크 직렬화가 공개 필드만 보므로 속성이 아니라 필드로 둔다.
    /// </summary>
    public readonly struct UnitSnapshot
    {
        public readonly int Health;
        public readonly int MaxHealth;
        public readonly UnitLifeState State;

        /// <summary>꺼낸 순간의 남은 무적 시간, 초. 받은 쪽이 스스로 줄이므로(Unit.TickReplica) 줄어들 때마다 보내지 않는다.</summary>
        public readonly float InvincibleRemaining;

        /// <summary>마지막으로 쓰러뜨린 피해의 방향(Unit.DownedDirection).</summary>
        public readonly Vector3 DownedDirection;

        /// <summary>게임에서 완전히 빠졌는지.</summary>
        public readonly bool Removed;

        /// <summary>꺼낸 순간의 남은 기절 시간, 초. 무적처럼 받은 쪽이 스스로 줄인다.</summary>
        public readonly float StunRemaining;

        /// <summary>기절이 걸리거나 늘어난 횟수(Unit.StunCount). 남은 시간만으로는 새로 걸린 기절을 알 수 없다.</summary>
        public readonly int StunCount;

        public UnitSnapshot(int health, int maxHealth, UnitLifeState state, float invincibleRemaining = 0f,
            Vector3 downedDirection = default, bool removed = false, float stunRemaining = 0f, int stunCount = 0)
        {
            Health = health;
            MaxHealth = maxHealth;
            State = state;
            InvincibleRemaining = invincibleRemaining;
            DownedDirection = downedDirection;
            Removed = removed;
            StunRemaining = stunRemaining;
            StunCount = stunCount;
        }

        /// <summary>남은 무적과 기절 시간만 빼고 같은지. 같으면 다시 보낼 필요가 없다(무적은 되살아날 때만 새로 생기고 그때 State가 바뀐다. 기절은 걸릴 때 StunCount가 바뀐다).</summary>
        public bool EqualsExceptTime(UnitSnapshot other)
        {
            return Health == other.Health && MaxHealth == other.MaxHealth && State == other.State
                && DownedDirection == other.DownedDirection && Removed == other.Removed && StunCount == other.StunCount;
        }
    }
}
