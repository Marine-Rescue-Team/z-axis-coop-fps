using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 전구 장식 그랩(#355)을 보인다. 겨누는 선, 줄에 달려 날아가는 전구, 되감기는 줄. 판정은 하지 않는다.
    /// 값은 EnemyAttackFeedback.Show가 넘긴다. 서버와 클라가 같은 표시를 쓴다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BulbGrabView : MonoBehaviour
    {
        // 겨누는 선은 계속 새로 온다. 이만큼 오지 않으면 끊긴 것으로 보고 지운다, 초.
        private const float AimTimeout = 0.4f;

        // 다 날아간 뒤 끝났다는 알림을 기다리는 시간, 초.
        private const float EndTimeout = 1f;

        private const float MinRewindTime = 0.25f;

        [Tooltip("겨누는 선. 꺼 둔 자식.")]
        [SerializeField] private LineRenderer aimLine;

        [Tooltip("손에서 전구까지의 줄. 꺼 둔 자식.")]
        [SerializeField] private LineRenderer cord;

        [Tooltip("날아가는 전구. 꺼 둔 자식.")]
        [SerializeField] private Transform bulb;

        private EnemyAttackKind phase;
        private bool showing;
        private float elapsed;
        private float duration;
        private Vector3 from;
        private Vector3 to;

        private Vector3 Hand => transform.position + Vector3.up * BulbGrab.HandHeight;

        public void Show(EnemyAttackView view)
        {
            // 던지기 전에 끊긴 것이면 되감을 전구가 없다.
            if (view.Kind == EnemyAttackKind.GrabEnd && !(showing && phase == EnemyAttackKind.GrabThrow))
            {
                Hide();
                return;
            }

            phase = view.Kind;
            showing = true;
            elapsed = 0f;
            from = view.From;
            to = view.To;
            duration = phase == EnemyAttackKind.GrabEnd ? Mathf.Max(MinRewindTime, view.FlightTime) : view.FlightTime;
            Draw();
        }

        private void LateUpdate()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (!showing)
            {
                return;
            }

            elapsed += deltaTime;
            var limit = phase == EnemyAttackKind.GrabAim ? AimTimeout
                : phase == EnemyAttackKind.GrabThrow ? duration + EndTimeout
                : duration;
            if (elapsed >= limit)
            {
                Hide();
                return;
            }

            Draw();
        }

        private void OnDisable()
        {
            Hide();
        }

        private void Draw()
        {
            var aiming = phase == EnemyAttackKind.GrabAim;
            SetActive(aimLine, aiming);
            SetActive(cord, !aiming);
            SetActive(bulb, !aiming);
            if (aiming)
            {
                SetLine(aimLine, to);
                return;
            }

            var ratio = duration > 0f ? Mathf.Clamp01(elapsed / duration) : 1f;
            var point = phase == EnemyAttackKind.GrabThrow ? Vector3.Lerp(from, to, ratio) : Vector3.Lerp(to, Hand, ratio);
            SetLine(cord, point);
            if (bulb != null)
            {
                bulb.position = point;
            }
        }

        private void Hide()
        {
            showing = false;
            SetActive(aimLine, false);
            SetActive(cord, false);
            SetActive(bulb, false);
        }

        private void SetLine(LineRenderer line, Vector3 end)
        {
            if (line != null)
            {
                line.SetPosition(0, Hand);
                line.SetPosition(1, end);
            }
        }

        private static void SetActive(Component part, bool active)
        {
            if (part != null && part.gameObject.activeSelf != active)
            {
                part.gameObject.SetActive(active);
            }
        }
    }
}
