using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>
    /// 입구에 붙는 진입 경로(#362). 이 입구에서 나온 적이 거점으로 가는 길에 차례로 지날 점들이다.
    /// 맵 편집 창에서 놓은 점을 맵 빌더가 적는다. 비어 있으면 적은 가장 짧은 길로 간다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EntranceRoute : MonoBehaviour
    {
        [Tooltip("차례로 지날 점(이 오브젝트 기준). 맵 편집 창에서 고치고 맵을 다시 만든다.")]
        [SerializeField] private Vector3[] points = Array.Empty<Vector3>();

        /// <summary>지날 점들(월드).</summary>
        public Vector3[] WorldPoints()
        {
            return Array.ConvertAll(points, transform.TransformPoint);
        }

        /// <summary>지날 점들을 정한다(월드). 맵 빌더와 테스트가 쓴다.</summary>
        public void SetWorldPoints(IReadOnlyList<Vector3> world)
        {
            points = new Vector3[world.Count];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = transform.InverseTransformPoint(world[i]);
            }
        }

        private void OnDrawGizmosSelected()
        {
            var from = transform.position;
            Gizmos.color = new Color(1f, 0.42f, 0.6f);
            foreach (var point in WorldPoints())
            {
                Gizmos.DrawLine(from + Vector3.up, point + Vector3.up);
                Gizmos.DrawWireSphere(point + Vector3.up, 0.4f);
                from = point;
            }
        }
    }
}
