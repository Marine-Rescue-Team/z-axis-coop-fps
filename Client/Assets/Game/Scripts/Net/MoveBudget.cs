using System;

namespace Game.Net
{
    /// <summary>
    /// 서버의 이동 속도 확인(#190). 시간이 흐른 만큼 움직일 수 있는 거리가 쌓이고, 움직인 만큼 줄어든다. 모자라면 과속이다.
    /// 위치가 몰려서 도착하거나 몇 개 빠져도 정상 이동이 걸리지 않게, 순간 속도가 아니라 쌓인 거리로 본다.
    /// 내려가는 것은 보지 않는다(떨어지는 속도는 훨씬 빠르다).
    /// </summary>
    public sealed class MoveBudget
    {
        /// <summary>쌓아 둘 수 있는 시간, 초. 이만큼 전송이 멈췄다 몰려와도 걸리지 않는다.</summary>
        public const float MaxSavedSeconds = 1f;

        // 시계 차이와 계산 오차를 위한 여유 비율.
        private const float Tolerance = 1.1f;

        private float horizontal;
        private float up;
        private float extra;
        private float extraSeconds;

        /// <summary>가득 채운다. 출발·재시작·부활 때 부른다. 과속을 되돌릴 때는 부르지 않는다. 부르면 되돌릴 때마다 한도만큼 다시 뛸 수 있다.</summary>
        public void Refill(float maxSpeed, float maxUpSpeed)
        {
            horizontal = Cap(maxSpeed);
            up = Cap(maxUpSpeed);
            extra = 0f;
            extraSeconds = 0f;
        }

        /// <summary>시간이 흐른 만큼 쌓는다.</summary>
        public void Accrue(float seconds, float maxSpeed, float maxUpSpeed)
        {
            horizontal = Math.Min(Cap(maxSpeed), horizontal + maxSpeed * Tolerance * seconds);
            up = Math.Min(Cap(maxUpSpeed), up + maxUpSpeed * Tolerance * seconds);
            extraSeconds -= seconds;
            if (extraSeconds <= 0f)
            {
                extra = 0f;
            }
        }

        /// <summary>서버가 민 거리(넉백)를 수평 한도에 더한다. 한 번 쓰거나, 밀리는 시간(seconds)에 전송이 늦는 시간을 더한 만큼 지나면 없어진다.</summary>
        public void Grant(float distance, float seconds)
        {
            extra += distance;
            extraSeconds = Math.Max(extraSeconds, seconds + MaxSavedSeconds);
        }

        /// <summary>이만큼 움직일 수 있으면 쓰고 true. 모자라면 쓰지 않고 false. rise가 음수면 내려간 것이다.</summary>
        public bool TrySpend(float horizontalDistance, float rise)
        {
            if (!(horizontalDistance <= horizontal + extra) || !(rise <= up))
            {
                return false;
            }

            var fromSaved = Math.Min(horizontalDistance, horizontal);
            horizontal -= fromSaved;
            extra -= horizontalDistance - fromSaved;
            up -= Math.Max(0f, rise);
            return true;
        }

        private static float Cap(float speed)
        {
            return speed * Tolerance * MaxSavedSeconds;
        }
    }
}
