using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 유닛 머리 위 체력바의 값 쪽. UnitFeedback의 Alive 슬롯 프리팹 맨 위에 붙인다. 유닛의 체력을 읽어
    /// 체력 막대(fill)와 지연 막대(lag, DamageTrail)의 가로 스케일(0~1)을 맞추고 눈금을 놓는다. 유닛은 바꾸지 않는다.
    /// <para>
    /// 외관은 프리팹이 정한다. 이 컴포넌트는 아래 세 가지만 건드린다.
    /// fill·lag: 왼쪽 끝에 둔 빈 오브젝트. localScale.x를 비율로 맞춘다(그 자식에 막대 그림을 둔다).
    /// tickTemplate: 눈금 하나. 부모의 로컬 x 0(왼쪽 끝)~1(오른쪽 끝)에서 healthPerTick마다 복제해 놓는다.
    /// visual: 감출 때 끄는 오브젝트(이 컴포넌트가 붙은 오브젝트는 넣지 않는다. 꺼지면 값도 멈춘다).
    /// </para>
    /// <para>
    /// 모든 체력바를 한꺼번에 감추는 지점: <see cref="HideAll"/>. 기획서의 "별 장식"(적 체력바가 가려짐)이 쓸 자리이고, 그 효과는 아직 없다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnitHealthBar : MonoBehaviour, IFeedbackUnit
    {
        /// <summary>true인 동안 모든 체력바가 보이지 않는다(값은 계속 따라간다). 플레이를 시작할 때 false로 돌아간다.</summary>
        public static bool HideAll { get; set; }

        [Tooltip("감출 때 끄는 오브젝트(막대 전체). 비우면 감추지 않는다.")]
        [SerializeField] private GameObject visual;

        [Tooltip("체력 막대. localScale.x를 체력 비율(0~1)로 맞춘다.")]
        [SerializeField] private Transform fill;

        [Tooltip("지연 막대(방금 깎인 양). localScale.x를 지연 막대 비율(0~1)로 맞춘다. 비우면 쓰지 않는다.")]
        [SerializeField] private Transform lag;

        [Tooltip("눈금 하나. 부모의 로컬 x 0~1 사이에 Health Per Tick마다 복제해 놓는다. 비우면 눈금이 없다.")]
        [SerializeField] private Transform tickTemplate;

        [Tooltip("눈금 하나가 뜻하는 체력. 0이면 눈금이 없다.")]
        [SerializeField, Min(0)] private int healthPerTick = 25;

        [Tooltip("깎인 뒤 지연 막대가 그 자리에 머무는 초.")]
        [SerializeField, Min(0f)] private float lagHoldTime = 0.5f;

        [Tooltip("머문 뒤 지연 막대가 줄어드는 빠르기. 1초에 최대 체력의 몇 배.")]
        [SerializeField, Min(0.01f)] private float lagShrinkSpeed = 0.6f;

        [Tooltip("켜면 체력이 가득 차 있어도 보인다. 끄면 체력이 깎여 있는 동안만 보인다.")]
        [SerializeField] private bool showWhenFull = true;

        private readonly List<Transform> ticks = new List<Transform>();

        private Unit unit;
        private DamageTrail trail;

        /// <summary>체력 막대의 비율. 테스트용.</summary>
        internal float FillRatio { get; private set; }

        /// <summary>지연 막대의 비율. 테스트용.</summary>
        internal float LagRatio => trail.Value;

        /// <summary>놓인 눈금 수. 테스트용.</summary>
        internal int TickCount => ticks.Count;

        public void SetUnit(Unit unit)
        {
            this.unit = unit;
            FillRatio = Ratio();
            trail.Reset(FillRatio);
            PlaceTicks();
            Apply();
        }

        private void LateUpdate()
        {
            Refresh(Time.deltaTime);
        }

        /// <summary>체력을 다시 읽고 지연 막대를 deltaTime만큼 흘린다. 씬에서는 LateUpdate가 매 프레임 부른다.</summary>
        internal void Refresh(float deltaTime)
        {
            if (unit == null)
            {
                return;
            }

            FillRatio = Ratio();
            trail.Tick(FillRatio, deltaTime, lagHoldTime, lagShrinkSpeed);
            Apply();
        }

        private float Ratio()
        {
            return unit.MaxHealth > 0 ? Mathf.Clamp01((float)unit.CurrentHealth / unit.MaxHealth) : 0f;
        }

        private void Apply()
        {
            SetScaleX(fill, FillRatio);
            SetScaleX(lag, trail.Value);
            if (visual != null)
            {
                var show = !HideAll && (showWhenFull || FillRatio < 1f);
                if (visual.activeSelf != show)
                {
                    visual.SetActive(show);
                }
            }
        }

        private static void SetScaleX(Transform target, float ratio)
        {
            if (target == null)
            {
                return;
            }

            var scale = target.localScale;
            if (scale.x != ratio)
            {
                scale.x = ratio;
                target.localScale = scale;
            }
        }

        // 눈금은 유닛을 이을 때 한 번만 놓는다. 본보기(tickTemplate)는 꺼 두고 복제한 것만 보인다.
        private void PlaceTicks()
        {
            if (tickTemplate == null)
            {
                return;
            }

            tickTemplate.gameObject.SetActive(false);
            var count = healthPerTick > 0 && unit.MaxHealth > 0 ? (unit.MaxHealth - 1) / healthPerTick : 0;
            while (ticks.Count < count)
            {
                ticks.Add(Instantiate(tickTemplate, tickTemplate.parent));
            }

            for (var i = 0; i < ticks.Count; i++)
            {
                var tick = ticks[i];
                var active = i < count;
                tick.gameObject.SetActive(active);
                if (active)
                {
                    var position = tickTemplate.localPosition;
                    position.x = (float)((i + 1) * healthPerTick) / unit.MaxHealth;
                    tick.localPosition = position;
                }
            }
        }

        // 도메인 리로드를 끈 채 플레이를 다시 시작해도 감춘 상태가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            HideAll = false;
        }
    }
}
