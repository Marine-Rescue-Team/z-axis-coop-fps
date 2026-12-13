using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 표시 프리팹의 수명. 프리팹 맨 위 오브젝트에 붙인다.
    /// lifetime이 0보다 크면 띄운 뒤 그 초가 지나면 스스로 파괴된다(1회 표시: 피격 번쩍, 총구 불꽃 등).
    /// 0이면 스스로 사라지지 않고, 띄운 연결 컴포넌트(UnitFeedback 등)가 상태가 끝날 때 지운다(지속 표시: 쓰러짐, 재장전 등).
    /// 이 컴포넌트가 없는 프리팹은 0과 같다. 1회 슬롯에 수명 없는 프리팹을 넣으면 다음 판(다시 연결)까지 남는다.
    /// 지속 슬롯에 수명 있는 프리팹을 넣으면 상태가 이어져도 수명이 끝나면 사라지고, 상태가 다시 시작될 때 다시 뜬다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FeedbackLifetime : MonoBehaviour
    {
        [Tooltip("초. 0보다 크면 띄운 뒤 이 시간이 지나면 스스로 파괴한다. 0이면 띄운 쪽이 지울 때까지 남는다.")]
        [SerializeField, Min(0f)] private float lifetime = 0.2f;

        /// <summary>수명, 초. 0이면 지속 표시.</summary>
        public float Lifetime => lifetime;

        private void Awake()
        {
            if (lifetime > 0f)
            {
                Destroy(gameObject, lifetime);
            }
        }
    }
}
