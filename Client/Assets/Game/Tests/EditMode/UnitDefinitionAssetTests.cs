using Game.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Core.Tests
{
    public class UnitDefinitionAssetTests
    {
        [Test]
        public void ToDefinition_CopiesSerializedValues()
        {
            var asset = ScriptableObject.CreateInstance<UnitDefinitionAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("maxHealth").intValue = 250;
                serialized.FindProperty("removeOnDowned").boolValue = true;
                serialized.FindProperty("autoRevive").boolValue = true;
                serialized.FindProperty("autoReviveDelay").floatValue = 7.5f;
                serialized.FindProperty("revivePoint").enumValueIndex = (int)RevivePointRule.TeamRevivePoint;
                serialized.FindProperty("reviveHealthRatio").floatValue = 0.4f;
                serialized.FindProperty("maxSpeed").floatValue = 3.5f;
                serialized.FindProperty("acceleration").floatValue = 20f;
                serialized.FindProperty("friction").floatValue = 15f;
                serialized.FindProperty("airControl").floatValue = 0.5f;
                serialized.FindProperty("gravity").floatValue = 9.8f;
                serialized.FindProperty("jumpSpeed").floatValue = 4f;
                serialized.FindProperty("maxFallSpeed").floatValue = 25f;
                serialized.FindProperty("reviveInvincibleDuration").floatValue = 3f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var definition = asset.ToDefinition();

                Assert.AreEqual(250, definition.MaxHealth);
                Assert.IsTrue(definition.RemoveOnDowned);
                Assert.IsTrue(definition.AutoRevive);
                Assert.AreEqual(7.5f, definition.AutoReviveDelay);
                Assert.AreEqual(RevivePointRule.TeamRevivePoint, definition.RevivePoint);
                Assert.AreEqual(0.4f, definition.ReviveHealthRatio);
                Assert.AreEqual(3.5f, definition.Movement.MaxSpeed);
                Assert.AreEqual(20f, definition.Movement.Acceleration);
                Assert.AreEqual(15f, definition.Movement.Friction);
                Assert.AreEqual(0.5f, definition.Movement.AirControl);
                Assert.AreEqual(9.8f, definition.Movement.Gravity);
                Assert.AreEqual(4f, definition.Movement.JumpSpeed);
                Assert.AreEqual(25f, definition.Movement.MaxFallSpeed);
                Assert.AreEqual(3f, definition.ReviveInvincibleDuration);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void ToDefinition_DefaultAsset_IsValid()
        {
            var asset = ScriptableObject.CreateInstance<UnitDefinitionAsset>();
            try
            {
                var definition = asset.ToDefinition();

                Assert.AreEqual(100, definition.MaxHealth);
                Assert.IsFalse(definition.RemoveOnDowned);
                Assert.IsFalse(definition.AutoRevive);
                Assert.AreEqual(RevivePointRule.DownedPosition, definition.RevivePoint);
                Assert.AreEqual(100, definition.ReviveHealth);
                Assert.AreEqual(5.5f, definition.Movement.MaxSpeed);
                Assert.AreEqual(50f, definition.Movement.Acceleration);
                Assert.AreEqual(40f, definition.Movement.Friction);
                Assert.AreEqual(0.3f, definition.Movement.AirControl);
                Assert.AreEqual(20f, definition.Movement.Gravity);
                Assert.AreEqual(7f, definition.Movement.JumpSpeed);
                Assert.AreEqual(30f, definition.Movement.MaxFallSpeed);
                Assert.AreEqual(0f, definition.ReviveInvincibleDuration);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }
    }
}
