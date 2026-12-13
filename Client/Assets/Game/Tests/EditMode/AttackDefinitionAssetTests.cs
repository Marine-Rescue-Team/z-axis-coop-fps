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
        public void ToDefinition_CopiesSpreadHeadAndFalloff()
        {
            var asset = ScriptableObject.CreateInstance<AttackDefinitionAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("spreadPerShot").floatValue = 0.2f;
                serialized.FindProperty("maxSpread").floatValue = 2f;
                serialized.FindProperty("spreadRecoveryDelay").floatValue = 0.5f;
                serialized.FindProperty("spreadRecoveryRate").floatValue = 4f;
                serialized.FindProperty("headshotMultiplier").floatValue = 2f;
                serialized.FindProperty("useDistanceFalloff").boolValue = true;
                serialized.FindProperty("falloffStartDistance").floatValue = 10f;
                serialized.FindProperty("falloffEndDistance").floatValue = 20f;
                serialized.FindProperty("falloffMinMultiplier").floatValue = 0.25f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var definition = asset.ToDefinition();

                Assert.AreEqual(0.2f, definition.Spread.PerShot);
                Assert.AreEqual(2f, definition.Spread.Max);
                Assert.AreEqual(0.5f, definition.Spread.RecoveryDelay);
                Assert.AreEqual(4f, definition.Spread.RecoveryRate);
                Assert.AreEqual(2f, definition.HeadshotMultiplier);
                Assert.AreEqual(10f, definition.Falloff.StartDistance);
                Assert.AreEqual(20f, definition.Falloff.EndDistance);
                Assert.AreEqual(0.25f, definition.Falloff.MinMultiplier);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [TestCase(0f, 1.5f)]
        [TestCase(0.15f, 0f)]
        public void ToDefinition_ZeroPerShotOrMaxSpread_MeansNoSpread(float perShot, float max)
        {
            var asset = ScriptableObject.CreateInstance<AttackDefinitionAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("spreadPerShot").floatValue = perShot;
                serialized.FindProperty("maxSpread").floatValue = max;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.IsNull(asset.ToDefinition().Spread);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void ToDefinition_DefaultAsset_NoSpreadNoFalloff_HeadOneAndHalf()
        {
            // 스프레드·거리 감소가 생기기 전의 에셋은 없던 필드에 기본값을 받으므로, 기본이 꺼짐이어야 동작이 그대로다.
            var asset = ScriptableObject.CreateInstance<AttackDefinitionAsset>();
            try
            {
                var definition = asset.ToDefinition();

                Assert.IsNull(definition.Spread);
                Assert.IsNull(definition.Falloff);
                Assert.AreEqual(1.5f, definition.HeadshotMultiplier);
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void ToDefinition_FalloffEndNotAfterStart_Throws()
        {
            var asset = ScriptableObject.CreateInstance<AttackDefinitionAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("useDistanceFalloff").boolValue = true;
                serialized.FindProperty("falloffStartDistance").floatValue = 60f;
                serialized.FindProperty("falloffEndDistance").floatValue = 30f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.Throws<System.ArgumentOutOfRangeException>(() => asset.ToDefinition());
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

        // 적 종류 에셋이 실제로 가리키는 공격 수치를 본다. 에셋은 개발 씬 빌더(EnemyWaveSceneBuilder)가 만든다.
        // 기획서: 배불뚝이는 거점에 2초마다 15, 키다리 투척 피해는 15.
        [TestCase("Assets/Game/Data/Enemies/PotbellyType.asset", 15, 2f)]
        [TestCase("Assets/Game/Data/Enemies/LankyType.asset", 15, 2.5f)]
        public void EnemyTypeAsset_AttackHasDesignDamage(string path, int damage, float fireInterval)
        {
            var type = AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>(path);
            Assert.IsNotNull(type, path);
            Assert.IsNotNull(type.Attack, path);

            var definition = type.Attack.ToDefinition();

            Assert.AreEqual(damage, definition.Damage);
            Assert.AreEqual(fireInterval, definition.FireInterval);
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
            Assert.AreEqual(TestDefinitions.RifleSpreadPerShot, definition.Spread.PerShot);
            Assert.AreEqual(TestDefinitions.RifleMaxSpread, definition.Spread.Max);
            Assert.AreEqual(TestDefinitions.RifleSpreadRecoveryDelay, definition.Spread.RecoveryDelay);
            Assert.AreEqual(TestDefinitions.RifleSpreadRecoveryRate, definition.Spread.RecoveryRate);
            Assert.AreEqual(TestDefinitions.RifleHeadshotMultiplier, definition.HeadshotMultiplier);
            Assert.AreEqual(TestDefinitions.RifleFalloffStart, definition.Falloff.StartDistance);
            Assert.AreEqual(TestDefinitions.RifleFalloffEnd, definition.Falloff.EndDistance);
            Assert.AreEqual(TestDefinitions.RifleFalloffMin, definition.Falloff.MinMultiplier);
        }
    }
}
