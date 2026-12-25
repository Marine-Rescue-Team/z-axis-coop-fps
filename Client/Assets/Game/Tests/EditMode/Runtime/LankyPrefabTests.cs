using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // 키다리 프리팹의 모델(#272): 키 200cm, 발이 원점, 앞(+Z)을 봄, 텍스처, 판정은 그대로, 머리 구가 보이는 머리에 있음.
    public class LankyPrefabTests
    {
        private const string PrefabPath = "Assets/Game/Prefabs/Enemies/Lanky.prefab";

        private GameObject instance;
        private Mesh baked;

        [SetUp]
        public void SetUp()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(prefab, Is.Not.Null, PrefabPath);
            instance = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            baked = new Mesh();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(instance);
            Object.DestroyImmediate(baked);
        }

        [Test]
        public void Model_Is200cmTall_FeetAtOrigin()
        {
            var points = VisiblePoints();

            Assert.That(points.Max(p => p.y), Is.EqualTo(2f).Within(0.02f));
            Assert.That(points.Min(p => p.y), Is.EqualTo(0f).Within(0.02f));
        }

        [Test]
        public void Model_IsVisible()
        {
            Assert.That(Renderer.enabled, Is.True);
            Assert.That(Renderer.gameObject.activeInHierarchy, Is.True);
        }

        [Test]
        public void Model_FacesForward()
        {
            // 발끝은 발목보다 앞(+Z)에 있다. 뼈 이름은 Mixamo 리깅의 것이다.
            var bones = instance.GetComponentsInChildren<Transform>(true);
            var foot = bones.Single(b => b.name.EndsWith("LeftFoot"));
            var toe = bones.Single(b => b.name.EndsWith("LeftToe_End"));

            Assert.That(toe.position.z, Is.GreaterThan(foot.position.z + 0.1f));
        }

        [Test]
        public void HeadHitbox_SitsOnVisibleHead()
        {
            var head = instance.GetComponentInChildren<HeadHitbox>();
            var headBottom = head.WorldCenter.y - head.WorldRadius;
            var visibleHead = VisiblePoints().Where(p => p.y > headBottom).ToArray();
            Assert.That(visibleHead, Is.Not.Empty);
            var inside = visibleHead.Count(p => Vector3.Distance(p, head.WorldCenter) <= head.WorldRadius);

            Assert.That(inside, Is.GreaterThan(visibleHead.Length / 2), "보이는 머리의 절반 넘게 머리 구 안");
        }

        [Test]
        public void Body_KeepsDesignSize_AndModelAddsNoCollider()
        {
            var controller = instance.GetComponent<CharacterController>();
            Assert.That(controller.height, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(controller.radius, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(instance.GetComponentsInChildren<Collider>(true), Is.EqualTo(new Collider[] { controller }));
        }

        [Test]
        public void Material_HasAllTextures()
        {
            var material = Renderer.sharedMaterial;
            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            Assert.That(material.GetTexture("_BaseMap")?.name, Is.EqualTo("Lanky_BaseColor"));
            Assert.That(material.GetTexture("_BumpMap")?.name, Is.EqualTo("Lanky_Normal"));
            Assert.That(material.GetTexture("_MetallicGlossMap")?.name, Is.EqualTo("Lanky_MetallicSmoothness"));
            // 금속·매끄러움은 색이 아니라 값이다.
            var metallic = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(material.GetTexture("_MetallicGlossMap")));
            Assert.That(metallic.sRGBTexture, Is.False);
            Assert.That(material.IsKeywordEnabled("_NORMALMAP"), Is.True);
            Assert.That(material.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), Is.True);
        }

        private SkinnedMeshRenderer Renderer => instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();

        /// <summary>보이는 모델의 정점들, 프리팹 맨 위 오브젝트(발) 기준.</summary>
        private Vector3[] VisiblePoints()
        {
            var renderer = Renderer;
            renderer.BakeMesh(baked, true);
            return baked.vertices.Select(v => renderer.transform.TransformPoint(v)).ToArray();
        }
    }
}
