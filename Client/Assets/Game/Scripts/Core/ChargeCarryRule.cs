using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 뿔 들이받기가 끌고 가는 적의 자리(#127, 임시 규칙). 엠버 기준 좌표(X = 옆, 오른쪽이 +; Y = 앞, 돌진 방향이 +)로 계산한다.
    /// <list type="bullet">
    /// <item>옆: 닿은 순간의 옆 간격 × 옆 간격 배율(EmberKitDefinition.CarrySideFactor). EmberKit이 닿을 때 정해 둔다.</item>
    /// <item>앞: 엠버 몸 앞 면에 맞닿는 자리 √(R² − 옆²)(R = 엠버 반지름 + 적 반지름 + BodyGap)와 엠버 앞 면 선(엠버 반지름) 중 앞쪽.
    /// 그래서 엠버의 길에 있는 적은 앞 면에 붙고, 그보다 옆에 있는 적도 앞 면 선까지 나와 엠버 옆이나 뒤에 남지 않는다.</item>
    /// <item>적끼리 겹치면 닿은 순서대로, 뒤에 닿은 적을 먼저 닿은 적의 앞으로 밀어 겹치지 않게 한다.</item>
    /// </list>
    /// 지금 자리에서 이 자리로는 Smooth로 부드럽게 옮기고(순간이동 없음), 옮기는 중에도 KeepClear로 엠버 몸과 겹치지 않게 한다.
    /// </summary>
    public static class ChargeCarryRule
    {
        /// <summary>자리를 정할 때 몸 사이에 두는 여유, m. 이동의 충돌(접촉 여유)에 걸리지 않게 조금 띄운다. 임시 값.</summary>
        public const float BodyGap = 0.05f;

        /// <summary>
        /// 옆 위치(실제 옆 위치)가 엠버의 길(엠버가 지나가며 몸이 닿는 폭) 안인지. |옆| &lt; 엠버 반지름 + 적 반지름.
        /// 이 적이 막히면 엠버도 막히므로 돌진이 멈춘다(EmberKit.TryCarryBlocked).
        /// </summary>
        public static bool IsInPath(float side, float emberRadius, float targetRadius)
        {
            return Math.Abs(side) < emberRadius + targetRadius;
        }

        /// <summary>
        /// 끌고 가는 적들의 앞 위치를 정한다(클래스 설명의 규칙). sides와 radii는 닿은 순서이고 같은 길이여야 한다.
        /// forwards를 비우고 같은 순서로 채운다.
        /// </summary>
        public static void Layout(float emberRadius, IReadOnlyList<float> sides, IReadOnlyList<float> radii,
            List<float> forwards)
        {
            if (sides == null || radii == null || forwards == null)
            {
                throw new ArgumentNullException(sides == null ? nameof(sides) : radii == null ? nameof(radii) : nameof(forwards));
            }

            if (sides.Count != radii.Count)
            {
                throw new ArgumentException("sides와 radii의 길이가 다르다.", nameof(radii));
            }

            forwards.Clear();
            for (var i = 0; i < sides.Count; i++)
            {
                var reach = emberRadius + radii[i] + BodyGap;
                forwards.Add(Math.Max(emberRadius, SquareRootOrZero(reach * reach - sides[i] * sides[i])));
            }

            // 앞으로만 밀므로 끝난다. 한 번 밀면 앞서 본 적과 다시 겹칠 수 있어 바뀌지 않을 때까지 되풀이한다(많아야 개수만큼).
            for (var pass = 0; pass < sides.Count; pass++)
            {
                var changed = false;
                for (var i = 1; i < sides.Count; i++)
                {
                    for (var j = 0; j < i; j++)
                    {
                        var distance = radii[i] + radii[j] + BodyGap;
                        var sideGap = sides[i] - sides[j];
                        var overlap = SquareRootOrZero(distance * distance - sideGap * sideGap);
                        if (!(overlap > 0f) || !(Math.Abs(forwards[i] - forwards[j]) < overlap - 1e-5f))
                        {
                            continue;
                        }

                        forwards[i] = forwards[j] + overlap;
                        changed = true;
                    }
                }

                if (!changed)
                {
                    break;
                }
            }
        }

        /// <summary>
        /// 지금 자리(current)에서 정한 자리(target)로 시간 상수 smoothTime의 지수 보정만큼 옮긴 자리.
        /// 한 번에 1 − e^(−dt/smoothTime)만큼 다가간다. smoothTime이 0 이하면 정한 자리, dt가 0 이하·NaN이면 지금 자리.
        /// </summary>
        public static Vector2 Smooth(Vector2 current, Vector2 target, float deltaTime, float smoothTime)
        {
            if (!(deltaTime > 0f))
            {
                return current;
            }

            if (!(smoothTime > 0f))
            {
                return target;
            }

            var amount = 1f - (float)Math.Exp(-deltaTime / smoothTime);
            return current + (target - current) * amount;
        }

        /// <summary>
        /// 엠버 중심에서 minDistance보다 가까우면 같은 방향으로 minDistance까지 밀어낸 자리. 아니면 그대로.
        /// 엠버 중심과 겹치면(길이 0) 바로 앞으로 낸다.
        /// </summary>
        public static Vector2 KeepClear(Vector2 offset, float minDistance)
        {
            var length = offset.Length();
            if (!(length < minDistance))
            {
                return offset;
            }

            return length > 1e-6f ? offset * (minDistance / length) : new Vector2(0f, minDistance);
        }

        private static float SquareRootOrZero(float value)
        {
            return value > 0f ? (float)Math.Sqrt(value) : 0f;
        }
    }
}
