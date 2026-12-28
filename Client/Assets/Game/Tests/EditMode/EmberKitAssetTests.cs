using Game.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Core.Tests
{
    public class EmberKitAssetTests
    {
        private const string EmberKitPath = "Assets/Game/Data/Heroes/EmberKit.asset";

        [Test]
        public void ToDefinition_CopiesSerializedValues()
        {
            var asset = ScriptableObject.CreateInstance<EmberKitAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("ultimateMax").intValue = 5000;
                serialized.FindProperty("sharedGap").floatValue = 0.25f;
                serialized.FindProperty("chargeCooldown").floatValue = 5f;
                serialized.FindProperty("chargeDuration").floatValue = 0.3f;
                serialized.FindProperty("chargeSpeed").floatValue = 12f;
                serialized.FindProperty("chargeHitRadius").floatValue = 2f;
                serialized.FindProperty("pushDistance").floatValue = 3f;
                serialized.FindProperty("pushDuration").floatValue = 0.5f;
                serialized.FindProperty("chargeDamage").intValue = 20;
                serialized.FindProperty("chargeWallStopAngle").floatValue = 30f;
                serialized.FindProperty("pushMaxAngle").floatValue = 60f;
                serialized.FindProperty("pushBlockedDamage").intValue = 7;
                serialized.FindProperty("pushBlockedStunDuration").floatValue = 1.5f;
                serialized.FindProperty("pushHeight").floatValue = 0.8f;
                serialized.FindProperty("pushMinScale").floatValue = 0.4f;
                serialized.FindProperty("carrySideFactor").floatValue = 0.6f;
                serialized.FindProperty("carrySmoothTime").floatValue = 0.2f;
                serialized.FindProperty("chargeCrateHitPause").floatValue = 0.05f;
                serialized.FindProperty("frenzyCooldown").floatValue = 1f;
                serialized.FindProperty("frenzyDuration").floatValue = 7f;
                serialized.FindProperty("frenzyDamageMultiplier").floatValue = 1.1f;
                serialized.FindProperty("frenzyFireRateMultiplier").floatValue = 1.2f;
                serialized.FindProperty("frenzyChargesGauge").boolValue = true;
                serialized.FindProperty("hornCallCooldown").floatValue = 12f;
                serialized.FindProperty("hornCallDuration").floatValue = 4f;
                serialized.FindProperty("hornCallMoveSpeedMultiplier").floatValue = 1.4f;
                serialized.FindProperty("hornCallReloadSpeedMultiplier").floatValue = 1.6f;
                serialized.FindProperty("hornCallRadius").floatValue = 9f;
                serialized.FindProperty("hornCallWindUp").floatValue = 0.5f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var definition = asset.ToDefinition();

                Assert.AreEqual(5000, definition.UltimateMax);
                Assert.AreEqual(0.25f, definition.SharedGap);
                Assert.AreEqual(5f, definition.Charge.Cooldown);
                Assert.AreEqual(0.3f, definition.Charge.Duration);
                Assert.AreEqual(12f, definition.ChargeSpeed);
                Assert.AreEqual(2f, definition.ChargeHitRadius);
                Assert.AreEqual(3f, definition.PushDistance);
                Assert.AreEqual(0.5f, definition.PushDuration);
                Assert.AreEqual(20, definition.ChargeDamage);
                Assert.AreEqual(30f, definition.ChargeWallStopAngle);
                Assert.AreEqual(60f, definition.PushMaxAngle);
                Assert.AreEqual(7, definition.PushBlockedDamage);
                Assert.AreEqual(1.5f, definition.PushBlockedStunDuration);
                Assert.AreEqual(0.8f, definition.PushHeight);
                Assert.AreEqual(0.4f, definition.PushMinScale);
                Assert.AreEqual(0.6f, definition.CarrySideFactor);
                Assert.AreEqual(0.2f, definition.CarrySmoothTime);
                Assert.AreEqual(0.05f, definition.ChargeCrateHitPause);
                Assert.AreEqual(1f, definition.Frenzy.Cooldown);
                Assert.AreEqual(7f, definition.Frenzy.Duration);
                Assert.AreEqual(1.1f, definition.FrenzyDamageMultiplier);
                Assert.AreEqual(1.2f, definition.FrenzyFireRateMultiplier);
                Assert.IsTrue(definition.FrenzyChargesGauge);
                Assert.AreEqual(12f, definition.HornCall.Cooldown);
                Assert.AreEqual(4f, definition.HornCall.Duration);
                Assert.AreEqual(1.4f, definition.HornCallMoveSpeedMultiplier);
                Assert.AreEqual(1.6f, definition.HornCallReloadSpeedMultiplier);
                Assert.AreEqual(9f, definition.HornCallRadius);
                Assert.AreEqual(0.5f, definition.HornCallWindUp);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void ToDefinition_DefaultAsset_IsValid()
        {
            var asset = ScriptableObject.CreateInstance<EmberKitAsset>();
            try
            {
                Assert.DoesNotThrow(() => asset.ToDefinition());
                Assert.AreEqual(TestDefinitions.EmberUltimateMax, asset.ToDefinition().UltimateMax);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void EmberKitAsset_HasTemporaryValues()
        {
            var asset = AssetDatabase.LoadAssetAtPath<EmberKitAsset>(EmberKitPath);
            Assert.IsNotNull(asset, EmberKitPath);

            var definition = asset.ToDefinition();

            Assert.AreEqual(TestDefinitions.EmberUltimateMax, definition.UltimateMax);
            Assert.AreEqual(TestDefinitions.EmberSharedGap, definition.SharedGap);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, definition.Charge.Cooldown);
            Assert.AreEqual(TestDefinitions.ChargeDuration, definition.Charge.Duration);
            Assert.AreEqual(TestDefinitions.ChargeSpeed, definition.ChargeSpeed);
            Assert.AreEqual(TestDefinitions.ChargeHitRadius, definition.ChargeHitRadius);
            Assert.AreEqual(TestDefinitions.PushDistance, definition.PushDistance);
            Assert.AreEqual(TestDefinitions.PushDuration, definition.PushDuration);
            Assert.AreEqual(TestDefinitions.PushMaxAngle, definition.PushMaxAngle);
            Assert.AreEqual(TestDefinitions.PushBlockedDamage, definition.PushBlockedDamage);
            Assert.AreEqual(TestDefinitions.PushBlockedStunDuration, definition.PushBlockedStunDuration);
            Assert.AreEqual(TestDefinitions.PushHeight, definition.PushHeight, "임시 값(#159)");
            Assert.AreEqual(TestDefinitions.PushMinScale, definition.PushMinScale, "임시 값(#159)");
            Assert.AreEqual(0.8f, definition.CarrySideFactor, "임시 값(#127)");
            Assert.AreEqual(0.1f, definition.CarrySmoothTime, "임시 값(#127)");
            Assert.AreEqual(TestDefinitions.ChargeCrateHitPause, definition.ChargeCrateHitPause, "임시 값(#127)");
            Assert.AreEqual(TestDefinitions.ChargeDamage, definition.ChargeDamage);
            Assert.AreEqual(TestDefinitions.FrenzyCooldown, definition.Frenzy.Cooldown);
            Assert.AreEqual(TestDefinitions.FrenzyDuration, definition.Frenzy.Duration);
            Assert.AreEqual(TestDefinitions.FrenzyDamageMultiplier, definition.FrenzyDamageMultiplier);
            Assert.AreEqual(TestDefinitions.FrenzyFireRateMultiplier, definition.FrenzyFireRateMultiplier);
            Assert.IsFalse(definition.FrenzyChargesGauge);
            Assert.AreEqual(TestDefinitions.HornCallCooldown, definition.HornCall.Cooldown);
            Assert.AreEqual(TestDefinitions.HornCallDuration, definition.HornCall.Duration);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, definition.HornCallMoveSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.HornCallReloadSpeedMultiplier, definition.HornCallReloadSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.HornCallRadius, definition.HornCallRadius);
            Assert.AreEqual(TestDefinitions.HornCallWindUp, definition.HornCallWindUp, "임시 값(#219)");
            Assert.AreEqual(TestDefinitions.ChargeWallStopAngle, definition.ChargeWallStopAngle);
        }
    }
}
