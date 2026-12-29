using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 썰매 소환(#356)을 보인다. 바닥에 그은 경로와 그 위를 달리는 썰매. 판정은 하지 않는다.
    /// 값은 EnemyAttackFeedback.Show가 넘기고, 길은 받은 시작점과 방향으로 이 PC에서 다시 구한다(지형이 같아 서버와 같다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SantaSledView : MonoBehaviour
    {
        // 끝났다는 알림이 오지 않으면 이만큼 더 기다렸다 지운다, 초.
        private const float EndTimeout = 0.5f;

        // 바닥에 묻히지 않게 띄우는 높이, m.
        private const float MarkerLift = 0.06f;

        [Tooltip("바닥의 경로. 꺼 둔 자식.")]
        [SerializeField] private LineRenderer marker;

        [Tooltip("달리는 썰매. 발이 원점이고 앞이 +Z. 꺼 둔 자식.")]
        [SerializeField] private Transform sled;

        private readonly SledPath path = new SledPath();
        private bool showing;
        private bool running;
        private float elapsed;
        private float duration;
        private float speed;

        public void Show(EnemyAttackView view)
        {
            if (view.Kind == EnemyAttackKind.SledEnd)
            {
                Hide();
                return;
            }

            // 알림을 놓치고 들어온 PC도 달리는 썰매는 볼 수 있게 매번 길을 새로 구한다.
            var way = view.To - view.From;
            way.y = 0f;
            path.Build(view.From, way, way.magnitude);
            running = view.Kind == EnemyAttackKind.SledRun;
            elapsed = 0f;
            duration = view.FlightTime;
            speed = running && duration > 0f ? way.magnitude / duration : 0f;
            showing = true;
            DrawMarker();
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
            if (elapsed >= duration + EndTimeout)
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

        private void DrawMarker()
        {
            if (marker == null)
            {
                return;
            }

            marker.gameObject.SetActive(true);
            marker.positionCount = path.Points.Count;
            for (var index = 0; index < path.Points.Count; index++)
            {
                marker.SetPosition(index, path.Points[index] + Vector3.up * MarkerLift);
            }
        }

        private void Draw()
        {
            if (sled == null)
            {
                return;
            }

            sled.gameObject.SetActive(running);
            if (!running)
            {
                return;
            }

            var travelled = elapsed * speed;
            var point = path.PointAt(travelled);
            var ahead = path.PointAt(travelled + 0.5f) - point;
            sled.SetPositionAndRotation(point,
                Quaternion.LookRotation(ahead.sqrMagnitude > 1e-4f ? ahead : path.Direction));
        }

        private void Hide()
        {
            showing = false;
            if (marker != null)
            {
                marker.gameObject.SetActive(false);
            }

            if (sled != null)
            {
                sled.gameObject.SetActive(false);
            }
        }
    }
}
