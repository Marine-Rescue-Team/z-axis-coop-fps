using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace Game.Core
{
    /// <summary>폭발 반경에 모인 대상에 투척 공격의 피해를 준다.</summary>
    public static class AreaBlast
    {
        /// <summary>
        /// 각 대상에 공격 주인에서 폭발 지점까지의 거리로 명중을 판정한다.
        /// 피해 이벤트가 원본 목록을 바꿀 수 있어, null을 빼고 같은 객체는 한 번만 배열에 복사한 뒤 처리한다.
        /// hitUnits는 피해를 주기 전에 비운다. ApplyHit가 Applied를 반환한 대상을 세고, 그중 유닛을 담는다.
        /// 피해 이벤트가 예외를 던지면 남은 대상을 처리한 뒤 첫 예외를 다시 던진다.
        /// 그 호출에서 체력이 깎였더라도 Applied가 반환되지 않았다면 hitUnits에는 담기지 않는다.
        /// </summary>
        public static int Apply(Attack attack, float ownerToBlastDistance, IReadOnlyList<IDamageable> targets,
            List<Unit> hitUnits)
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

            var snapshot = new IDamageable[targets.Count];
            var targetCount = 0;
            for (var i = 0; i < snapshot.Length; i++)
            {
                var target = targets[i];
                if (target != null && !ContainsTarget(snapshot, targetCount, target))
                {
                    snapshot[targetCount++] = target;
                }
            }

            hitUnits.Clear();
            var hitCount = 0;
            ExceptionDispatchInfo firstException = null;
            for (var i = 0; i < targetCount; i++)
            {
                var target = snapshot[i];
                AttackHitResult result;
                try
                {
                    result = attack.ApplyHit(target, ownerToBlastDistance);
                }
                catch (Exception exception)
                {
                    firstException ??= ExceptionDispatchInfo.Capture(exception);
                    continue;
                }

                if (result == AttackHitResult.Applied)
                {
                    hitCount++;
                    if (target is Unit unit)
                    {
                        hitUnits.Add(unit);
                    }
                }
            }

            firstException?.Throw();
            return hitCount;
        }

        private static bool ContainsTarget(IDamageable[] targets, int count, IDamageable target)
        {
            for (var i = 0; i < count; i++)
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
