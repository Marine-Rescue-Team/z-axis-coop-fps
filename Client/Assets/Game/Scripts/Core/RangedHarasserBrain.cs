using System;
using System.Numerics;

namespace Game.Core
{
    /// <summary>이번 스텝에 키다리가 선택한 이동 상태.</summary>
    public enum RangedHarasserState
    {
        Idle,
        Approach,

        /// <summary>유지 거리 안이라 그 자리에 선다.</summary>
        Hold,
    }

    /// <summary>키다리의 이동 방향과 던질 때를 정한다. 실제 이동과 명중 판정은 바깥에서 한다.</summary>
    public sealed class RangedHarasserBrain
    {
        /// <summary>던진 위치, 던지는 순간의 목표 지점, 비행 시간(초). 두 위치는 모두 월드 좌표다.</summary>
        public event Action<Vector3, Vector3, float> Thrown;

        /// <summary>
        /// 대상이 이만큼(초) 이어서 가려져야 다가가기로 바꾼다. 길찾기 재계산 간격(EnemyNavigator 기본 0.3초)과 같게 해,
        /// 모서리에서 시야가 깜박여도 이동 상태가 매 프레임 바뀌어 길을 버리지 않게 한다.
        /// </summary>
        public const float HiddenApproachDelay = 0.3f;

        private readonly Unit owner;
        private readonly Attack attack;
        private readonly RangedHarasserSettings settings;
        private readonly double leaveDistance;
        private bool holding;
        private double holdLeaveDistance;
        private double holdTime;
        private double hiddenTime;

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
            leaveDistance = float.IsInfinity(farthest)
                ? (double)settings.PreferredDistance + settings.DistanceTolerance
                : farthest;
        }

        private bool IsOwnerAlive => owner.State == UnitLifeState.Alive && !owner.IsRemoved;

        // 기절하거나 붙잡힌 동안에는 살아 있지 않을 때처럼 움직이지도 던지지도 않고 시간도 흐르지 않는다.
        private bool CanAct => IsOwnerAlive && !owner.IsStunned && !owner.IsHeld;

        /// <summary>대상이 보인다고 보고 Tick(dt, targetPosition, true)를 부른다.</summary>
        public (Vector3 Direction, RangedHarasserState State) Tick(float dt, Vector3? targetPosition)
        {
            return Tick(dt, targetPosition, true);
        }

        /// <summary>
        /// 대상의 월드 좌표를 받아 수평 단위 방향(또는 0)과 이동 상태를 돌려준다.
        /// 유지 거리(PreferredDistance) 안에서 대상이 보이면 서고(Hold), 유지 거리 + 범위(DistanceTolerance)보다 멀어지거나
        /// 가려짐이 HiddenApproachDelay 이상 이어지면 다시 다가간다(Approach). 두 거리가 달라 경계에서 섰다 걷기를 되풀이하지 않는다.
        /// 너무 가까워도 물러나지 않는다.
        /// StopsToAttack(키다리)이면 선 채로 AimTime이 지난 뒤에만 던진다. 아니면(보스) 다가가면서도 쏜다.
        /// 주인이 살아 있고 기절하지 않은 동안 공격 대기시간이 흐른다. 보이는지, 서 있는지와 관계없다.
        /// 기절하거나 붙잡힌 동안(Unit.IsStunned, Unit.IsHeld)은 살아 있지 않을 때처럼 Idle과 0 방향을 돌려주고, 풀리면 다시 서서 겨눈다.
        /// 0 이하, NaN, 무한대는 이동 방향만 정하고 시간을 흘리거나 던지지 않는다.
        /// targetVisible은 던지는 위치에서 대상이 벽에 가리지 않고 보이는지다(바깥에서 판정한다).
        /// 던질지는 던지는 그 스텝에 보이는지로만 정한다. 대기시간이 끝났어도 가려져 있으면 던지지 않는다.
        /// 대상이 없으면 이 상태를 지운다.
        /// canApproach가 false(갈 길이 없음)이면 StopsToAttack인 적은 유지 거리까지 못 가도 사거리 안에서 서서 던진다.
        /// </summary>
        public (Vector3 Direction, RangedHarasserState State) Tick(float dt, Vector3? targetPosition, bool targetVisible,
            bool canApproach = true)
        {
            if (!CanAct)
            {
                ResetChase();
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
                ResetChase();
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
            var stopDistance = settings.StopsToAttack && !canApproach
                ? Math.Max(settings.PreferredDistance, attack.Definition.Range)
                : settings.PreferredDistance;
            UpdateHold(dt, distance, stopDistance, targetVisible);
            var state = holding ? RangedHarasserState.Hold : RangedHarasserState.Approach;
            if (holding)
            {
                direction = Vector3.Zero;
            }

            var ready = !settings.StopsToAttack || (holding && holdTime >= settings.AimTime);
            if (ready && targetVisible && dt > 0f && distance <= attack.Definition.Range)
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
                    // 이 발로 탄창이 비었으면 바로 재장전을 시작한다(빈 탄창으로 다시 쏘려 할 때까지 기다리지 않는다).
                    // 그래서 마지막 발 뒤 다음 발까지가 재장전 시간이고, 쏜 뒤 대상이 가려져도 재장전은 흐른다.
                    // 탄창 없는 공격(키다리, 트리 맨)은 StartReload가 아무 일도 하지 않는다.
                    if (attack.Ammo == 0)
                    {
                        attack.StartReload();
                        if (!IsOwnerAlive)
                        {
                            return (Vector3.Zero, RangedHarasserState.Idle);
                        }
                    }
                }
            }

            return (direction, state);
        }

        // 서기 시작한 스텝의 시간은 겨눈 시간에 넣지 않는다. dt가 0이면 시간이 흐르지 않는다.
        private void UpdateHold(float dt, double distance, double stopDistance, bool targetVisible)
        {
            hiddenTime = targetVisible ? 0d : hiddenTime + dt;
            if (holding)
            {
                holding = distance <= holdLeaveDistance && hiddenTime < HiddenApproachDelay;
                holdTime = holding ? holdTime + dt : 0d;
                return;
            }

            // 보스는 막 가려진 순간에도 유지 거리 안이면 선다. 키다리는 보여야 서서 겨눈다.
            var seen = targetVisible || (!settings.StopsToAttack && hiddenTime < HiddenApproachDelay);
            holding = seen && distance <= stopDistance;
            holdTime = 0d;
            // 서면 길을 버려 다음 스텝에는 갈 길이 없는지 모른다. 설 때의 거리로 떠날 거리를 정해 섰다 걷기를 되풀이하지 않는다.
            holdLeaveDistance = Math.Max(leaveDistance, stopDistance);
        }

        /// <summary>서 있던 상태와 겨눈 시간을 지운다. 대상이 바뀌면 바깥에서 부른다(이전 대상 기준의 상태를 넘기지 않는다).</summary>
        public void ResetChase()
        {
            holding = false;
            holdTime = 0d;
            hiddenTime = 0d;
        }
    }
}
