using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // 장난감 병정(보스 1) 프리팹의 모델(#313): 키 3m, 발이 원점, 앞(+Z)을 봄, 텍스처, 판정은 그대로, 머리 구가 보이는 머리(모자)에 있음.
    public class ToySoldierPrefabTests
    {
        private const string PrefabPath = "Assets/Game/Prefabs/Enemies/ToySoldier.prefab";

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
        public void Model_Is3mTall_FeetAtOrigin()
        {
            var points = VisiblePoints();

            Assert.That(points.Max(p => p.y), Is.EqualTo(3f).Within(0.02f));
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
            // 발끝은 발목보다 앞(+Z)에 있다.
            var bones = instance.GetComponentsInChildren<Transform>(true);
            var foot = bones.Single(b => b.name.EndsWith("LeftFoot"));
            var toe = bones.Single(b => b.name.EndsWith("LeftToeBase"));

            Assert.That(toe.position.z, Is.GreaterThan(foot.position.z + 0.1f));
        }

        [Test]
        public void HeadHitbox_SitsOnVisibleHead()
        {
            // 머리 구는 높은 모자를 감싼다. 모자는 구의 높이에서 머리 구보다 크게 삐져나오지 않는다.
            var head = instance.GetComponentInChildren<HeadHitbox>();
            var hat = VisiblePoints().Where(p => Mathf.Abs(p.y - head.WorldCenter.y) < head.WorldRadius).ToArray();
            Assert.That(hat, Is.Not.Empty);

            Assert.That(hat.Min(p => p.x), Is.EqualTo(-head.WorldRadius).Within(0.05f));
            Assert.That(hat.Max(p => p.x), Is.EqualTo(head.WorldRadius).Within(0.05f));
            // 앞뒤로도 구의 중심이 모자 가운데 근처다.
            Assert.That((hat.Min(p => p.z) + hat.Max(p => p.z)) * 0.5f, Is.EqualTo(head.WorldCenter.z).Within(0.1f));
        }

        [Test]
        public void Body_KeepsDesignSize_AndModelAddsNoCollider()
        {
            var controller = instance.GetComponent<CharacterController>();
            Assert.That(controller.height, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(controller.radius, Is.EqualTo(0.8f).Within(1e-4f));
            Assert.That(instance.GetComponentsInChildren<Collider>(true), Is.EqualTo(new Collider[] { controller }));
        }

        [Test]
        public void Material_HasAllTextures()
        {
            var material = Renderer.sharedMaterial;
            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            Assert.That(material.GetTexture("_BaseMap")?.name, Is.EqualTo("ToySoldier_BaseColor"));
            Assert.That(material.GetTexture("_BumpMap")?.name, Is.EqualTo("ToySoldier_Normal"));
            Assert.That(material.GetTexture("_MetallicGlossMap")?.name, Is.EqualTo("ToySoldier_MetallicSmoothness"));
            var normal = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(material.GetTexture("_BumpMap")));
            Assert.That(normal.textureType, Is.EqualTo(TextureImporterType.NormalMap));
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
