using System.Collections.Generic;
using Game.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Core.Tests
{
    public class RoundWavesAssetTests
    {
        private readonly List<Object> objects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in objects)
            {
                Object.DestroyImmediate(item);
            }

            objects.Clear();
        }

        [Test]
        public void ToDefinition_SkipsMissingEnemyAndKeepsValidEntries()
        {
            var enemy = CreateEnemy("dummy");
            var round = Create<RoundWavesAsset>();
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            waves.arraySize = 1;
            var entries = SetWave(waves, 0, 5f, 3);
            SetEntry(entries, 0, enemy);
            SetEntry(entries, 1, null);
            SetEntry(entries, 2, enemy);
            data.ApplyModifiedPropertiesWithoutUndo();

            var definition = round.ToDefinition();

            Assert.AreEqual(3, definition.EntranceCount);
            Assert.AreEqual(5f, definition.Waves[0].StartTime);
            Assert.AreEqual(2, definition.Waves[0].Entries.Count);
            Assert.AreEqual(WaveSpawnEntry.AllEntrances, definition.Waves[0].Entries[0].Entrance);
            Assert.AreEqual("dummy", definition.Waves[0].Entries[1].EnemyId);
            Assert.IsTrue(round.TryFindEnemy("dummy", out var found));
            Assert.AreSame(enemy, found);
            Assert.IsFalse(round.TryFindEnemy("Dummy", out _));
            var problems = round.Validate();
            Assert.AreEqual(1, problems.Count);
            Assert.AreEqual(0, problems[0].WaveIndex);
            Assert.AreEqual(1, problems[0].EntryIndex);
        }

        [Test]
        public void Validate_ReportsDuplicateIdAndUsesInspectorIndicesAfterSorting()
        {
            var enemy = CreateEnemy("dummy");
            var duplicate = CreateEnemy("dummy");
            var round = Create<RoundWavesAsset>();
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            waves.arraySize = 2;
            var later = SetWave(waves, 0, 8f, 2);
            SetEntry(later, 0, null);
            SetEntry(later, 1, enemy, entrance: 3);
            var earlier = SetWave(waves, 1, 1f, 1);
            SetEntry(earlier, 0, duplicate);
            data.ApplyModifiedPropertiesWithoutUndo();

            var problems = round.Validate();

            Assert.AreEqual(3, problems.Count);
            Assert.IsTrue(problems.Exists(problem => problem.WaveIndex == 0 && problem.EntryIndex == 0));
            Assert.IsTrue(problems.Exists(problem => problem.WaveIndex == 0 && problem.EntryIndex == 1));
            Assert.IsTrue(problems.Exists(problem => problem.WaveIndex == 1 && problem.EntryIndex == 0));
            Assert.IsTrue(round.TryFindEnemy("dummy", out var found));
            Assert.AreSame(enemy, found);
        }

        private EnemyTypeAsset CreateEnemy(string id)
        {
            var asset = Create<EnemyTypeAsset>();
            var prefab = new GameObject("Dummy");
            objects.Add(prefab);
            var data = new SerializedObject(asset);
            data.FindProperty("id").stringValue = id;
            data.FindProperty("unit").objectReferenceValue = Create<UnitDefinitionAsset>();
            data.FindProperty("prefab").objectReferenceValue = prefab;
            data.ApplyModifiedPropertiesWithoutUndo();
            return asset;
        }

        private T Create<T>() where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            objects.Add(asset);
            return asset;
        }

        private static SerializedProperty SetWave(SerializedProperty waves, int index, float start, int entryCount)
        {
            var wave = waves.GetArrayElementAtIndex(index);
            wave.FindPropertyRelative("startTime").floatValue = start;
            var entries = wave.FindPropertyRelative("entries");
            entries.arraySize = entryCount;
            return entries;
        }

        private static void SetEntry(SerializedProperty entries, int index, EnemyTypeAsset enemy,
            int entrance = WaveSpawnEntry.AllEntrances)
        {
            var entry = entries.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            entry.FindPropertyRelative("entrance").intValue = entrance;
            entry.FindPropertyRelative("count").intValue = 1;
            entry.FindPropertyRelative("interval").floatValue = 0f;
            entry.FindPropertyRelative("startDelay").floatValue = 0f;
        }
    }
}
