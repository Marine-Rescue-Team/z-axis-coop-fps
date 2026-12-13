using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 길을 막을 수 있는 다른 유닛 하나. 조향하는 유닛 자신을 기준으로 한 상대 값이다.
    /// </summary>
    public readonly struct Blocker
    {
        /// <summary>자기 중심에서 상대 중심까지의 상대 위치(월드 축 기준). Y는 무시한다.</summary>
        public Vector3 RelativePosition { get; }

        /// <summary>상대의 수평 반지름. 음수, NaN, 무한대면 이 막는 것은 무시된다.</summary>
        public float Radius { get; }

        public Blocker(Vector3 relativePosition, float radius)
        {
            RelativePosition = relativePosition;
            Radius = radius;
        }
    }
}
