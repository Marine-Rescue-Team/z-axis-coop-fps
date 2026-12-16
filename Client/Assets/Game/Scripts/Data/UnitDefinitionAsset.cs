using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 인스펙터에서 편집하는 유닛 데이터. 규칙 계층은 이 에셋이 아니라 ToDefinition()이 만든 UnitDefinition을 쓴다.
    /// </summary>
    [CreateAssetMenu(fileName = "UnitDefinition", menuName = "Game/Unit Definition")]
    public class UnitDefinitionAsset : ScriptableObject
    {
        [SerializeField, Min(1)] private int maxHealth = 100;

        [Header("쓰러짐")]
        [Tooltip("켜면 쓰러지는 즉시 게임에서 제거된다. 끄면 쓰러진 채 남는다.")]
        [SerializeField] private bool removeOnDowned;

        [Header("부활")]
        [Tooltip("켜면 쓰러지고 Auto Revive Delay초 뒤 자동으로 부활한다. 끄면 바깥에서 부활시킬 때까지 쓰러져 있다.")]
        [SerializeField] private bool autoRevive;

        [SerializeField, Min(0f)] private float autoReviveDelay = 10f;

        [Tooltip("자동 부활이나 UnitRegistry.Revive로 되살릴 때의 위치.")]
        [SerializeField] private RevivePointRule revivePoint = RevivePointRule.DownedPosition;

        [Tooltip("부활 시 체력. 최대 체력에 대한 비율.")]
        [SerializeField, Range(0.01f, 1f)] private float reviveHealthRatio = 1f;

        [Tooltip("부활 직후 피해를 받지 않는 초. 0이면 부활 즉시 피해를 받는다.")]
        [SerializeField, Min(0f)] private float reviveInvincibleDuration;

        [Header("면역")]
        [Tooltip("켜면 기절하지 않는다. 기획서: 보스는 기절에 면역.")]
        [SerializeField] private bool immuneToStun;

        [Tooltip("켜면 밀리지 않는다(엠버의 돌진에 끌려가거나 날아가지 않고 피해만 받는다). 기획서: 보스는 밀리지 않음.")]
        [SerializeField] private bool immuneToPush;

        [Header("이동")]
        [Tooltip("지면 최고 수평 속도(m/s).")]
        [SerializeField, Min(0f)] private float maxSpeed = 5.5f;

        [Tooltip("이동 입력이 있을 때 목표 속도로 다가가는 율(m/s²).")]
        [SerializeField, Min(0f)] private float acceleration = 50f;

        [Tooltip("이동 입력이 없을 때 멈추는 율(m/s²).")]
        [SerializeField, Min(0f)] private float friction = 40f;

        [Tooltip("공중에서 가속과 마찰에 곱하는 비율.")]
        [SerializeField, Range(0f, 1f)] private float airControl = 0.3f;

        [Tooltip("중력 가속도(m/s²). 아래로 작용한다.")]
        [SerializeField, Min(0f)] private float gravity = 20f;

        [Tooltip("점프 순간의 위 방향 속도(m/s). 0이면 점프하지 않는다.")]
        [SerializeField, Min(0f)] private float jumpSpeed = 7f;

        [Tooltip("낙하 속도 상한(m/s).")]
        [SerializeField, Min(0.01f)] private float maxFallSpeed = 30f;

        [Header("앉기")]
        [Tooltip("앉아 있는 동안 최고 속도에 곱하는 비율. 임시 값(#98). 몸 판정 높이와 눈높이는 프리팹의 UnitMotorDriver와 PlayerLook에 있다.")]
        [SerializeField, Range(0f, 1f)] private float crouchSpeedMultiplier = MotorSettings.DefaultCrouchSpeedMultiplier;

        /// <summary>지금 값으로 UnitDefinition을 새로 만든다. 값이 범위를 벗어나 있으면 예외가 난다.</summary>
        public UnitDefinition ToDefinition()
        {
            var movement = new MotorSettings(maxSpeed, acceleration, friction, airControl, gravity, jumpSpeed,
                maxFallSpeed, crouchSpeedMultiplier);
            return new UnitDefinition(maxHealth, removeOnDowned, autoRevive, autoReviveDelay, revivePoint,
                reviveHealthRatio, movement, reviveInvincibleDuration, immuneToStun, immuneToPush);
        }
    }
}
