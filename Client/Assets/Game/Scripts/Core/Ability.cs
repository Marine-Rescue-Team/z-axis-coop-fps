using System;

namespace Game.Core
{
    /// <summary>
    /// 스킬이나 궁극기 하나의 진행 상태(재사용 대기, 지속 시간). 시간은 Tick으로만 흐른다.
    /// 쓸 수 있는지(주인 상태, 공용 간격, 궁극기 게이지)는 AbilitySet이 정하고, 효과는 Started와 Ended를 듣는 쪽이 낸다.
    /// 재사용 대기는 효과가 끝난 순간부터 전체를 센다(지속 시간이 다 된 경우, Cancel로 일찍 끝난 경우 모두).
    /// 효과가 켜져 있는 동안에는 흐르지 않는다. 지속 시간이 0이면 쓰는 순간이 끝난 순간이다.
    /// </summary>
    public sealed class Ability
    {
        public AbilityDefinition Definition { get; private set; }

        /// <summary>효과가 켜져 있는지. Started와 Ended 사이.</summary>
        public bool IsActive { get; private set; }

        /// <summary>
        /// 재사용 대기 남은 시간, 초. 0이면 끝났다.
        /// 효과가 켜져 있는 동안에는 Definition.Cooldown 그대로다(끝나는 순간부터 셀 전체 값, 줄지 않는다).
        /// 이때 IsReady는 IsActive 때문에 false다.
        /// </summary>
        public float CooldownRemaining { get; private set; }

        /// <summary>지속 남은 시간, 초. 켜져 있지 않으면 0.</summary>
        public float ActiveRemaining { get; private set; }

        /// <summary>재사용 대기가 끝났고 효과가 꺼져 있는지.</summary>
        public bool IsReady => CooldownRemaining <= 0f && !IsActive;

        /// <summary>효과가 켜졌다. 지속은 이미 시작된 상태고, 재사용 대기는 효과가 끝날 때부터 센다.</summary>
        public event Action<Ability> Started;

        /// <summary>
        /// 효과가 꺼졌다. 지속 시간이 끝났거나 Cancel로 일찍 꺼졌다.
        /// 올릴 때는 이미 IsActive false, ActiveRemaining 0, CooldownRemaining = Definition.Cooldown이다.
        /// </summary>
        public event Action<Ability> Ended;

        public Ability(AbilityDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        }

        /// <summary>
        /// 수치를 바꿔 끼운다(플레이 중 수치 조정, #158). 진행 상태는 그대로 둔다: 켜져 있는 효과의 남은 지속은 바뀌지 않고
        /// 새 지속 시간은 다음에 쓸 때부터다. 재사용 대기는 켜져 있으면 새 값 전체가 되고(끝나는 순간부터 셀 값),
        /// 세는 중이면 남은 시간을 새 값보다 길지 않게만 줄인다(늘리지 않는다).
        /// </summary>
        public void SetDefinition(AbilityDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            CooldownRemaining = IsActive ? definition.Cooldown : Math.Min(CooldownRemaining, definition.Cooldown);
        }

        /// <summary>효과를 켠다. 조건 검사는 AbilitySet이 이미 했다. 지속 시간이 0이면 바로 끈다(그 순간부터 재사용 대기를 센다).</summary>
        internal void Activate()
        {
            IsActive = true;
            ActiveRemaining = Definition.Duration;
            CooldownRemaining = Definition.Cooldown;
            Started?.Invoke(this);

            // Started를 듣는 쪽이 이미 끝냈으면(Cancel) 다시 끝내지 않는다.
            if (IsActive && ActiveRemaining <= 0f)
            {
                End();
            }
        }

        /// <summary>
        /// 시간을 흘려 지속이나 재사용 대기를 진행한다. 0 이하나 NaN은 무시한다.
        /// 켜져 있으면 지속만 줄고 재사용 대기는 흐르지 않는다. 이 Tick에 지속이 끝나면 그 순간부터 재사용 대기 전체를 세고,
        /// 이 Tick에서 지속이 끝난 뒤 남은 시간은 재사용 대기에 넣지 않는다(다음 Tick부터 흐른다).
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f))
            {
                return;
            }

            if (IsActive)
            {
                ActiveRemaining = Math.Max(0f, ActiveRemaining - deltaTime);
                if (ActiveRemaining <= 0f)
                {
                    End();
                }

                // 끝났든 아니든(Ended를 듣는 쪽이 다시 켰어도) 이 Tick의 시간은 지속에만 쓴다.
                return;
            }

            if (CooldownRemaining > 0f)
            {
                CooldownRemaining = Math.Max(0f, CooldownRemaining - deltaTime);
            }
        }

        /// <summary>켜져 있으면 남은 지속 시간을 바꾼다. 0 이하면 바로 끝낸다. 꺼져 있으면 아무 일도 하지 않는다.</summary>
        internal void SetActiveRemaining(float remaining)
        {
            if (!IsActive)
            {
                return;
            }

            ActiveRemaining = Math.Max(0f, remaining);
            if (ActiveRemaining <= 0f)
            {
                End();
            }
        }

        /// <summary>
        /// 켜져 있는 효과를 지속 시간 전에 끈다(Ended를 올린다). 켜져 있지 않으면 아무 일도 하지 않는다.
        /// 재사용 대기는 이 순간부터 전체를 센다. 주인이 쓰러지거나 막혀서 바로 끝나야 하는 효과(돌진, 폭주 등)가 쓴다.
        /// </summary>
        internal void Cancel()
        {
            if (IsActive)
            {
                End();
            }
        }

        /// <summary>
        /// 재사용 대기를 바로 끝낸다(남은 시간 0). 시험용이다(캐릭터 시험 씬의 쿨타임 초기화 모드, #154).
        /// 효과가 켜져 있는 동안에는 아무 일도 하지 않는다(효과를 끊지 않고, 끝나는 순간 다시 전체를 센다).
        /// 공용 간격과 궁극기 게이지는 건드리지 않는다.
        /// </summary>
        public void ResetCooldown()
        {
            if (!IsActive)
            {
                CooldownRemaining = 0f;
            }
        }

        // 상태를 모두 바꾼 뒤 Ended를 올린다. 듣는 쪽은 끝난 상태(재사용 대기 전체)를 본다.
        private void End()
        {
            IsActive = false;
            ActiveRemaining = 0f;
            CooldownRemaining = Definition.Cooldown;
            Ended?.Invoke(this);
        }
    }
}
