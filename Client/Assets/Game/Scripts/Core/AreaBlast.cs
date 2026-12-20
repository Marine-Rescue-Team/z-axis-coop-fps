using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.ExceptionServices;

namespace Game.Core
{
    /// <summary>폭발 반경에 모인 대상에 투척 공격의 피해를 준다.</summary>
    public static class AreaBlast
    {
        /// <summary>
        /// 각 대상에 공격 주인에서 폭발 지점까지의 거리로 명중을 판정한다.
        /// 피해 이벤트가 원본 목록을 바꿀 수 있어, null을 빼고 같은 객체는 한 번만 복사한 뒤 처리한다.
        /// ApplyHit가 Applied를 반환한 대상을 세고, 피해 이벤트가 끝난 뒤 그중 유닛을 hitUnits에 담는다.
        /// 피해 이벤트가 예외를 던지면 남은 대상을 처리한 뒤 첫 예외를 다시 던진다.
        /// 그 호출에서 체력이 깎였더라도 Applied가 반환되지 않았다면 hitUnits에는 담기지 않는다.
        /// </summary>
        public static int Apply(Attack attack, float ownerToBlastDistance, IReadOnlyList<IDamageable> targets,
            List<Unit> hitUnits)
        {
            return Apply(attack, ownerToBlastDistance, targets, hitUnits, new List<IDamageable>());
        }

        /// <summary>
        /// 대상과 명중한 유닛을 임시 목록 snapshot에 모은다. 호출이 끝나면 snapshot을 비운다.
        /// snapshot은 targets와 별도의 목록이어야 하며 호출 중에는 이 폭발만 사용한다.
        /// </summary>
        public static int Apply(Attack attack, float ownerToBlastDistance, IReadOnlyList<IDamageable> targets,
            List<Unit> hitUnits, List<IDamageable> snapshot)
        {
            return Apply(attack, ownerToBlastDistance, targets, hitUnits, snapshot, false, Vector3.Zero, Vector3.Zero);
        }

        /// <summary>
        /// 피해에 방향(DamageInfo.Direction, #267)을 넣는다. 유닛은 폭발 지점(blastPoint)에서 그 유닛 위치로 가는 수평 방향,
        /// 그 방향이 0이거나(바로 위에서 터짐) 유닛이 아닌 대상(거점, 상자)은 fallbackDirection(던진 방향 등, 0이면 방향 없음)이다.
        /// 방향은 표시에만 쓰이고 피해량·판정은 방향 없는 Apply와 같다.
        /// </summary>
        public static int Apply(Attack attack, float ownerToBlastDistance, IReadOnlyList<IDamageable> targets,
            List<Unit> hitUnits, List<IDamageable> snapshot, Vector3 blastPoint, Vector3 fallbackDirection)
        {
            return Apply(attack, ownerToBlastDistance, targets, hitUnits, snapshot, true, blastPoint, fallbackDirection);
        }

        private static int Apply(Attack attack, float ownerToBlastDistance, IReadOnlyList<IDamageable> targets,
            List<Unit> hitUnits, List<IDamageable> snapshot, bool directed, Vector3 blastPoint, Vector3 fallbackDirection)
        {
            if (attack == null)
            {
                throw new ArgumentNullException(nameof(attack));
            }

            if (targets == null)
            {
                throw new ArgumentNullException(nameof(targets));
            }

            if (hitUnits == null)
            {
                throw new ArgumentNullException(nameof(hitUnits));
            }

            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (ReferenceEquals(targets, snapshot))
            {
                throw new ArgumentException("대상 목록과 별도의 임시 목록이 필요하다.", nameof(snapshot));
            }

            snapshot.Clear();
            try
            {
                for (var i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    if (target != null && !ContainsTarget(snapshot, target))
                    {
                        snapshot.Add(target);
                    }
                }

                var hitCount = 0;
                var hitUnitCount = 0;
                ExceptionDispatchInfo firstException = null;
                for (var i = 0; i < snapshot.Count; i++)
                {
                    var target = snapshot[i];
                    AttackHitResult result;
                    try
                    {
                        result = directed
                            ? attack.ApplyHit(target, ownerToBlastDistance, OutwardDirection(target, blastPoint, fallbackDirection))
                            : attack.ApplyHit(target, ownerToBlastDistance);
                    }
                    catch (Exception exception)
                    {
                        firstException ??= ExceptionDispatchInfo.Capture(exception);
                        continue;
                    }

                    if (result == AttackHitResult.Applied)
                    {
                        hitCount++;
                        if (target is Unit)
                        {
                            // 처리한 자리 앞으로 명중 유닛을 모으면 아직 처리하지 않은 대상은 그대로 남는다.
                            snapshot[hitUnitCount++] = target;
                        }
                    }
                }

                hitUnits.Clear();
                for (var i = 0; i < hitUnitCount; i++)
                {
                    hitUnits.Add((Unit)snapshot[i]);
                }

                firstException?.Throw();
                return hitCount;
            }
            finally
            {
                snapshot.Clear();
            }
        }

        // 폭발 지점에서 유닛으로 가는 수평 방향. 0이거나 유닛이 아니면 fallback.
        private static Vector3 OutwardDirection(IDamageable target, Vector3 blastPoint, Vector3 fallback)
        {
            if (target is Unit unit)
            {
                var outward = unit.Position - blastPoint;
                outward.Y = 0f;
                if (outward.LengthSquared() > 1e-8f)
                {
                    return outward;
                }
            }

            return fallback;
        }

        private static bool ContainsTarget(List<IDamageable> targets, IDamageable target)
        {
            for (var i = 0; i < targets.Count; i++)
            {
                if (ReferenceEquals(targets[i], target))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
