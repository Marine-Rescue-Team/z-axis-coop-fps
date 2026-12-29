using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 고드름 자리 하나를 그린다(#359). 매달린 상자의 색으로 단계를, 고드름의 크기로 얼마나 자랐는지를, 바닥의 원으로 낙하 범위를 보인다.
    /// 모양은 임시다. 규칙은 바꾸지 않고 IcicleLink의 지금 값만 읽는다. 전용 서버에서는 렌더러가 보이지 않을 뿐 해가 없다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(IcicleLink))]
    public sealed class IcicleView : MonoBehaviour
    {
        /// <summary>다 자란 고드름의 길이, m. 맞는 자리도 상자 아래로 이만큼 내려온다.</summary>
        public const float SpikeLength = 3.2f;

        // 떨어진 뒤 깨진 조각이 보이는 시간, 초.
        private const float ShatterTime = 0.5f;

        // 경고 시간의 끝에서 이 비율만큼이 실제로 떨어지는 시간이다. 그 전에는 매달려 흔들린다.
        private const float DropPortion = 0.6f;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Color OffColor = new Color(0.3f, 0.33f, 0.36f);
        private static readonly Color RegrowingColor = new Color(0.16f, 0.24f, 0.42f);
        private static readonly Color FormingColor = new Color(0.75f, 0.9f, 0.97f);
        private static readonly Color ReadyColor = new Color(0.05f, 0.45f, 0.95f);
        private static readonly Color DamagedColor = new Color(0.5f, 0.2f, 0.85f);
        private static readonly Color WarningColor = new Color(1f, 0.15f, 0.1f);

        // 뿌리의 자리(x, z)와 길이, 굵기. 가운데 하나가 가장 크다.
        private static readonly Vector4[] Spikes =
        {
            new Vector4(0f, 0f, SpikeLength, 0.8f), new Vector4(1.3f, 0.6f, 2.2f, 0.55f), new Vector4(-1.2f, 0.9f, 2f, 0.5f),
            new Vector4(0.5f, -1.4f, 2.4f, 0.6f), new Vector4(-1.2f, -1f, 1.7f, 0.5f),
        };

        private static Mesh spikeMesh;

        [Tooltip("매달린 상자.")]
        [SerializeField] private Renderer box;

        [Tooltip("고드름이 매달리는 자리. 여기 아래에 모양을 만든다.")]
        [SerializeField] private MeshFilter spikes;

        [Tooltip("바닥의 낙하 범위 표시. 지름 1인 납작한 원기둥.")]
        [SerializeField] private Renderer warning;

        private IcicleLink link;
        private Renderer spikeRenderer;
        private MaterialPropertyBlock block;
        private Vector3 hangPosition;

        private void Awake()
        {
            link = GetComponent<IcicleLink>();
            spikes.sharedMesh = SpikeMesh();
            spikeRenderer = spikes.GetComponent<Renderer>();
            block = new MaterialPropertyBlock();
            hangPosition = spikes.transform.position;
            Tint(warning, WarningColor);
        }

        private void LateUpdate()
        {
            Draw();
        }

        internal void Draw()
        {
            var icicle = link.Icicle;
            var settings = icicle.Settings;
            var elapsed = icicle.Elapsed;
            var size = 0f;
            var flat = 1f;
            var position = hangPosition;
            var color = OffColor;
            switch (icicle.State)
            {
                case IcicleState.Forming:
                    size = Mathf.Lerp(0.1f, 1f, elapsed / settings.FormingTime);
                    color = FormingColor;
                    break;
                case IcicleState.Ready:
                    size = 1f;
                    color = Color.Lerp(DamagedColor, ReadyColor, (float)icicle.CurrentHealth / settings.MaxHealth);
                    break;
                case IcicleState.Falling:
                    size = 1f;
                    color = WarningColor;
                    position = FallingPosition(elapsed / settings.WarningTime);
                    break;
                case IcicleState.Regrowing:
                    color = RegrowingColor;
                    if (elapsed >= ShatterTime)
                    {
                        break;
                    }

                    // 깨져서 납작하게 퍼진다.
                    size = 1.2f;
                    flat = Mathf.Lerp(0.35f, 0.02f, elapsed / ShatterTime);
                    position = link.GroundPoint + Vector3.up * (SpikeLength * size * flat);
                    break;
            }

            spikeRenderer.enabled = size > 0f;
            spikes.transform.position = position;
            SetWorldScale(spikes.transform, new Vector3(size, size * flat, size));
            Tint(spikeRenderer, icicle.State == IcicleState.Falling ? ReadyColor
                : icicle.State == IcicleState.Regrowing ? FormingColor : color);
            Tint(box, color);
            warning.enabled = icicle.State == IcicleState.Falling;
            SetWorldScale(warning.transform, new Vector3(settings.Radius * 2f, 0.02f, settings.Radius * 2f));
        }

        private Vector3 FallingPosition(float progress)
        {
            var drop = Mathf.Clamp01((progress - (1f - DropPortion)) / DropPortion);
            if (drop <= 0f)
            {
                return hangPosition + new Vector3(Mathf.Sin(progress * 60f) * 0.08f, 0f, 0f);
            }

            return Vector3.Lerp(hangPosition, link.GroundPoint + Vector3.up * SpikeLength, drop * drop);
        }

        // 매달린 상자는 가로세로가 다른 스케일이라 그 아래의 것은 월드 크기로 맞춘다.
        private static void SetWorldScale(Transform target, Vector3 size)
        {
            var parent = target.parent.lossyScale;
            target.localScale = new Vector3(size.x / parent.x, size.y / parent.y, size.z / parent.z);
        }

        private void Tint(Renderer target, Color color)
        {
            block.SetColor(BaseColor, color);
            target.SetPropertyBlock(block);
        }

        // 뿌리가 원점이고 아래로 뾰족한 팔각뿔 여러 개. 처음 쓸 때 한 번 만들어 모두 나눠 쓴다.
        private static Mesh SpikeMesh()
        {
            if (spikeMesh != null)
            {
                return spikeMesh;
            }

            const int sides = 8;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var spike in Spikes)
            {
                var root = new Vector3(spike.x, 0f, spike.y);
                for (var i = 0; i < sides; i++)
                {
                    var a = Mathf.PI * 2f * i / sides;
                    var b = Mathf.PI * 2f * (i + 1) / sides;

                    // 면마다 꼭짓점을 따로 두어 각진 얼음처럼 보이게 한다.
                    triangles.Add(vertices.Count);
                    triangles.Add(vertices.Count + 1);
                    triangles.Add(vertices.Count + 2);
                    vertices.Add(root + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * spike.w);
                    vertices.Add(root + new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)) * spike.w);
                    vertices.Add(root + Vector3.down * spike.z);
                }
            }

            spikeMesh = new Mesh { name = "Icicle Spikes", hideFlags = HideFlags.HideAndDontSave };
            spikeMesh.SetVertices(vertices);
            spikeMesh.SetTriangles(triangles, 0);
            spikeMesh.RecalculateNormals();
            spikeMesh.RecalculateBounds();
            return spikeMesh;
        }
    }
}
