using Game.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Core.Tests
{
    public class EnemyTypeAssetTests
    {
        [Test]
        public void NewAsset_HasNoAttackAndDefaultArrivalDelay()
        {
            var asset = ScriptableObject.CreateInstance<EnemyTypeAsset>();
            try
            {
                Assert.That(asset.Attack, Is.Null);
                Assert.That(asset.GateArrivalDelay, Is.EqualTo(GateAttackerSettings.DefaultArrivalDelay));
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void SerializedAttackAndArrivalDelay_AreExposed()
        {
            var asset = ScriptableObject.CreateInstance<EnemyTypeAsset>();
            var attack = ScriptableObject.CreateInstance<AttackDefinitionAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("id").stringValue = "potbelly";
                serialized.FindProperty("attack").objectReferenceValue = attack;
                serialized.FindProperty("gateArrivalDelay").floatValue = 2.25f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(asset.Id, Is.EqualTo("potbelly"));
                Assert.That(asset.Attack, Is.SameAs(attack));
                Assert.That(asset.GateArrivalDelay, Is.EqualTo(2.25f));
                Assert.That(new GateAttackerSettings(asset.GateArrivalDelay).ArrivalDelay, Is.EqualTo(2.25f));
            }
            finally
            {
                Object.DestroyImmediate(asset);
                Object.DestroyImmediate(attack);
            }
        }
    }
}
