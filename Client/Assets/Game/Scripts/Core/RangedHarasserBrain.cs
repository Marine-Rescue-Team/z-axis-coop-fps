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

        /// <summary>좌우로 움직이지 않는 설정(RangedHarasserSettings.Strafes가 false, 보스)에서 유지 거리 안이라 그 자리에 선다.</summary>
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

        /// <summary>
        /// 가려져 다가가던 중 다시 보이면 이만큼(초) 이어서 보여야 거리별 행동으로 돌아간다. 그동안은 물러나지 않는다.
        /// 재계산 간격보다 조금 길게 잡아, 모퉁이에서 막 보인 순간 곧바로 물러나며 되돌아가지 않게 한다.
        /// </summary>
        public const float RevealedApproachHold = 0.5f;

        private readonly Unit owner;
        private readonly Attack attack;
        private readonly RangedHarasserSettings settings;
        private readonly double farthestStrafeDistance;
        private readonly float initialStrafeSign;
        private double strafePhase;
        private bool chasing;
        private bool revealed;
        private double hiddenTime;
        private double revealedTime;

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

        // 기절하거나 붙잡힌 동안에는 살아 있지 않을 때처럼 움직이지도 던지지도 않고 시간도 흐르지 않는다.
        private bool CanAct => IsOwnerAlive && !owner.IsStunned && !owner.IsHeld;

        /// <summary>대상이 보인다고 보고 Tick(dt, targetPosition, true)를 부른다.</summary>
        public (Vector3 Direction, RangedHarasserState State) Tick(float dt, Vector3? targetPosition)
        {
            return Tick(dt, targetPosition, true);
        }

        /// <summary>
        /// 대상의 월드 좌표를 받아 수평 단위 방향(또는 0)과 이동 상태를 돌려준다.
        /// 주인이 살아 있고 기절하지 않은 동안 공격 시간이 흐르고, 좌우 전환 시간은 Strafe일 때만 흐른다.
        /// 기절하거나 붙잡힌 동안(Unit.IsStunned, Unit.IsHeld)은 살아 있지 않을 때처럼 Idle과 0 방향을 돌려준다.
        /// 0 이하, NaN, 무한대는 이동 방향만 정하고 시간을 흘리거나 던지지 않는다.
        /// targetVisible은 던지는 위치에서 대상이 벽에 가리지 않고 보이는지다(바깥에서 판정한다).
        /// 던질지는 던지는 그 스텝에 보이는지로만 정한다. 그래서 대기시간이 끝났어도 가려져 있으면 그 투척은 하지 않고,
        /// 다시 보이는 첫 스텝에 던진다. 대기시간은 보이는지와 관계없이 흐른다.
        /// 이동에는 유예를 둔다. 가려짐이 HiddenApproachDelay 이상 이어지면 "가려져 다가가는 중"이 되어 거리와 관계없이 다가간다(Approach).
        /// 그 전에는 거리별 행동을 그대로 한다. 다가가는 중에 다시 보이면 RevealedApproachHold 동안은 물러나지 않고
        /// (유지 거리 밖이면 다가가고, 안이면 좌우로 움직인다) 그 뒤 거리별 행동으로 돌아간다. 그 사이 HiddenApproachDelay보다 짧게
        /// 가려지는 것은 보인 것으로 세고, 그 이상 가려지면 다시 다가가며 다시 보일 때 처음부터 센다.
        /// 대상이 없으면 이 상태를 지운다.
        /// </summary>
        public (Vector3 Direction, RangedHarasserState State) Tick(float dt, Vector3? targetPosition, bool targetVisible)
        {
            if (!CanAct)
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
            UpdateChase(dt, targetVisible);
            RangedHarasserState state;
            if (distance > farthestStrafeDistance || (chasing && !revealed))
            {
                state = RangedHarasserState.Approach;
            }
            else if (!settings.Strafes)
            {
                // 좌우로 움직이지 않는 설정(보스): 유지 거리 안이면 물러나지도 않고 그 자리에 선다.
                state = RangedHarasserState.Hold;
                direction = Vector3.Zero;
            }
            else if (chasing)
            {
                // 가려져 다가가다 막 보였다. 유지 거리 안쪽이어도 유예 동안은 물러나지 않고 좌우로 움직인다.
                state = RangedHarasserState.Strafe;
                direction = Strafe(direction, dt);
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

        // "가려져 다가가는 중"(chasing)과 그 안의 "다시 보임"(revealed)을 켜고 끈다. dt가 0이면 시간이 흐르지 않는다.
        // 들어가고 나오는 조건 모두 가려짐이 HiddenApproachDelay 이상 이어지는지로 보므로, 시야가 프레임마다 깜박여도 상태가 뒤집히지 않는다.
        private void UpdateChase(float dt, bool targetVisible)
        {
            hiddenTime = targetVisible ? 0d : hiddenTime + dt;
            if (!chasing)
            {
                if (hiddenTime >= HiddenApproachDelay)
                {
                    chasing = true;
                    revealed = false;
                    revealedTime = 0d;
                }

                return;
            }

            if (!revealed)
            {
                if (!targetVisible)
                {
                    return;
                }

                // 보인 스텝의 시간부터 센다.
                revealed = true;
                revealedTime = 0d;
            }
            else if (hiddenTime >= HiddenApproachDelay)
            {
                // 다시 오래 가려졌다. 다가가기로 돌아가고, 다시 보이면 처음부터 센다.
                revealed = false;
                revealedTime = 0d;
                return;
            }

            // 잠깐 가려진 시간도 보인 시간에 넣는다. 깜박이는 동안에도 유예가 끝나 거리별 행동으로 돌아가게 하기 위해서다.
            revealedTime += dt;
            if (revealedTime >= RevealedApproachHold)
            {
                ResetChase();
            }
        }

        /// <summary>"가려져 다가가는 중"과 그 유예를 지운다. 대상이 바뀌면 바깥에서 부른다(이전 대상 기준의 상태를 넘기지 않는다).</summary>
        public void ResetChase()
        {
            chasing = false;
            revealed = false;
            hiddenTime = 0d;
            revealedTime = 0d;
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
