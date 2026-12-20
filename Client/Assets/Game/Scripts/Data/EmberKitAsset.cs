using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 인스펙터에서 편집하는 엠버의 궁극기 게이지와 스킬 수치. 규칙 계층은 ToDefinition()이 만든 EmberKitDefinition을 쓴다.
    /// 기본값은 기획서 v0.9.1의 엠버 수치다(수치는 임시). 기획서에 없는 값(판정 반경, 밀어내는 시간 등)은 임의로 정했다.
    /// 끝날 때 밀어내는 거리(2.5m)는 기획서 값(1m)이 아니라 #127에서 정한 임시 값이다. 밀어내는 시간(0.25초)과 뜨는 높이(0.5m),
    /// 오래 끌려온 적의 세기 비율(0.3)은 띄워서 밀어내기(#159)에 맞춘 임시 값이다.
    /// </summary>
    [CreateAssetMenu(fileName = "EmberKit", menuName = "Game/Ember Kit")]
    public class EmberKitAsset : ScriptableObject
    {
        [Tooltip("HUD에 보일 스킬 1, 스킬 2, 궁극기의 이름. 기획서의 엠버 스킬 이름.")]
        [SerializeField] private AbilitySlotNames names = new AbilitySlotNames("뿔 들이받기", "방울 호령", "붉은 코 폭주");

        [Tooltip("궁극기 게이지 최대치. 매초 5씩 저절로 차고, 일반 공격으로 입힌 피해 1당 1씩 더 찬다.")]
        [SerializeField, Min(1)] private int ultimateMax = 4300;

        [Tooltip("공용 간격, 초. 어느 스킬이든 쓰면 이 시간 동안 다른 스킬도 못 쓴다. 0이면 없다.")]
        [SerializeField, Min(0f)] private float sharedGap;

        [Header("뿔 들이받기 (스킬 1)")]
        [Tooltip("재사용 대기, 초.")]
        [SerializeField, Min(0f)] private float chargeCooldown = 8f;

        [Tooltip("돌진하는 시간, 초.")]
        [SerializeField, Min(0f)] private float chargeDuration = 0.4f;

        [Tooltip("돌진 속도, m/s.")]
        [SerializeField, Min(0.01f)] private float chargeSpeed = 20f;

        [Tooltip("돌진 판정 반경, m. 돌진 중 엠버에서 이 거리 안의 적이 닿는다(피해를 받고 끌려간다).")]
        [SerializeField, Min(0f)] private float chargeHitRadius = 1.5f;

        [Tooltip("돌진에 맞은 적에게 주는 스킬 피해. 0이면 주지 않는다.")]
        [SerializeField, Min(0)] private int chargeDamage = 30;

        [Tooltip("벽에 막혀 돌진이 끝나는 각도, 도(0~90). 돌진 방향과 벽면이 마주 보는 각도가 이 이하일 때 끝난다. " +
            "이보다 비스듬히 스치면 계속 간다. 바닥·걸어 오를 수 있는 경사·올라설 수 있는 턱은 벽이 아니다. 기획서에 없는 임시 값.")]
        [SerializeField, Range(0f, 90f)] private float chargeWallStopAngle = 45f;

        [Tooltip("돌진 중 상자를 부술 때 잠깐 멈추는 시간, 초(권장 0.02~0.05). 멈춘 동안에도 돌진 시간은 흐르므로 상자 하나에 닿으면 " +
            "돌진 거리가 돌진 속도 × 이 값만큼 줄어든다(20m/s × 0.03초 = 0.6m). 끌고 가던 적이 상자에 닿아도 같다. " +
            "0이면 멈추지 않고 지나간다. 벽은 이 값과 상관없이 돌진을 끝낸다. 임시 값(#127).")]
        [SerializeField, Min(0f)] private float chargeCrateHitPause = 0.03f;

        [Header("뿔 들이받기: 끝날 때 밀어내기")]
        [Tooltip("밀어내는 거리, m. 돌진이 끝날 때 끌고 가던 적을 엠버가 멈춘 자리에서 이만큼 더 민다. 임시 값(#127).")]
        [SerializeField, Min(0f)] private float pushDistance = 2.5f;

        [Tooltip("밀어내는 시간, 초. 평지에서 이 시간 동안 밀어내는 거리를 가서 착지한다(수평 속도 = 거리 ÷ 시간, 2.5m ÷ 0.25초 = 10m/s). " +
            "줄이면 더 빨리 날아간다. 0이면 뜨지 않고 한 프레임에 민다. 임시 값(#159).")]
        [SerializeField, Min(0f)] private float pushDuration = 0.25f;

        [Tooltip("밀어내는 방향의 최대 각도, 도(0~90). 돌진 방향을 주로 하고, 돌진 경로의 중심선에서 판정 반경만큼 치우친 적은 " +
            "그쪽 앞으로 이 각도만큼 기운 대각선으로 민다. 중심선 위의 적은 돌진 방향 그대로. 90에 가까우면 옆으로 민다. 클라 제안의 임시 값(#127).")]
        [SerializeField, Range(0f, 90f)] private float pushMaxAngle = 30f;

        [Tooltip("밀리던 적이 벽이나 상자에 막혔을 때 주는 추가 스킬 피해. 0이면 주지 않는다. 기획서에 수치가 없는 임시 값(#127).")]
        [SerializeField, Min(0)] private int pushBlockedDamage = 10;

        [Tooltip("밀리던 적이 벽이나 상자에 막혔을 때 기절시키는 시간, 초. 기절한 적은 움직이지도 공격하지도 않는다. 0이면 기절시키지 않는다.")]
        [SerializeField, Min(0f)] private float pushBlockedStunDuration = 2f;

        [Tooltip("밀어낼 때 뜨는 높이, m. 밀어내는 시간 동안 밀어내는 거리를 가면서 이 높이까지 떴다가 내려온다(포물선, 힘은 코드가 계산). " +
            "뜬 동안 적은 움직이지도 공격하지도 못한다. 0이면(또는 밀어내는 시간이 0이면) 뜨지 않고 수평으로만 밀린다. 임시 값(#159).")]
        [SerializeField, Min(0f)] private float pushHeight = 0.5f;

        [Tooltip("돌진 처음부터 끝까지 끌려온 적이 밀려나는 세기의 비율. 1이면 끌려간 시간과 무관하게 모두 같은 세기. " +
            "막바지에 닿은 적은 밀어내는 거리·높이 그대로, 오래 끌려온 적일수록 이 값까지 선형으로 줄어든다" +
            "(거리·높이 × 세기, 시간 × √세기). 임시 값(#159).")]
        [SerializeField, Range(0f, 1f)] private float pushMinScale = 0.3f;

        [Header("뿔 들이받기: 돌진 중 끌고 가기")]
        [Tooltip("끌고 가는 적의 옆 간격 배율(단위 없음). 닿은 순간 엠버와의 옆 간격(m)에 이 값을 곱한 자리로 끌고 간다. 임시 값(#127).")]
        [SerializeField, Min(0f)] private float carrySideFactor = 0.8f;

        [Tooltip("끌고 가는 적을 정한 자리로 옮기는 부드러움, 초(지수 보정의 시간 상수). 0이면 바로 그 자리. 임시 값(#127).")]
        [SerializeField, Min(0f)] private float carrySmoothTime = 0.1f;

        [Header("붉은 코 폭주 (궁극기)")]
        [Tooltip("재사용 대기, 초. 게이지가 조건이라 보통 0.")]
        [SerializeField, Min(0f)] private float frenzyCooldown;

        [Tooltip("지속 시간, 초.")]
        [SerializeField, Min(0f)] private float frenzyDuration = 8f;

        [Tooltip("폭주 중 피해 배율.")]
        [SerializeField, Min(0.01f)] private float frenzyDamageMultiplier = 1.3f;

        [Tooltip("폭주 중 연사 배율.")]
        [SerializeField, Min(0.01f)] private float frenzyFireRateMultiplier = 1.5f;

        [Tooltip("켜면 폭주 중에도 게이지가 찬다. 끄면 폭주가 끝날 때까지 차지 않는다.")]
        [SerializeField] private bool frenzyChargesGauge;

        [Header("방울 호령 (스킬 2)")]
        [Tooltip("재사용 대기, 초.")]
        [SerializeField, Min(0f)] private float hornCallCooldown = 14f;

        [Tooltip("지속 시간, 초.")]
        [SerializeField, Min(0f)] private float hornCallDuration = 6f;

        [Tooltip("아군 이동 속도 배율.")]
        [SerializeField, Min(0.01f)] private float hornCallMoveSpeedMultiplier = 1.2f;

        [Tooltip("아군 재장전 속도 배율.")]
        [SerializeField, Min(0.01f)] private float hornCallReloadSpeedMultiplier = 1.3f;

        [Tooltip("반경, m. 쓰는 순간 엠버에서 이 거리 안의 아군(엠버 포함)이 대상이다.")]
        [SerializeField, Min(0f)] private float hornCallRadius = 10f;

        [Tooltip("최대 시전 시간, 초. 누르면 호령 동작이 바로 시작되고, 효과는 동작에서 팔이 내려오는 순간(Ember_HornCall 클립의 " +
            "애니메이션 이벤트 HornCallRelease) 걸린다. 이벤트가 이 시간 안에 오지 않으면(몸이 없거나 동작이 미뤄지거나 끊긴 경우) " +
            "이 시간에 걸린다. 이벤트 시각보다 조금 길게 둔다. 0이면 누르는 순간 건다. 임시 값.")]
        [SerializeField, Min(0f)] private float hornCallWindUp = 0.9f;

        /// <summary>HUD에 보일 스킬 이름(#212). 규칙에는 쓰지 않는다.</summary>
        public AbilitySlotNames Names => names;

        /// <summary>지금 값으로 EmberKitDefinition을 새로 만든다. 값이 범위를 벗어나 있으면 예외가 난다.</summary>
        public EmberKitDefinition ToDefinition()
        {
            return new EmberKitDefinition(ultimateMax, sharedGap,
                new AbilityDefinition(chargeCooldown, chargeDuration), chargeSpeed, chargeHitRadius, pushDistance,
                pushDuration, chargeDamage,
                new AbilityDefinition(frenzyCooldown, frenzyDuration), frenzyDamageMultiplier,
                frenzyFireRateMultiplier, frenzyChargesGauge,
                new AbilityDefinition(hornCallCooldown, hornCallDuration), hornCallMoveSpeedMultiplier,
                hornCallReloadSpeedMultiplier, hornCallRadius, chargeWallStopAngle, pushMaxAngle, pushBlockedDamage,
                pushBlockedStunDuration, carrySideFactor, carrySmoothTime, chargeCrateHitPause, pushHeight,
                pushMinScale, hornCallWindUp);
        }

#if UNITY_EDITOR
        /// <summary>
        /// 에디터에서 이 에셋의 값이 바뀌었다(인스펙터 편집, 되돌리기 등 OnValidate가 불릴 때). 에디터 전용이다(#158).
        /// 플레이 중 수치 조정을 진행 중인 판에 바로 반영하려는 쪽이 듣는다. 값이 범위 안인지는 듣는 쪽이 ToDefinition으로 확인한다.
        /// </summary>
        public event System.Action Changed;

        private void OnValidate()
        {
            Changed?.Invoke();
        }
#endif
    }
}
