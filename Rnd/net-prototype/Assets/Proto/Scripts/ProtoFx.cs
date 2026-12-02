using UnityEngine;

namespace Proto
{
    /// <summary>클라이언트 전용 연출. 잠깐 보였다 사라지는 구·원판. 헤드리스에서는 아무것도 하지 않는다.</summary>
    public static class ProtoFx
    {
        public static void Flash(Vector3 position, float radius, Color color, float seconds = 0.4f, bool disk = false)
        {
            if (Application.isBatchMode) return;
            var go = GameObject.CreatePrimitive(disk ? PrimitiveType.Cylinder : PrimitiveType.Sphere);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.localScale = disk ? new Vector3(radius * 2f, 0.02f, radius * 2f) : Vector3.one * radius * 2f;
            ProtoWorld.Paint(go, color);
            go.AddComponent<FxFade>().Init(seconds);
        }

        /// <summary>탄도선: 두 점 사이에 가는 막대를 잠깐 그린다.</summary>
        public static void Tracer(Vector3 from, Vector3 to, Color color, float seconds = 0.08f)
        {
            if (Application.isBatchMode) return;
            var length = Vector3.Distance(from, to);
            if (length < 0.01f) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.position = (from + to) * 0.5f;
            go.transform.rotation = Quaternion.LookRotation(to - from);
            go.transform.localScale = new Vector3(0.05f, 0.05f, length);
            ProtoWorld.Paint(go, color);
            Object.Destroy(go, seconds);
        }

        sealed class FxFade : MonoBehaviour
        {
            float end;
            Vector3 startScale;

            public void Init(float seconds)
            {
                end = Time.time + seconds;
                startScale = transform.localScale;
            }

            void Update()
            {
                var left = end - Time.time;
                if (left <= 0f) { Destroy(gameObject); return; }
                transform.localScale = startScale * Mathf.Lerp(0.3f, 1f, left / 0.4f);
            }
        }
    }
}
