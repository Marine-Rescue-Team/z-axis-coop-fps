using System;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 돌진 한 번의 이동을 Tick마다 셈한다. 상자에 닿으면 그 자리에서 잠깐 멈췄다가 이어 간다(#127).
    /// 권한 쪽(EmberKit)과, 허락받은 돌진으로 자기 캐릭터를 옮기는 PC(Game.Runtime의 ReplicaCharge, #195)가 함께 쓴다.
    /// </summary>
    public sealed class ChargeMotion
    {
        /// <summary>마지막 Tick의 돌진 변위, m.</summary>
        public Vector3 Step { get; private set; }

        /// <summary>마지막 Tick에 돌진 시간이 흘렀는지. 지속이 그 Tick에 끝났거나 Step이 0이어도 true다.</summary>
        public bool Moved { get; private set; }

        // 상자에 닿아 멈추는 남은 시간, 초.
        private float pauseRemaining;

        // 마지막 Tick의 이동 거리(상자에 닿아 줄이기 전)와 속도, 그 Tick에 닿은 상자 중 가장 가까운 거리.
        private Vector3 direction;
        private float tickLength;
        private float tickSpeed = 1f;
        private float tickHitDistance;

        /// <summary>새 돌진을 시작한다. 남은 멈춤을 지운다.</summary>
        public void Begin()
        {
            pauseRemaining = 0f;
        }

        /// <summary>이번 Tick의 이동을 지운다. Tick마다 먼저 부른다.</summary>
        public void Clear()
        {
            Step = Vector3.Zero;
            Moved = false;
        }

        /// <summary>돌진 시간 moveTime초를 흘린다. 멈춘 시간은 흐르기만 하고 움직이지 않는다.</summary>
        public void Advance(Vector3 chargeDirection, float speed, float moveTime)
        {
            var paused = Math.Min(pauseRemaining, moveTime);
            pauseRemaining -= paused;
            direction = chargeDirection;
            tickSpeed = speed;
            tickLength = speed * (moveTime - paused);
            tickHitDistance = float.PositiveInfinity;
            Step = direction * tickLength;
            Moved = true;
        }

        /// <summary>다음 Tick부터 seconds초 멈춘다. 이번 Tick의 이동은 그대로다.</summary>
        public void PauseNext(float seconds)
        {
            pauseRemaining = seconds;
        }

        /// <summary>
        /// 이번 Tick에 distance만큼 가서 상자에 닿았다. 그 자리에서 pause초 멈춘다. 닿은 뒤의 시간은 먼저 멈춤에 쓰고, 남으면 그만큼 더 간다.
        /// 남은 멈춤은 다음 Tick이 뺀다. 같은 Tick에 여러 번 부르면 가장 가까운 거리로 다시 셈하고, 멈춤은 더하지 않고 처음부터 다시 센다.
        /// pause가 0이면 아무것도 바꾸지 않는다(그대로 지나간다).
        /// </summary>
        public void PauseAt(float distance, float pause)
        {
            if (!(pause > 0f))
            {
                return;
            }

            tickHitDistance = Math.Min(tickHitDistance, distance);
            var afterHit = Math.Max(0f, tickLength - tickHitDistance) / tickSpeed;
            var paused = Math.Min(pause, afterHit);
            pauseRemaining = pause - paused;
            if (tickHitDistance < tickLength)
            {
                Step = direction * (tickHitDistance + (afterHit - paused) * tickSpeed);
            }
        }
    }
}
