using Game.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Waves.Tests
{
    public class RangedEnemyTypeAssetTests
    {
        [Test]
        public void SerializedRangedFields_AreExposedAsSettingsAndProjectilePrefab()
        {
            var asset = ScriptableObject.CreateInstance<EnemyTypeAsset>();
            var projectilePrefab = new GameObject("Projectile");
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("preferredDistance").floatValue = 13f;
                serialized.FindProperty("distanceTolerance").floatValue = 0.75f;
                serialized.FindProperty("stopsToAttack").boolValue = true;
                serialized.FindProperty("aimTime").floatValue = 1.25f;
                serialized.FindProperty("projectileFlightTime").floatValue = 0.6f;
                serialized.FindProperty("blastRadius").floatValue = 2.25f;
                serialized.FindProperty("knockbackDistance").floatValue = 1.75f;
                serialized.FindProperty("knockbackDuration").floatValue = 0.3f;
                serialized.FindProperty("projectilePrefab").objectReferenceValue = projectilePrefab;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var settings = asset.ToRangedHarasserSettings();
                Assert.That(settings.PreferredDistance, Is.EqualTo(13f));
                Assert.That(settings.DistanceTolerance, Is.EqualTo(0.75f));
                Assert.That(settings.StopsToAttack, Is.True);
                Assert.That(settings.AimTime, Is.EqualTo(1.25f));
                Assert.That(settings.ProjectileFlightTime, Is.EqualTo(0.6f));
                Assert.That(settings.BlastRadius, Is.EqualTo(2.25f));
                Assert.That(settings.KnockbackDistance, Is.EqualTo(1.75f));
                Assert.That(settings.KnockbackDuration, Is.EqualTo(0.3f));
                Assert.That(asset.ProjectilePrefab, Is.SameAs(projectilePrefab));
            }
            finally
            {
                Object.DestroyImmediate(asset);
                Object.DestroyImmediate(projectilePrefab);
            }
        }
    }
}
