using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 두뇌(플레이어 입력, AI 길찾기)가 매 스텝 넘기는 이동 의도. 입력 장치를 모른다.
    /// </summary>
    public readonly struct MoveIntent
    {
        public static MoveIntent None => default;

        /// <summary>월드 기준 수평 이동 방향. Y는 무시하고 길이는 1로 자른다. 1보다 짧으면 그 비율만큼 느리게 간다.</summary>
        public Vector3 Direction { get; }

        /// <summary>이번 스텝에 점프하고 싶음. 땅에 있을 때만 적용된다.</summary>
        public bool Jump { get; }

        /// <summary>
        /// 앉고 싶음(누르고 있는 동안 true). false여도 머리 위가 막혀 있으면 공간이 생길 때까지 앉은 채로 있다.
        /// </summary>
        public bool Crouch { get; }

        public MoveIntent(Vector3 direction, bool jump, bool crouch = false)
        {
            Direction = direction;
            Jump = jump;
            Crouch = crouch;
        }
    }
}
