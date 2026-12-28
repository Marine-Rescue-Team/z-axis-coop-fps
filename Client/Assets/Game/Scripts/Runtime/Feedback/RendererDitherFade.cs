using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 렌더러 묶음을 화면 점(디더)으로 서서히 보이게 하거나 감춘다(#246). 돌진 중 3인칭 보기의 줌아웃이 내 몸과 1인칭 팔·무기에 쓴다.
    /// <list type="bullet">
    /// <item>SetFade(1): 원래 상태 그대로(원래 재질, 감추지 않음).</item>
    /// <item>0 &lt; fade &lt; 1: URP Lit 재질은 같은 값을 복사한 디더 재질(Hidden/Game/LitDitherFade)로 바꿔 fade 비율만 그린다(그림자·깊이도 같다).
    /// URP Lit이 아닌 재질(파티클 등)을 쓰는 렌더러는 디더로 바꿀 수 없어 fade가 0.5 이상이면 그대로, 미만이면 감춘다.</item>
    /// <item>SetFade(0): 감춘다(Renderer.forceRenderingOff).</item>
    /// </list>
    /// 디더 재질은 원래 재질마다 처음 한 번 런타임에 만들어 이 묶음이 끝까지 쓴다(에셋·공유 재질은 바꾸지 않고, 저장되지 않는다).
    /// 재질 배열도 렌더러마다 미리 만들어 두어, 넘어가는 동안 프레임마다 새로 할당하지 않는다(값만 바꾼다).
    /// Restore는 모든 렌더러를 원래 재질과 원래 forceRenderingOff로 돌린다. Dispose는 Restore한 뒤 디더 재질을 지운다.
    /// </summary>
    public sealed class RendererDitherFade : IDisposable
    {
        private static readonly int DitherFadeId = Shader.PropertyToID("_DitherFade");

        private readonly Shader ditherShader;
        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<Material, Material> faded = new Dictionary<Material, Material>();
        private readonly List<Material> fadedList = new List<Material>();

        public RendererDitherFade(Shader ditherShader)
        {
            this.ditherShader = ditherShader;
        }

        /// <summary>지금 값. 1이면 원래 상태다.</summary>
        public float Fade { get; private set; } = 1f;

        /// <summary>렌더러 수.</summary>
        public int Count => entries.Count;

        /// <summary>디더 재질 수(원래 재질 종류 수). 확인용.</summary>
        public int DitherMaterialCount => fadedList.Count;

        /// <summary>렌더러를 더한다. 이미 있으면 무시한다. 원래 상태(fade 1)일 때 더해야 한다.</summary>
        public void Add(Renderer renderer)
        {
            if (renderer == null)
            {
                return;
            }

            foreach (var entry in entries)
            {
                if (entry.Renderer == renderer)
                {
                    return;
                }
            }

            var originals = renderer.sharedMaterials;
            var replaced = new Material[originals.Length];
            var ditherable = originals.Length > 0;
            for (var i = 0; i < originals.Length; i++)
            {
                replaced[i] = DitherOf(originals[i]);
                if (replaced[i] == null)
                {
                    ditherable = false;
                }
            }

            entries.Add(new Entry
            {
                Renderer = renderer,
                Originals = originals,
                Faded = ditherable ? replaced : null,
            });
        }

        /// <summary>보이는 비율을 정한다(0~1).</summary>
        public void SetFade(float fade)
        {
            fade = Mathf.Clamp01(float.IsNaN(fade) ? 1f : fade);
            Fade = fade;
            if (fade >= 1f)
            {
                Restore();
                return;
            }

            foreach (var material in fadedList)
            {
                material.SetFloat(DitherFadeId, fade);
            }

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.Renderer == null)
                {
                    continue;
                }

                var hide = fade <= 0f || (entry.Faded == null && fade < 0.5f);
                SetHidden(ref entry, hide);
                var useFaded = !hide && entry.Faded != null;
                if (useFaded != entry.UsingFaded)
                {
                    entry.Renderer.sharedMaterials = useFaded ? entry.Faded : entry.Originals;
                    entry.UsingFaded = useFaded;
                }

                entries[i] = entry;
            }
        }

        /// <summary>모든 렌더러를 원래 재질과 원래 forceRenderingOff로 돌린다.</summary>
        public void Restore()
        {
            Fade = 1f;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.Renderer != null)
                {
                    if (entry.UsingFaded)
                    {
                        entry.Renderer.sharedMaterials = entry.Originals;
                    }

                    SetHidden(ref entry, false);
                }

                entry.UsingFaded = false;
                entries[i] = entry;
            }
        }

        /// <summary>Restore한 뒤 만든 디더 재질을 지우고 렌더러 목록을 비운다.</summary>
        public void Dispose()
        {
            Restore();
            foreach (var material in fadedList)
            {
                if (material != null)
                {
                    if (Application.isPlaying)
                    {
                        UnityEngine.Object.Destroy(material);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(material);
                    }
                }
            }

            fadedList.Clear();
            faded.Clear();
            entries.Clear();
        }

        // 이 묶음이 감췄을 때만 되돌린다(다른 곳이 감춘 것은 건드리지 않는다).
        private static void SetHidden(ref Entry entry, bool hide)
        {
            if (hide == entry.Hidden)
            {
                return;
            }

            if (hide)
            {
                if (entry.Renderer.forceRenderingOff)
                {
                    return;
                }

                entry.Renderer.forceRenderingOff = true;
                entry.Hidden = true;
                return;
            }

            entry.Renderer.forceRenderingOff = false;
            entry.Hidden = false;
        }

        // URP Lit 재질이면 그 값을 복사한 디더 재질, 아니면 null.
        private Material DitherOf(Material original)
        {
            if (original == null || ditherShader == null || original.shader == null
                || original.shader.name != "Universal Render Pipeline/Lit")
            {
                return null;
            }

            if (faded.TryGetValue(original, out var material))
            {
                return material;
            }

            material = new Material(ditherShader)
            {
                name = original.name + " (DitherFade)",
                hideFlags = HideFlags.DontSave,
            };
            material.CopyPropertiesFromMaterial(original);
            material.shaderKeywords = original.shaderKeywords;
            material.renderQueue = original.renderQueue;
            material.SetFloat(DitherFadeId, 1f);
            faded.Add(original, material);
            fadedList.Add(material);
            return material;
        }

        private struct Entry
        {
            public Renderer Renderer;
            public Material[] Originals;
            public Material[] Faded;
            public bool UsingFaded;
            public bool Hidden;
        }
    }
}
