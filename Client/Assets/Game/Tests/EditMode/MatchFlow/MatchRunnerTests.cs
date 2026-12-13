using Game.Core;
using Game.Data;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.MatchFlow.Tests
{
    // EditMode에서는 Start가 불리지 않으므로 Restart로 판을 만든다.
    public class MatchRunnerTests
    {
        private MatchFlowTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void WithoutPlayerDefinition_UsesOwnFields()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();

            runner.Restart();

            var definition = runner.Player.Definition;
            Assert.That(definition.MaxHealth, Is.EqualTo(100));
            Assert.That(definition.AutoRevive, Is.True);
            Assert.That(definition.AutoReviveDelay, Is.EqualTo(10f));
            Assert.That(definition.RevivePoint, Is.EqualTo(RevivePointRule.TeamRevivePoint));
            Assert.That(definition.ReviveInvincibleDuration, Is.EqualTo(3f));
        }

        [Test]
        public void WithPlayerDefinition_UsesAssetValues()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            var asset = objects.Add(ScriptableObject.CreateInstance<UnitDefinitionAsset>());
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("maxHealth").intValue = 250;
            serialized.FindProperty("autoRevive").boolValue = true;
            serialized.FindProperty("autoReviveDelay").floatValue = 7f;
            serialized.FindProperty("revivePoint").enumValueIndex = (int)RevivePointRule.TeamRevivePoint;
            serialized.FindProperty("reviveInvincibleDuration").floatValue = 2.5f;
            serialized.FindProperty("maxSpeed").floatValue = 4f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            MatchFlowTestObjects.Set(runner, "playerDefinition", asset);

            runner.Restart();

            var definition = runner.Player.Definition;
            Assert.That(definition.MaxHealth, Is.EqualTo(250));
            Assert.That(runner.Player.CurrentHealth, Is.EqualTo(250));
            Assert.That(definition.AutoReviveDelay, Is.EqualTo(7f));
            Assert.That(definition.ReviveInvincibleDuration, Is.EqualTo(2.5f));
            Assert.That(definition.Movement.MaxSpeed, Is.EqualTo(4f));
        }

        [Test]
        public void EmberDataAsset_HasPlannedValues()
        {
            var asset = AssetDatabase.LoadAssetAtPath<UnitDefinitionAsset>("Assets/Game/Data/Heroes/Ember.asset");
            Assert.That(asset, Is.Not.Null);

            var definition = asset.ToDefinition();

            Assert.That(definition.MaxHealth, Is.EqualTo(250));
            Assert.That(definition.RemoveOnDowned, Is.False);
            Assert.That(definition.AutoRevive, Is.True);
            Assert.That(definition.AutoReviveDelay, Is.EqualTo(10f));
            Assert.That(definition.RevivePoint, Is.EqualTo(RevivePointRule.TeamRevivePoint));
            Assert.That(definition.ReviveHealthRatio, Is.EqualTo(1f));
            Assert.That(definition.ReviveInvincibleDuration, Is.EqualTo(3f));
            Assert.That(definition.Movement.MaxSpeed, Is.EqualTo(5.5f));
        }

        [Test]
        public void BaseLink_IsBoundToEachNewMatchBase()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            var baseLink = objects.NewGameObject("Base").AddComponent<GateLink>();
            MatchFlowTestObjects.Set(runner, "baseLink", baseLink);

            runner.Restart();
            var first = runner.Current.Base;
            Assert.That(baseLink.Gate, Is.SameAs(first));

            runner.Restart();
            Assert.That(baseLink.Gate, Is.SameAs(runner.Current.Base));
            Assert.That(baseLink.Gate, Is.Not.SameAs(first));
        }

        [Test]
        public void BaseLink_ReturnsAssignedObject_OrNull()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            Assert.That(runner.BaseLink, Is.Null);

            var baseLink = objects.NewGameObject("Base").AddComponent<GateLink>();
            MatchFlowTestObjects.Set(runner, "baseLink", baseLink);

            Assert.That(runner.BaseLink, Is.SameAs(baseLink));
        }

        [Test]
        public void Destructibles_AreRevivedOnEachNewMatch()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            var crateObject = objects.NewGameObject("Crate");
            var collider = crateObject.AddComponent<BoxCollider>();
            var crate = crateObject.AddComponent<DestructibleLink>();

            runner.Restart();
            var first = crate.Destructible;
            Assert.That(first, Is.Not.Null);
            Assert.That(first.IsBroken, Is.False);

            first.Break();
            Assert.That(collider.enabled, Is.False);

            runner.Restart();

            Assert.That(crate.Destructible, Is.Not.SameAs(first));
            Assert.That(crate.Destructible.IsBroken, Is.False);
            Assert.That(collider.enabled, Is.True);
        }

        [Test]
        public void WithoutBaseLink_StillCreatesMatch()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();

            runner.Restart();

            Assert.That(runner.Current, Is.Not.Null);
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
        }
    }
}
