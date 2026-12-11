namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 체력바의 지연 막대 값(순수 계산, Unity 의존 없음). 값은 모두 0~1 비율이다.
    /// 체력이 깎이면 지연 막대는 깎이기 전 자리에 holdTime초 머물렀다가 shrinkSpeed(비율/초)로 지금 체력까지 줄어든다.
    /// 그래서 방금 깎인 양이 체력 막대와 지연 막대 사이의 띠로 잠깐 보인다.
    /// 머무는 동안 또 깎이면 머무는 시간을 처음부터 다시 센다(연속 피해는 한 띠로 이어진다).
    /// 체력이 지연 막대 이상으로 오르면(회복, 부활) 지연 막대는 그 즉시 체력과 같아진다.
    /// </summary>
    public struct DamageTrail
    {
        private float current;
        private float hold;

        /// <summary>지연 막대의 값. 항상 마지막으로 넘긴 체력 비율 이상이다.</summary>
        public float Value { get; private set; }

        /// <summary>지연 없이 current로 맞춘다(새 유닛을 이을 때).</summary>
        public void Reset(float current)
        {
            this.current = current;
            Value = current;
            hold = 0f;
        }

        /// <summary>지금 체력 비율과 흐른 시간을 넘겨 지연 막대를 흘린다. 지연 막대의 새 값을 돌려준다.</summary>
        public float Tick(float current, float deltaTime, float holdTime, float shrinkSpeed)
        {
            var damaged = current < this.current;
            this.current = current;
            if (current >= Value)
            {
                Value = current;
                hold = 0f;
                return Value;
            }

            if (damaged)
            {
                // 깎인 프레임에는 줄이지 않는다. 다음 프레임부터 머무는 시간을 센다.
                hold = holdTime;
                return Value;
            }

            if (hold > 0f)
            {
                hold -= deltaTime;
                if (hold >= 0f)
                {
                    return Value;
                }

                // 머무는 시간을 넘긴 만큼은 줄이는 데 쓴다.
                deltaTime = -hold;
                hold = 0f;
            }

            Value -= shrinkSpeed * deltaTime;
            if (Value < current)
            {
                Value = current;
            }

            return Value;
        }
    }
}
