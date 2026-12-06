using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.Dev
{
    /// <summary>
    /// 이동 시험용 임시 AI. 목표를 향한 방향을 플레이어 입력과 같은 MoveIntent로 넣는다.
    /// 정식 적 AI가 생기면 지운다.
    /// </summary>
    [RequireComponent(typeof(UnitMotorDriver))]
    public sealed class DevChaseMover : MonoBehaviour
    {
        [SerializeField] private Transform target;

        [Tooltip("목표와 이 거리(m) 안이면 멈춘다.")]
        [SerializeField, Min(0f)] private float stopDistance = 1.5f;

        private UnitMotorDriver driver;

        private void Awake()
        {
            driver = GetComponent<UnitMotorDriver>();
        }

        private void Update()
        {
            if (target == null)
            {
                driver.SetIntent(MoveIntent.None);
                return;
            }

            var toTarget = target.position - transform.position;
            toTarget.y = 0f;
            var direction = toTarget.magnitude > stopDistance ? toTarget.normalized : Vector3.zero;
            driver.SetIntent(new MoveIntent(new System.Numerics.Vector3(direction.x, 0f, direction.z), false));
        }
    }
}
