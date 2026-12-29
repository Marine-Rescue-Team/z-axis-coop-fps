using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>하역 컨베이어(#360)의 수치. Data/Devices/Conveyor 하나를 맵의 모든 컨베이어가 쓴다. 값은 기획서의 것이다.</summary>
    [CreateAssetMenu(fileName = "Conveyor", menuName = "Game/Conveyor Settings")]
    public sealed class ConveyorSettingsAsset : ScriptableObject
    {
        [Tooltip("한 번 켜면 도는 시간, 초.")]
        [SerializeField, Min(0.1f)] private float runTime = 8f;

        [Tooltip("멈춘 뒤 다시 켤 수 있을 때까지의 시간, 초.")]
        [SerializeField, Min(0.1f)] private float cooldownTime = 20f;

        [Tooltip("벨트 위의 일반 적을 입구 쪽으로 미는 속도, m/s.")]
        [SerializeField, Min(0.1f)] private float speed = 3f;

        public ConveyorSettings ToSettings()
        {
            return new ConveyorSettings(runTime, cooldownTime, speed);
        }
    }
}
