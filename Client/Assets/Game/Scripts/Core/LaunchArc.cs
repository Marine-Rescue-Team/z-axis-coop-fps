using System;

namespace Game.Core
{
    /// <summary>
    /// 띄워서 밀어내기(#159)의 조절 값 세 개: 평지에서 가는 수평 거리, 정점 높이, 걸리는 시간.
    /// 여기서 처음 속도와 그 유닛에만 쓰는 중력을 계산한다. 평지에서 Duration초 뒤 Distance만큼 가서 땅에 닿고,
    /// 그 절반 시점에 Height만큼 떠 있다: 수평 속도 = 거리 ÷ 시간, 위쪽 속도 = 4 × 높이 ÷ 시간, 중력 = 8 × 높이 ÷ 시간².
    /// 높이나 시간이 0이면 뜨지 않는다(HasLift가 false, 수평으로만 민다). 질량, 마찰은 다루지 않는다.
    /// </summary>
    public readonly struct LaunchArc
    {
        /// <summary>평지에서 가는 수평 거리, m. 0 이상.</summary>
        public float Distance { get; }

        /// <summary>정점 높이, m. 0 이상. 0이면 뜨지 않는다.</summary>
        public float Height { get; }

        /// <summary>평지에서 다시 땅에 닿을 때까지 걸리는 시간, 초. 0 이상. 0이면 뜨지 않고 한 번에 민다.</summary>
        public float Duration { get; }

        /// <summary>뜨는지. 높이와 시간이 모두 0보다 클 때만 뜬다.</summary>
        public bool HasLift => Height > 0f && Duration > 0f;

        /// <summary>수평 속도, m/s. 시간이 0이면 0(한 번에 옮긴다).</summary>
        public float HorizontalSpeed => Duration > 0f ? Distance / Duration : 0f;

        /// <summary>처음 위쪽 속도, m/s. 뜨지 않으면 0.</summary>
        public float UpSpeed => HasLift ? 4f * Height / Duration : 0f;

        /// <summary>띄워진 동안 쓰는 중력, m/s². 뜨지 않으면 0.</summary>
        public float Gravity => HasLift ? 8f * Height / (Duration * Duration) : 0f;

        /// <param name="distance">수평 거리, m. 유한한 0 이상.</param>
        /// <param name="height">정점 높이, m. 유한한 0 이상.</param>
        /// <param name="duration">걸리는 시간, 초. 유한한 0 이상.</param>
        public LaunchArc(float distance, float height, float duration)
        {
            Distance = CheckNonNegative(distance, nameof(distance));
            Height = CheckNonNegative(height, nameof(height));
            Duration = CheckNonNegative(duration, nameof(duration));
        }

        /// <summary>띄운 뒤 time초일 때 평지 기준 높이, m. 0초 이전과 Duration 이후, 뜨지 않을 때는 0.</summary>
        public float HeightAt(float time)
        {
            if (!HasLift || !(time > 0f) || time >= Duration)
            {
                return 0f;
            }

            return UpSpeed * time - 0.5f * Gravity * time * time;
        }

        /// <summary>
        /// 거리와 높이에 scale을 곱한 포물선. 시간은 그대로다(약하게 띄울수록 느리고 낮게 간다). scale은 0과 1 사이로 자른다.
        /// 숫자가 아니면 0으로 본다.
        /// </summary>
        public LaunchArc Scaled(float scale)
        {
            scale = scale >= 0f ? Math.Min(scale, 1f) : 0f;
            return new LaunchArc(Distance * scale, Height * scale, Duration);
        }

        /// <summary>
        /// 세기 strength로 약하게 한 포물선: 거리와 높이에 strength를, 시간에 √strength를 곱한다. Scaled와 달리 시간도 줄여
        /// 띄워진 동안의 중력(8 × 높이 ÷ 시간²)이 세기와 상관없이 같다(약하게 띄워도 둥둥 뜨지 않고 낮고 짧게 간다).
        /// 수평 속도는 √strength배가 된다. strength는 0과 1 사이로 자른다. 숫자가 아니면 0으로 본다.
        /// 뜨지 않는 포물선(높이 0)에도 같은 식을 쓴다. 돌진 끝 밀림이 끌려간 시간에 따라 약해질 때 쓴다(EmberKit.PushScaleOf).
        /// </summary>
        public LaunchArc Weakened(float strength)
        {
            strength = strength >= 0f ? Math.Min(strength, 1f) : 0f;
            return new LaunchArc(Distance * strength, Height * strength, Duration * (float)Math.Sqrt(strength));
        }

        /// <summary>
        /// 한 지점 기준 방사형으로 띄울 때 중심에서 distance(m) 떨어진 유닛에 곱할 세기. 중심에서 1, 반경 끝에서 edgeScale로
        /// 거리에 따라 선형으로 줄어든다. 반경 밖이거나 값이 숫자가 아니면 0(띄우지 않는다). 반경이 0이면 중심(거리 0)만 1.
        /// edgeScale은 0과 1 사이로 자른다(0이면 반경 끝에서 사라지고, 1이면 줄어들지 않는다).
        /// </summary>
        public static float RadialScale(float distance, float radius, float edgeScale = 0f)
        {
            if (!(distance >= 0f) || !(radius >= 0f) || float.IsInfinity(radius) || distance > radius)
            {
                return 0f;
            }

            edgeScale = edgeScale >= 0f ? Math.Min(edgeScale, 1f) : 0f;
            var t = radius > 0f ? distance / radius : 0f;
            return 1f + (edgeScale - 1f) * t;
        }

        private static float CheckNonNegative(float value, string name)
        {
            // 유한한 0 이상만 받는다. 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(value >= 0f) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name);
            }

            return value;
        }
    }
}
