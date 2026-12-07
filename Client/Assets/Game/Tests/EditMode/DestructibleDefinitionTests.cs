using System;
using Game.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Core.Tests
{
    /// <summary>파괴 가능한 물체의 종류 수치(#97): DestructibleDefinition과 그 에셋.</summary>
    public class DestructibleDefinitionTests
    {
        private const string WoodenCratePath = "Assets/Game/Data/Crates/WoodenCrate.asset";
        private const string GiftCratePath = "Assets/Game/Data/Crates/GiftCrate.asset";

        [Test]
        public void Constructor_KeepsValues_CreateDestructibleIsFullHealth()
        {
            var definition = new DestructibleDefinition(80, 2.5f);

            Assert.AreEqual(80, definition.MaxHealth);
            Assert.AreEqual(2.5f, definition.RespawnDelay);

            var first = definition.CreateDestructible();
            var second = definition.CreateDestructible();
            Assert.AreNotSame(first, second);
            Assert.AreEqual(80, first.MaxHealth);
            Assert.AreEqual(80, first.CurrentHealth);
            Assert.IsFalse(first.IsBroken);
        }

        [Test]
        public void Constructor_ZeroRespawnDelay_IsAllowed()
        {
            Assert.DoesNotThrow(() => new DestructibleDefinition(1, 0f));
        }

        [Test]
        public void Constructor_InvalidValues_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DestructibleDefinition(0, 5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DestructibleDefinition(-1, 5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DestructibleDefinition(10, -0.1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DestructibleDefinition(10, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DestructibleDefinition(10, float.PositiveInfinity));
        }

        [Test]
        public void Asset_ToDefinition_CopiesSerializedValues()
        {
            var asset = ScriptableObject.CreateInstance<DestructibleDefinitionAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("maxHealth").intValue = 33;
                serialized.FindProperty("respawnDelay").floatValue = 1.5f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var definition = asset.ToDefinition();

                Assert.AreEqual(33, definition.MaxHealth);
                Assert.AreEqual(1.5f, definition.RespawnDelay);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void Asset_Default_IsValid()
        {
            var asset = ScriptableObject.CreateInstance<DestructibleDefinitionAsset>();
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
        public void CrateAssets_HaveTemporaryValues_GiftBreaksEasier()
        {
            var wooden = AssetDatabase.LoadAssetAtPath<DestructibleDefinitionAsset>(WoodenCratePath);
            var gift = AssetDatabase.LoadAssetAtPath<DestructibleDefinitionAsset>(GiftCratePath);
            Assert.IsNotNull(wooden, WoodenCratePath);
            Assert.IsNotNull(gift, GiftCratePath);

            var woodenDefinition = wooden.ToDefinition();
            var giftDefinition = gift.ToDefinition();

            // 임시 값(#97): 나무상자 100, 선물 상자 50. 재생성 5초는 기획서 v0.9.1.
            Assert.AreEqual(100, woodenDefinition.MaxHealth);
            Assert.AreEqual(50, giftDefinition.MaxHealth);
            Assert.Less(giftDefinition.MaxHealth, woodenDefinition.MaxHealth);
            Assert.AreEqual(5f, woodenDefinition.RespawnDelay);
            Assert.AreEqual(5f, giftDefinition.RespawnDelay);
        }
    }
}
