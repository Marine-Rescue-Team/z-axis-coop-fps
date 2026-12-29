using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 컨베이어 하나를 그린다(#360). 벨트 위의 화살표는 미는 방향을 가리키고 도는 동안 실제 속도로 흐른다.
    /// 패널은 초록(쓸 수 있음), 노랑(도는 중), 빨강(재사용 대기)이고, 막대는 남은 가동 시간이나 찬 재사용 시간을 보인다.
    /// 모양은 임시다. 규칙은 바꾸지 않고 ConveyorLink의 지금 값만 읽는다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ConveyorLink))]
    public sealed class ConveyorView : MonoBehaviour
    {
        // 화살표 사이의 간격과 벨트 윗면에서 띄우는 높이, m.
        private const float Spacing = 2f;
        private const float Lift = 0.02f;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Color ReadyColor = new Color(0.15f, 0.8f, 0.3f);
        private static readonly Color RunningColor = new Color(1f, 0.8f, 0.1f);
        private static readonly Color CooldownColor = new Color(0.6f, 0.12f, 0.1f);
        private static readonly Color IdleArrowColor = new Color(0.62f, 0.62f, 0.62f);
        private static readonly Color BarColor = new Color(0.95f, 0.95f, 0.95f);

        [Tooltip("벨트 위의 화살표. 모양은 실행할 때 벨트 크기에 맞춰 만든다.")]
        [SerializeField] private MeshFilter arrows;

        [Tooltip("패널의 판.")]
        [SerializeField] private Renderer board;

        [Tooltip("패널의 막대. 폭이 남은 비율이다.")]
        [SerializeField] private Renderer bar;

        private ConveyorLink link;
        private Renderer arrowRenderer;
        private MaterialPropertyBlock block;
        private Mesh mesh;
        private Vector3 arrowOrigin;
        private Vector3 barScale;

        private void Awake()
        {
            link = GetComponent<ConveyorLink>();
            block = new MaterialPropertyBlock();
            arrowRenderer = arrows.GetComponent<Renderer>();
            barScale = bar.transform.localScale;
            var belt = link.Belt;
            arrowOrigin = belt.TransformPoint(new Vector3(0f, 0.5f, 0f)) + Vector3.up * Lift;

            // 벨트의 어느 변이 미는 방향인지는 벨트를 놓은 방향에 달렸다.
            var alongX = Mathf.Abs(Vector3.Dot(belt.right, link.Direction)) > 0.7f;
            var size = belt.lossyScale;
            mesh = ArrowMesh(alongX ? size.x : size.z, alongX ? size.z : size.x);
            arrows.sharedMesh = mesh;
            Tint(bar, BarColor);
        }

        private void OnDestroy()
        {
            Destroy(mesh);
        }

        private void LateUpdate()
        {
            var conveyor = link.Conveyor;
            var settings = conveyor.Settings;
            var moved = 0f;
            var fill = 1f;
            var color = ReadyColor;
            if (conveyor.State == ConveyorState.Running)
            {
                moved = Mathf.Repeat(conveyor.Elapsed * settings.Speed, Spacing);
                fill = 1f - conveyor.Elapsed / settings.RunTime;
                color = RunningColor;
            }
            else if (conveyor.State == ConveyorState.Cooldown)
            {
                fill = conveyor.Elapsed / settings.CooldownTime;
                color = CooldownColor;
            }

            arrows.transform.position = arrowOrigin + link.Direction * moved;
            Tint(arrowRenderer, conveyor.State == ConveyorState.Running ? RunningColor : IdleArrowColor);
            Tint(board, color);
            bar.transform.localScale = new Vector3(barScale.x * Mathf.Clamp01(fill), barScale.y, barScale.z);
        }

        private void Tint(Renderer target, Color color)
        {
            block.SetColor(BaseColor, color);
            target.SetPropertyBlock(block);
        }

        // 가운데가 원점이고 +Z를 가리키는 꺾쇠를 벨트 길이만큼 늘어놓는다. 앞으로 한 칸 흘러도 벨트 밖으로 나가지 않게 앞쪽 한 칸을 비운다.
        private static Mesh ArrowMesh(float length, float width)
        {
            var half = width * 0.35f;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (var z = -length * 0.5f + 0.7f; z + Spacing + 0.7f <= length * 0.5f; z += Spacing)
            {
                foreach (var side in new[] { -1f, 1f })
                {
                    var first = vertices.Count;
                    vertices.Add(new Vector3(0f, 0f, z + 0.6f));
                    vertices.Add(new Vector3(0f, 0f, z + 0.15f));
                    vertices.Add(new Vector3(side * half, 0f, z - 0.6f));
                    vertices.Add(new Vector3(side * half, 0f, z - 0.15f));

                    // 위에서 보이게 도는 방향을 맞춘다.
                    triangles.AddRange(side > 0f
                        ? new[] { first, first + 3, first + 1, first + 1, first + 3, first + 2 }
                        : new[] { first, first + 1, first + 3, first + 1, first + 2, first + 3 });
                }
            }

            var mesh = new Mesh { name = "Conveyor Arrows", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
