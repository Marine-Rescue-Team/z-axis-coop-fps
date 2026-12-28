namespace Game.Runtime
{
    /// <summary>
    /// 스킬 자리(스킬 1, 스킬 2, 궁극기) 하나의 표시용 값(#212). 캐릭터와 상관없이 같은 모양이다. default는 비어 있는 자리다.
    /// 재사용 대기는 효과가 끝난 순간부터 센다(#106). 그래서 켜져 있는 동안 CooldownRemaining은 Cooldown 전체 그대로이고,
    /// 표시는 IsActive를 먼저 보고 ActiveRemaining을 보여야 한다.
    /// </summary>
    public readonly struct AbilitySlotState
    {
        /// <summary>그 자리에 스킬이 있는지. false면 나머지 값은 의미 없다.</summary>
        public bool IsAssigned { get; }

        /// <summary>화면에 보일 이름(캐릭터 데이터가 정한다). 없으면 빈 문자열.</summary>
        public string Name { get; }

        /// <summary>효과가 켜져 있는지.</summary>
        public bool IsActive { get; }

        /// <summary>지속 남은 시간, 초. 켜져 있지 않으면 0.</summary>
        public float ActiveRemaining { get; }

        /// <summary>지속 시간 전체, 초.</summary>
        public float Duration { get; }

        /// <summary>재사용 대기 남은 시간, 초. 켜져 있는 동안에는 Cooldown 전체다(끝난 순간부터 센다).</summary>
        public float CooldownRemaining { get; }

        /// <summary>재사용 대기 전체, 초.</summary>
        public float Cooldown { get; }

        /// <summary>지금 쓸 수 있는지(살아 있음, 공용 간격, 재사용 대기, 궁극기는 게이지 가득까지 모두 본 값).</summary>
        public bool CanUse { get; }

        public AbilitySlotState(string name, bool isActive, float activeRemaining, float duration,
            float cooldownRemaining, float cooldown, bool canUse)
        {
            IsAssigned = true;
            Name = name ?? string.Empty;
            IsActive = isActive;
            ActiveRemaining = activeRemaining;
            Duration = duration;
            CooldownRemaining = cooldownRemaining;
            Cooldown = cooldown;
            CanUse = canUse;
        }
    }
}
