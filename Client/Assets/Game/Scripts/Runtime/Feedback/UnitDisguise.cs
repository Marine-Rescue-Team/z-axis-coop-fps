using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 살아 있는 모든 유닛(적과 아군)을 이 화면에서만 같은 모양으로 보인다(#355 별 장식). 내 캐릭터는 그대로 둔다.
    /// 몸과 그 자식(머리 위 체력바 포함)을 그리지 않고 같은 크기의 모양을 그 자리에 둔다. 콜라이더와 규칙은 건드리지 않는다.
    /// 공격 예고(DisguiseExempt)는 그대로 보인다.
    /// 켜 있는 동안 새로 나온 유닛도 같은 프레임에 가린다. 쓰러지거나 사라진 유닛은 되돌린다(풀에 돌아간 적이 안 보인 채로 다시 나오지 않게).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(20000)]
    public sealed class UnitDisguise : MonoBehaviour
    {
        // 모양을 띄우는 높이, 발에서 m. 보스와 적과 아군이 모두 같다.
        private const float Height = 1.1f;

        private readonly Dictionary<UnitLink, GameObject> shapes = new Dictionary<UnitLink, GameObject>();
        private readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
        private readonly List<Renderer> renderers = new List<Renderer>();
        private readonly List<UnitLink> finished = new List<UnitLink>();
        private GameObject prefab;

        internal int Count => shapes.Count;

        public void Show(GameObject shapePrefab)
        {
            prefab = shapePrefab;
        }

        public void Hide()
        {
            prefab = null;
            foreach (var shape in shapes.Values)
            {
                Remove(shape);
            }

            shapes.Clear();
            foreach (var renderer in hidden)
            {
                if (renderer != null)
                {
                    renderer.forceRenderingOff = false;
                }
            }

            hidden.Clear();
        }

        private void OnDisable()
        {
            Hide();
        }

        private void LateUpdate()
        {
            Refresh();
        }

        internal void Refresh()
        {
            if (prefab == null)
            {
                return;
            }

            finished.Clear();
            foreach (var link in shapes.Keys)
            {
                if (!IsDisguised(link))
                {
                    finished.Add(link);
                }
            }

            foreach (var link in finished)
            {
                Remove(shapes[link]);
                shapes.Remove(link);
                Restore(link);
            }

            foreach (var link in UnitLink.Linked)
            {
                if (!IsDisguised(link))
                {
                    continue;
                }

                if (!shapes.TryGetValue(link, out var shape) || shape == null)
                {
                    shape = Instantiate(prefab);
                    shapes[link] = shape;
                }

                shape.transform.position = link.transform.position + Vector3.up * Height;

                // 표시는 나중에 붙거나(체력바) 다른 곳이 다시 켤 수 있어 매 프레임 본다.
                link.GetComponentsInChildren(true, renderers);
                foreach (var renderer in renderers)
                {
                    if (!renderer.forceRenderingOff && renderer.GetComponentInParent<DisguiseExempt>(true) == null)
                    {
                        renderer.forceRenderingOff = true;
                        hidden.Add(renderer);
                    }
                }
            }
        }

        private static bool IsDisguised(UnitLink link)
        {
            return link != null && link.isActiveAndEnabled && link.Unit != null && !link.Unit.IsRemoved
                   && link.Unit.State == UnitLifeState.Alive
                   && !(link.TryGetComponent<PlayerLocality>(out var locality) && locality.IsLocalPlayer);
        }

        private void Restore(UnitLink link)
        {
            if (link == null)
            {
                return;
            }

            link.GetComponentsInChildren(true, renderers);
            foreach (var renderer in renderers)
            {
                if (hidden.Remove(renderer))
                {
                    renderer.forceRenderingOff = false;
                }
            }
        }

        private static void Remove(GameObject shape)
        {
            if (shape == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(shape);
            }
            else
            {
                DestroyImmediate(shape);
            }
        }
    }
}
