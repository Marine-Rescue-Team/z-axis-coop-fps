using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>상자 프리팹(#97). 체력이 다르고, 맞히고 부술 수 있게 짜여 있는지.</summary>
    public class CratePrefabTests
    {
        private const string WoodenCratePath = "Assets/Game/Prefabs/Crates/WoodenCrate.prefab";
        private const string GiftCratePath = "Assets/Game/Prefabs/Crates/GiftCrate.prefab";
        private const string GiftCrateLongPath = "Assets/Game/Prefabs/Crates/GiftCrateLong.prefab";

        [TestCase(WoodenCratePath, 100)]
        [TestCase(GiftCratePath, 50)]
        [TestCase(GiftCrateLongPath, 50)]
        public void CratePrefab_IsDestructibleWithFeedback_AndKindHealth(string path, int expectedHealth)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);

            var instance = Object.Instantiate(prefab);
            try
            {
                var link = instance.GetComponent<DestructibleLink>();
                Assert.That(link, Is.Not.Null);
                var feedback = instance.GetComponent<DestructibleFeedback>();
                Assert.That(feedback, Is.Not.Null);
                var serializedFeedback = new SerializedObject(feedback);
                Assert.That(serializedFeedback.FindProperty("damagedPrefab").objectReferenceValue, Is.Not.Null);
                Assert.That(serializedFeedback.FindProperty("brokenPrefab").objectReferenceValue, Is.Not.Null);
                Assert.That(new SerializedObject(link).FindProperty("definition").objectReferenceValue, Is.Not.Null);

                var collider = instance.GetComponentInChildren<Collider>();
                Assert.That(collider, Is.Not.Null);
                Assert.That(collider.isTrigger, Is.False);
                var renderer = instance.GetComponentInChildren<Renderer>();
                Assert.That(renderer, Is.Not.Null);

                link.ResetNew();

                Assert.That(link.Destructible.MaxHealth, Is.EqualTo(expectedHealth));
                Assert.That(UnitLink.TryGetDamageable(collider, out var damageable), Is.True);
                Assert.That(damageable, Is.SameAs(link.Destructible));

                link.Destructible.Break();
                Assert.That(collider.enabled || renderer.enabled, Is.False);
                Assert.That(link.RespawnRemaining, Is.EqualTo(5f));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
