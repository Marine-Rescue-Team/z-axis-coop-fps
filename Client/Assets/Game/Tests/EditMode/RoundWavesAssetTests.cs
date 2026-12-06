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
            var enemyWithoutId = CreateEnemy(" ");
            var round = Create<RoundWavesAsset>();
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            waves.arraySize = 1;
            var entries = SetWave(waves, 0, 5f, 4);
            SetEntry(entries, 0, enemy);
            SetEntry(entries, 1, null);
            SetEntry(entries, 2, enemyWithoutId, count: 0);
            SetEntry(entries, 3, enemy);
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
            Assert.AreEqual(2, problems.Count);
            Assert.AreEqual(0, problems[0].WaveIndex);
            Assert.AreEqual(1, problems[0].EntryIndex);
            Assert.AreEqual(0, problems[1].WaveIndex);
            Assert.AreEqual(2, problems[1].EntryIndex);
        }

        [TestCase(-1, 0, 0f, 0f, "count")]
        [TestCase(-1, -1, 0f, 0f, "count")]
        [TestCase(-2, 1, 0f, 0f, "entrance")]
        [TestCase(-1, 1, -1f, 0f, "interval")]
        [TestCase(-1, 1, 0f, -1f, "startDelay")]
        public void ToDefinition_ThrowsForOutOfRangeEntry(int entrance, int count, float interval, float startDelay,
            string parameter)
        {
            var enemy = CreateEnemy("dummy");
            var round = Create<RoundWavesAsset>();
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            waves.arraySize = 1;
            var entries = SetWave(waves, 0, 0f, 1);
            SetEntry(entries, 0, enemy, entrance, count, interval, startDelay);
            data.ApplyModifiedPropertiesWithoutUndo();

            var exception = Assert.Throws<System.ArgumentOutOfRangeException>(() => round.ToDefinition());

            Assert.AreEqual(parameter, exception.ParamName);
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

        [Test]
        public void Validate_ReportsEmptyWaveOnlyForEmptySerializedEntries()
        {
            var enemy = CreateEnemy("dummy");
            var round = Create<RoundWavesAsset>();
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            waves.arraySize = 2;
            SetWave(waves, 0, 8f, 0);
            var entries = SetWave(waves, 1, 1f, 2);
            SetEntry(entries, 0, null);
            SetEntry(entries, 1, enemy, count: 0);
            data.ApplyModifiedPropertiesWithoutUndo();

            var problems = round.Validate();

            Assert.AreEqual(3, problems.Count);
            Assert.IsTrue(problems.Exists(problem => problem.WaveIndex == 0 && problem.EntryIndex == -1
                && problem.Message == "웨이브에 생성 항목이 없다."));
            Assert.IsTrue(problems.Exists(problem => problem.WaveIndex == 1 && problem.EntryIndex == 0
                && problem.Message == "적 종류 에셋 또는 ID가 비어 있다."));
            Assert.IsTrue(problems.Exists(problem => problem.WaveIndex == 1 && problem.EntryIndex == 1
                && problem.Message == "스폰 수는 1 이상이어야 한다."));
        }

        [Test]
        public void Validate_ReportsEmptyRoundWhenSerializedWavesAreEmpty()
        {
            var problems = Create<RoundWavesAsset>().Validate();

            Assert.AreEqual(1, problems.Count);
            Assert.AreEqual(-1, problems[0].WaveIndex);
            Assert.AreEqual(-1, problems[0].EntryIndex);
            Assert.AreEqual("라운드에 웨이브가 없다.", problems[0].Message);
        }

        [Test]
        public void Validate_ReportsOnlyInvalidWaveWhenNoWaveSurvivesValidation()
        {
            var enemy = CreateEnemy("dummy");
            var round = Create<RoundWavesAsset>();
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            waves.arraySize = 1;
            var entries = SetWave(waves, 0, -1f, 1);
            SetEntry(entries, 0, enemy);
            data.ApplyModifiedPropertiesWithoutUndo();

            var problems = round.Validate();

            Assert.AreEqual(1, problems.Count);
            Assert.AreEqual(0, problems[0].WaveIndex);
            Assert.AreEqual(-1, problems[0].EntryIndex);
            Assert.AreEqual("웨이브 시작 시각은 0초 이상의 유한한 값이어야 한다.", problems[0].Message);
        }

        [Test]
        public void Validate_ReportsMissingEnemyDataOncePerAsset()
        {
            var withoutUnit = CreateEnemy("dummy", hasUnit: false);
            var withoutPrefab = CreateEnemy("dummy", hasPrefab: false);
            var round = Create<RoundWavesAsset>();
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            waves.arraySize = 2;
            var first = SetWave(waves, 0, 0f, 2);
            SetEntry(first, 0, withoutUnit);
            SetEntry(first, 1, withoutPrefab);
            var second = SetWave(waves, 1, 1f, 2);
            SetEntry(second, 0, withoutUnit);
            SetEntry(second, 1, withoutPrefab);
            data.ApplyModifiedPropertiesWithoutUndo();

            var problems = round.Validate().FindAll(problem =>
                problem.Message == "적 종류 'dummy'의 유닛 데이터 또는 프리팹이 비어 있다.");

            Assert.AreEqual(2, problems.Count);
            Assert.AreEqual(0, problems[0].WaveIndex);
            Assert.AreEqual(0, problems[0].EntryIndex);
            Assert.AreEqual(0, problems[1].WaveIndex);
            Assert.AreEqual(1, problems[1].EntryIndex);
        }

        private EnemyTypeAsset CreateEnemy(string id, bool hasUnit = true, bool hasPrefab = true)
        {
            var asset = Create<EnemyTypeAsset>();
            var data = new SerializedObject(asset);
            data.FindProperty("id").stringValue = id;
            if (hasUnit)
            {
                data.FindProperty("unit").objectReferenceValue = Create<UnitDefinitionAsset>();
            }

            if (hasPrefab)
            {
                var prefab = new GameObject("Dummy");
                objects.Add(prefab);
                data.FindProperty("prefab").objectReferenceValue = prefab;
            }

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
            int entrance = WaveSpawnEntry.AllEntrances, int count = 1, float interval = 0f, float startDelay = 0f)
        {
            var entry = entries.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            entry.FindPropertyRelative("entrance").intValue = entrance;
            entry.FindPropertyRelative("count").intValue = count;
            entry.FindPropertyRelative("interval").floatValue = interval;
            entry.FindPropertyRelative("startDelay").floatValue = startDelay;
        }
    }
}
