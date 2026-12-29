using System;

namespace Game.Core
{
    /// <summary>보스가 이번에 쓸 기술.</summary>
    public enum BossSkillKind
    {
        None,
        Skill,
        Ultimate,
    }

    /// <summary>
    /// 보스 셋이 함께 쓰는 기술 사용 규칙(기획서 "보스 공통 규칙"). 스킬은 등장하고 firstSkillDelay초 뒤에 처음 쓰고,
    /// 궁극기는 대기시간이 한 번 다 찬 뒤 처음 쓴다. 대기시간이 차면 바로 쓰고, 둘이 함께 준비되면 궁극기를 먼저 쓴다.
    /// 준비됐지만 쓸 수 없으면(예: 북이 아직 남아 있음) 준비된 채로 기다리고, 대기시간은 쓴 순간부터 다시 흐른다.
    /// </summary>
    public sealed class BossSkillClock
    {
        private readonly float skillCooldown;
        private readonly float ultimateCooldown;

        /// <summary>스킬을 쓸 수 있을 때까지 남은 시간, 초.</summary>
        public float SkillRemaining { get; private set; }

        /// <summary>궁극기를 쓸 수 있을 때까지 남은 시간, 초.</summary>
        public float UltimateRemaining { get; private set; }

        public BossSkillClock(float firstSkillDelay, float skillCooldown, float ultimateCooldown)
        {
            SkillRemaining = Check(firstSkillDelay, true, nameof(firstSkillDelay));
            this.skillCooldown = Check(skillCooldown, false, nameof(skillCooldown));
            this.ultimateCooldown = Check(ultimateCooldown, false, nameof(ultimateCooldown));
            UltimateRemaining = ultimateCooldown;
        }

        /// <summary>시간을 흘린다. 0 이하, NaN, 무한대는 무시한다.</summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            SkillRemaining = Math.Max(0f, SkillRemaining - deltaTime);
            UltimateRemaining = Math.Max(0f, UltimateRemaining - deltaTime);
        }

        /// <summary>지금 쓸 기술. canUse는 각 기술을 지금 쓸 수 있는 상황인지다. 고르기만 하고 대기시간은 Use가 시작한다.</summary>
        public BossSkillKind Next(bool canUseSkill, bool canUseUltimate)
        {
            if (canUseUltimate && UltimateRemaining <= 0f)
            {
                return BossSkillKind.Ultimate;
            }

            return canUseSkill && SkillRemaining <= 0f ? BossSkillKind.Skill : BossSkillKind.None;
        }

        /// <summary>기술을 썼다. 그 기술의 대기시간을 처음부터 다시 센다.</summary>
        public void Use(BossSkillKind kind)
        {
            if (kind == BossSkillKind.Skill)
            {
                SkillRemaining = skillCooldown;
            }
            else if (kind == BossSkillKind.Ultimate)
            {
                UltimateRemaining = ultimateCooldown;
            }
        }

        /// <summary>기술을 쓰려 했지만 못 썼다(내려놓을 자리가 없는 등). delay초 뒤에 다시 준비된다.</summary>
        public void Postpone(BossSkillKind kind, float delay)
        {
            if (kind == BossSkillKind.Skill)
            {
                SkillRemaining = delay;
            }
            else if (kind == BossSkillKind.Ultimate)
            {
                UltimateRemaining = delay;
            }
        }

        private static float Check(float value, bool allowZero, string name)
        {
            if (!(value > 0f || (allowZero && value == 0f)) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name);
            }

            return value;
        }
    }
}
