using System;
using System.Numerics;

namespace Game.Core
{
    /// <summary>이번 스텝에 키다리가 선택한 이동 상태.</summary>
    public enum RangedHarasserState
    {
        Idle,
        Approach,
        Retreat,
        Strafe,
    }

    /// <summary>키다리의 이동 방향과 던질 때를 정한다. 실제 이동과 명중 판정은 바깥에서 한다.</summary>
    public sealed class RangedHarasserBrain
    {
        /// <summary>던진 위치, 던지는 순간의 목표 지점, 비행 시간(초). 두 위치는 모두 월드 좌표다.</summary>
        public event Action<Vector3, Vector3, float> Thrown;

        private readonly Unit owner;
        private readonly Attack attack;
        private readonly RangedHarasserSettings settings;
        private readonly double farthestStrafeDistance;
        private readonly float initialStrafeSign;
        private double strafePhase;

        public Unit Owner => owner;

        public RangedHarasserBrain(Unit owner, Attack attack, RangedHarasserSettings settings)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            this.attack = attack ?? throw new ArgumentNullException(nameof(attack));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (attack.Owner != owner)
            {
                throw new ArgumentException("공격의 주인이 두뇌의 주인과 같아야 한다.", nameof(attack));
            }

            // 보통은 float로 계산한 경곗값을 그대로 쓰고, 합이 넘칠 때만 double로 계산한다.
            var farthest = settings.PreferredDistance + settings.DistanceTolerance;
            farthestStrafeDistance = float.IsInfinity(farthest)
                ? (double)settings.PreferredDistance + settings.DistanceTolerance
                : farthest;
            initialStrafeSign = (owner.Id & 1) == 0 ? 1f : -1f;
        }

        private bool IsOwnerAlive => owner.State == UnitLifeState.Alive && !owner.IsRemoved;

        /// <summary>대상이 보인다고 보고 Tick(dt, targetPosition, true)를 부른다.</summary>
        public (Vector3 Direction, RangedHarasserState State) Tick(float dt, Vector3? targetPosition)
        {
            return Tick(dt, targetPosition, true);
        }

        /// <summary>
        /// 대상의 월드 좌표를 받아 수평 단위 방향(또는 0)과 이동 상태를 돌려준다.
        /// 주인이 살아 있는 동안 공격 시간이 흐르고, 좌우 전환 시간은 Strafe일 때만 흐른다.
        /// 0 이하, NaN, 무한대는 이동 방향만 정하고 시간을 흘리거나 던지지 않는다.
        /// targetVisible은 던지는 위치에서 대상이 벽에 가리지 않고 보이는지다(바깥에서 판정한다).
        /// 보이지 않으면 거리와 관계없이 다가가고(Approach) 던지지 않는다. 던질지는 던지는 그 스텝에 보이는지로만 정한다.
        /// 그래서 대기시간이 끝났어도 가려져 있으면 그 투척은 하지 않고 다가가며, 다시 보이는 첫 스텝에 던진다.
        /// 대기시간은 보이는지와 관계없이 흐른다.
        /// </summary>
        public (Vector3 Direction, RangedHarasserState State) Tick(float dt, Vector3? targetPosition, bool targetVisible)
        {
            if (!IsOwnerAlive)
            {
                return (Vector3.Zero, RangedHarasserState.Idle);
            }

            if (!(dt > 0f) || float.IsInfinity(dt))
            {
                dt = 0f;
            }

            attack.Tick(dt);
            // 재장전 완료를 듣는 쪽에서 주인을 쓰러뜨리거나 제거할 수 있다.
            if (!IsOwnerAlive || !targetPosition.HasValue)
            {
                return (Vector3.Zero, RangedHarasserState.Idle);
            }

            var origin = owner.Position;
            var target = targetPosition.Value;
            var x = (double)target.X - origin.X;
            var z = (double)target.Z - origin.Z;
            var distance = Math.Sqrt(x * x + z * z);
            if (!(distance < double.PositiveInfinity)
                || !(Math.Abs(origin.Y) < float.PositiveInfinity)
                || !(Math.Abs(target.Y) < float.PositiveInfinity))
            {
                return (Vector3.Zero, RangedHarasserState.Idle);
            }

            var direction = distance > 0d
                ? new Vector3((float)(x / distance), 0f, (float)(z / distance))
                : Vector3.Zero;
            RangedHarasserState state;
            if (!targetVisible || distance > farthestStrafeDistance)
            {
                state = RangedHarasserState.Approach;
            }
            else if (distance < settings.PreferredDistance - settings.DistanceTolerance)
            {
                state = RangedHarasserState.Retreat;
                direction = -direction;
            }
            else
            {
                state = RangedHarasserState.Strafe;
                direction = Strafe(direction, dt);
            }

            if (targetVisible && dt > 0f && distance <= attack.Definition.Range)
            {
                var fired = attack.TryFire();
                // 발사·재장전 알림을 듣는 쪽에서 주인을 쓰러뜨리거나 제거할 수 있다.
                if (!IsOwnerAlive)
                {
                    return (Vector3.Zero, RangedHarasserState.Idle);
                }

                if (fired)
                {
                    Thrown?.Invoke(origin, target, settings.ProjectileFlightTime);
                }
            }

            return (direction, state);
        }

        private Vector3 Strafe(Vector3 direction, float dt)
        {
            // 두 번 뒤집으면 같은 방향이다. 큰 dt에서도 남은 시간을 잃지 않도록 주기 안에서 더한다.
            var period = settings.StrafeSwitchInterval * 2d;
            strafePhase = (strafePhase + dt % period) % period;
            var sign = strafePhase < settings.StrafeSwitchInterval ? initialStrafeSign : -initialStrafeSign;
            return new Vector3(-direction.Z * sign, 0f, direction.X * sign);
        }
    }
}
