using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 표면에 덮어 보였다가 서서히 사라지는 데칼 표시(#170: 뿔 들이받기로 벽에 부딪힌 자리의 균열). 프리팹 맨 위, URP Decal Projector와
    /// 같은 오브젝트에 붙인다. 켜질 때마다(OnEnable, Play) 처음부터: holdTime 동안 그대로 보이고, fadeTime 동안
    /// DecalProjector.fadeFactor를 opacity에서 0으로 줄인 뒤 스스로 꺼진다(SetActive(false)). 파괴하지 않으므로 띄운 쪽이 다시 쓴다
    /// (EmberKitFeedback이 꺼진 것을 Play로 다시 켠다).
    /// 크기: 켜질 때 투영 상자의 가로·세로를 diameter로 맞춘다. 깊이(상자의 Z 크기)와 중심(Pivot)은 프리팹의 Decal Projector 값을 그대로 둔다.
    /// 투영 방향은 오브젝트의 +Z다. 띄우는 쪽이 +Z를 면 안쪽(법선 반대)으로 맞춘다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DecalProjector))]
    public sealed class FeedbackDecalFade : MonoBehaviour
    {
        [Tooltip("초. 띄운 뒤 그대로 보이는 시간.")]
        [SerializeField, Min(0f)] private float holdTime = 2f;

        [Tooltip("초. 그 뒤 서서히 투명해져 사라지는 시간. 0이면 유지 시간이 끝나면 바로 사라진다.")]
        [SerializeField, Min(0f)] private float fadeTime = 1.5f;

        [Tooltip("m. 데칼의 가로·세로(투영 상자의 X, Y). 깊이(Z)와 Pivot은 Decal Projector에서 정한다.")]
        [SerializeField, Min(0.01f)] private float diameter = 1.5f;

        [Tooltip("처음(사라지기 전)의 불투명도. Decal Projector의 Opacity(fadeFactor)에 넣는다.")]
        [SerializeField, Range(0f, 1f)] private float opacity = 1f;

        [Tooltip("켜면 Play로 띄울 때마다 투영 방향(+Z)을 축으로 무작위로 돌린다(같은 무늬가 나란히 보이지 않게).")]
        [SerializeField] private bool randomRoll = true;

        private DecalProjector projector;
        private float elapsed;

        /// <summary>보이는 중인지(유지 중이거나 사라지는 중). 다 사라져 꺼졌으면 false.</summary>
        public bool IsPlaying => this != null && gameObject.activeSelf && elapsed < holdTime + fadeTime;

        /// <summary>
        /// 월드 position에, +Z가 rotation의 앞(면 안쪽)을 보게 놓고 처음부터 다시 보인다. randomRoll이면 +Z를 축으로 무작위로 돌린다.
        /// 꺼져 있었으면 켠다.
        /// </summary>
        public void Play(Vector3 position, Quaternion rotation)
        {
            if (randomRoll)
            {
                rotation *= Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.forward);
            }

            transform.SetPositionAndRotation(position, rotation);
            gameObject.SetActive(true);
            Restart();
        }

        private void OnEnable()
        {
            Restart();
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        /// <summary>시간을 흘린다. Update가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Step(float deltaTime)
        {
            if (!(deltaTime > 0f) || !gameObject.activeSelf)
            {
                return;
            }

            elapsed += deltaTime;
            if (elapsed >= holdTime + fadeTime)
            {
                // 다 사라졌다. 파괴하지 않고 꺼 둔다(띄운 쪽이 다시 쓴다).
                gameObject.SetActive(false);
                return;
            }

            Apply();
        }

        private void Restart()
        {
            elapsed = 0f;
            if (projector == null)
            {
                projector = GetComponent<DecalProjector>();
            }

            var size = projector.size;
            projector.size = new Vector3(diameter, diameter, size.z);
            Apply();
        }

        private void Apply()
        {
            var fading = elapsed - holdTime;
            var visible = fading > 0f && fadeTime > 0f ? 1f - Mathf.Clamp01(fading / fadeTime) : 1f;
            projector.fadeFactor = opacity * visible;
        }
    }
}
