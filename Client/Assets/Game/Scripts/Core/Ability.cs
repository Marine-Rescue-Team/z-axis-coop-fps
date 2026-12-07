using System;

namespace Game.Core
{
    /// <summary>
    /// 스킬이나 궁극기 하나의 진행 상태(재사용 대기, 지속 시간). 시간은 Tick으로만 흐른다.
    /// 쓸 수 있는지(주인 상태, 공용 간격, 궁극기 게이지)는 AbilitySet이 정하고, 효과는 Started와 Ended를 듣는 쪽이 낸다.
    /// </summary>
    public sealed class Ability
    {
        public AbilityDefinition Definition { get; }

        /// <summary>효과가 켜져 있는지. Started와 Ended 사이.</summary>
        public bool IsActive { get; private set; }

        /// <summary>재사용 대기 남은 시간, 초. 0이면 끝났다.</summary>
        public float CooldownRemaining { get; private set; }

        /// <summary>지속 남은 시간, 초. 켜져 있지 않으면 0.</summary>
        public float ActiveRemaining { get; private set; }

        /// <summary>재사용 대기가 끝났고 효과가 꺼져 있는지.</summary>
        public bool IsReady => CooldownRemaining <= 0f && !IsActive;

        /// <summary>효과가 켜졌다. 지속과 재사용 대기는 이미 시작된 상태다.</summary>
        public event Action<Ability> Started;

        /// <summary>효과가 꺼졌다. 지속 시간이 끝났거나 Cancel로 일찍 꺼졌다.</summary>
        public event Action<Ability> Ended;

        public Ability(AbilityDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        }

        /// <summary>효과를 켠다. 조건 검사는 AbilitySet이 이미 했다. 지속 시간이 0이면 바로 끈다.</summary>
        internal void Activate()
        {
            IsActive = true;
            ActiveRemaining = Definition.Duration;
            CooldownRemaining = Definition.Cooldown;
            Started?.Invoke(this);

            if (IsActive && ActiveRemaining <= 0f)
            {
                End();
            }
        }

        /// <summary>시간을 흘려 재사용 대기와 지속을 진행한다. 0 이하나 NaN은 무시한다.</summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f))
            {
                return;
            }

            if (CooldownRemaining > 0f)
            {
                CooldownRemaining = Math.Max(0f, CooldownRemaining - deltaTime);
            }

            if (IsActive)
            {
                ActiveRemaining = Math.Max(0f, ActiveRemaining - deltaTime);
                if (ActiveRemaining <= 0f)
                {
                    End();
                }
            }
        }

        /// <summary>
        /// 켜져 있는 효과를 지속 시간 전에 끈다(Ended를 올린다). 켜져 있지 않으면 아무 일도 하지 않는다.
        /// 재사용 대기는 그대로 흐른다. 주인이 쓰러지면 바로 끝나야 하는 효과(돌진, 폭주 등)가 쓴다.
        /// </summary>
        internal void Cancel()
        {
            if (IsActive)
            {
                End();
            }
        }

        private void End()
        {
            IsActive = false;
            ActiveRemaining = 0f;
            Ended?.Invoke(this);
        }
    }
}
