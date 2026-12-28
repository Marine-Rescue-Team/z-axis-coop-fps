using System.Collections.Generic;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>화면 점 페이드(RendererDitherFade, #246): 런타임 복제 재질로 바꾸고, 정확히 원래대로 돌리는지.</summary>
    public class RendererDitherFadeTests
    {
        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string DitherShader = "Hidden/Game/LitDitherFade";

        private FeedbackTestObjects objects;
        private readonly List<Material> materials = new List<Material>();

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
            foreach (var material in materials)
            {
                if (material != null)
                {
                    Object.DestroyImmediate(material);
                }
            }

            materials.Clear();
        }

        [Test]
        public void DitherFade_SwapsToRuntimeCopies_AndRestoresExactly()
        {
            var original = NewLit(Color.green);
            var before = original.GetColor("_BaseColor");
            var renderer = NewRenderer("Body", original);
            var fade = new RendererDitherFade(Shader.Find(DitherShader));
            fade.Add(renderer);

            fade.SetFade(0.5f);
            var faded = renderer.sharedMaterial;
            Assert.AreNotSame(original, faded);
            Assert.AreEqual(DitherShader, faded.shader.name);
            Assert.AreEqual(0.5f, faded.GetFloat("_DitherFade"), 1e-5f);
            Assert.AreEqual(before, faded.GetColor("_BaseColor"), "copies the material's values");
            Assert.IsFalse(renderer.forceRenderingOff);

            fade.SetFade(0f);
            Assert.IsTrue(renderer.forceRenderingOff, "fully faded is not drawn at all");

            fade.SetFade(0.25f);
            Assert.AreSame(faded, renderer.sharedMaterial, "the copy is made once and reused");
            Assert.AreEqual(1, fade.DitherMaterialCount);

            fade.SetFade(1f);
            Assert.AreSame(original, renderer.sharedMaterial);
            Assert.IsFalse(renderer.forceRenderingOff);
            Assert.IsFalse(renderer.HasPropertyBlock());
            Assert.AreEqual(LitShader, original.shader.name, "the shared material is untouched");
            Assert.AreEqual(before, original.GetColor("_BaseColor"));
            Assert.IsFalse(original.HasProperty("_DitherFade") && original.GetFloat("_DitherFade") != 0f);

            fade.SetFade(0.5f);
            fade.Dispose();
            Assert.AreSame(original, renderer.sharedMaterial, "dispose restores first");
            Assert.IsTrue(faded == null, "dispose destroys the copies");
        }

        [Test]
        public void DitherFade_SharesOneCopyPerMaterial_AndKeepsOtherHiding()
        {
            var shared = NewLit(Color.red);
            var a = NewRenderer("A", shared);
            var b = NewRenderer("B", shared);
            var hiddenElsewhere = NewRenderer("Hidden", shared);
            hiddenElsewhere.forceRenderingOff = true;
            var fade = new RendererDitherFade(Shader.Find(DitherShader));
            fade.Add(a);
            fade.Add(b);
            fade.Add(b);
            fade.Add(hiddenElsewhere);
            Assert.AreEqual(3, fade.Count);

            fade.SetFade(0.5f);
            Assert.AreSame(a.sharedMaterial, b.sharedMaterial);
            Assert.AreEqual(1, fade.DitherMaterialCount);
            fade.SetFade(0f);
            fade.SetFade(1f);
            Assert.IsTrue(hiddenElsewhere.forceRenderingOff, "something else hid it; restore leaves it hidden");
            Assert.IsFalse(a.forceRenderingOff);
            fade.Dispose();
        }

        [Test]
        public void DitherFade_NonLitRenderer_IsShownOrHiddenAtHalf()
        {
            var unlit = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            materials.Add(unlit);
            var renderer = NewRenderer("Effect", unlit);
            var fade = new RendererDitherFade(Shader.Find(DitherShader));
            fade.Add(renderer);

            fade.SetFade(0.6f);
            Assert.AreSame(unlit, renderer.sharedMaterial);
            Assert.IsFalse(renderer.forceRenderingOff);
            fade.SetFade(0.4f);
            Assert.IsTrue(renderer.forceRenderingOff);
            Assert.AreEqual(0, fade.DitherMaterialCount);
            fade.Restore();
            Assert.IsFalse(renderer.forceRenderingOff);
            fade.Dispose();
        }

        // ---- 도우미 ----

        private Material NewLit(Color color)
        {
            var material = new Material(Shader.Find(LitShader));
            material.SetColor("_BaseColor", color);
            material.EnableKeyword("_NORMALMAP");
            materials.Add(material);
            return material;
        }

        private MeshRenderer NewRenderer(string name, Material material, Transform parent = null, int layer = 0)
        {
            var go = objects.NewGameObject(name);
            go.layer = layer;
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }
    }
}
