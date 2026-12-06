using Game.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Core.Tests
{
    public class AttackDefinitionAssetTests
    {
        private const string EmberRiflePath = "Assets/Game/Data/Attacks/EmberRifle.asset";

        [Test]
        public void ToDefinition_CopiesSerializedValues()
        {
            var asset = ScriptableObject.CreateInstance<AttackDefinitionAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("damage").intValue = 40;
                serialized.FindProperty("fireInterval").floatValue = 0.75f;
                serialized.FindProperty("range").floatValue = 3f;
                serialized.FindProperty("magazineSize").intValue = 0;
                serialized.FindProperty("reloadTime").floatValue = 0f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var definition = asset.ToDefinition();

                Assert.AreEqual(40, definition.Damage);
                Assert.AreEqual(0.75f, definition.FireInterval);
                Assert.AreEqual(3f, definition.Range);
                Assert.AreEqual(0, definition.MagazineSize);
                Assert.AreEqual(0f, definition.ReloadTime);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void ToDefinition_DefaultAsset_IsValid()
        {
            var asset = ScriptableObject.CreateInstance<AttackDefinitionAsset>();
            try
            {
                Assert.DoesNotThrow(() => asset.ToDefinition());
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void EmberRifleAsset_HasTemporaryRifleValues()
        {
            var asset = AssetDatabase.LoadAssetAtPath<AttackDefinitionAsset>(EmberRiflePath);
            Assert.IsNotNull(asset, EmberRiflePath);

            var definition = asset.ToDefinition();

            Assert.AreEqual(TestDefinitions.RifleDamage, definition.Damage);
            Assert.AreEqual(TestDefinitions.RifleFireInterval, definition.FireInterval);
            Assert.AreEqual(TestDefinitions.RifleRange, definition.Range);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, definition.MagazineSize);
            Assert.AreEqual(TestDefinitions.RifleReloadTime, definition.ReloadTime);
        }
    }
}
