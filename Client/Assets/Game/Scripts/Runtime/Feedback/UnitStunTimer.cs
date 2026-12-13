using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 기절의 남은 시간을 막대로 보인다. UnitFeedback의 Stunned 슬롯 프리팹에 붙인다.
    /// fill의 localScale.x를 남은 시간 / 이 표시가 떠 있는 동안 본 가장 긴 남은 시간(0~1)으로 맞춘다.
    /// 기절이 더 길게 다시 걸리면 그 길이를 새 기준으로 삼아 다시 가득 찬다. 유닛은 바꾸지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnitStunTimer : MonoBehaviour, IFeedbackUnit
    {
        [Tooltip("남은 시간 막대. 왼쪽 끝에 둔 빈 오브젝트의 localScale.x를 남은 비율(0~1)로 맞춘다.")]
        [SerializeField] private Transform fill;

        private Unit unit;
        private float longest;

        /// <summary>남은 비율. 테스트용.</summary>
        internal float Ratio { get; private set; }

        public void SetUnit(Unit unit)
        {
            this.unit = unit;
            longest = 0f;
            Refresh();
        }

        private void LateUpdate()
        {
            Refresh();
        }

        /// <summary>남은 시간을 다시 읽는다. 씬에서는 LateUpdate가 매 프레임 부른다.</summary>
        internal void Refresh()
        {
            if (unit == null)
            {
                return;
            }

            var remaining = unit.StunRemaining;
            if (remaining > longest)
            {
                longest = remaining;
            }

            Ratio = longest > 0f ? Mathf.Clamp01(remaining / longest) : 0f;
            if (fill != null)
            {
                var scale = fill.localScale;
                scale.x = Ratio;
                fill.localScale = scale;
            }
        }
    }
}
