using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Data;
using Game.MatchFlow;
using Game.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.WaveTool.Editor
{
    /// <summary>
    /// 웨이브 툴(#203)의 편집 연산. 창과 테스트가 같은 함수로 계획과 라운드를 고친다.
    /// <para>
    /// 판 계획과 웨이브 구성의 필드는 private 직렬화 필드라 SerializedObject로 고친다.
    /// 그래서 런타임 클래스에 편집용 setter를 늘리지 않고도 실행 취소(Undo)와 저장 표시(dirty)가 인스펙터와 똑같이 된다.
    /// 연산마다 ApplyModifiedProperties를 불러 바로 반영한다. 번호는 모두 직렬화 배열 기준(0부터)이고, 화면에만 1부터 보인다.
    /// 한 칸을 고치는 함수는 그 필드만 쓴다. 다른 칸의 값(예: 없어진 에셋을 가리키는 참조)을 덮어쓰지 않기 위해서다.
    /// </para>
    /// <para>
    /// 입력 상한: 잘못 붙여 넣은 큰 값 하나로 요약 계산(적 한 마리당 한 항목)이 에디터를 멈추지 않게,
    /// 수는 MaxCount, 시각·간격·지연·길이는 MaxSeconds, 입구 수는 MaxEntranceCount로 자른다. 한 판의 상식적인 범위보다 넉넉하다.
    /// </para>
    /// </summary>
    internal static class WavePlanEditing
    {
        /// <summary>새 계획과 라운드 웨이브 구성을 만드는 폴더. 기존 계획(MatchPlanPlaceholder)과 같은 곳이다.</summary>
        internal const string WavesFolder = "Assets/Game/Data/Waves";

        /// <summary>한 판 씬. 이 씬의 MatchRunner.plan이 게임에서 쓰는 계획이고, WaveSpawner의 입구 목록이 실제 입구다.</summary>
        internal const string MatchScenePath = "Assets/Game/Scenes/Match/Match.unity";

        /// <summary>새 계획의 라운드 수. 기획서의 한 판은 3라운드이고 마지막(3라운드)의 보스 구간이 최종전이다.</summary>
        internal const int DefaultRoundCount = 3;

        /// <summary>Match 씬의 입구 수를 읽지 못할 때 새 라운드에 넣는 입구 수. 하역장 맵의 입구 수다.</summary>
        internal const int FallbackEntranceCount = 3;

        internal const int MaxCount = 500;
        internal const float MaxSeconds = 3600f;
        internal const int MaxEntranceCount = 16;

        // 새 라운드의 기본 길이. 기획서의 라운드 일반 구간 "약 4분".
        private const float DefaultDuration = 240f;

        // 새 웨이브를 마지막 웨이브보다 이만큼 늦게 둔다. 기획자가 바로 시각만 고치면 되도록 겹치지 않게 한다.
        private const float NewWaveGap = 30f;

        // ---------- 판 계획 ----------

        /// <summary>새 계획 이름의 문제. 쓸 수 있으면 null. 이름은 그대로 파일 이름이 된다.</summary>
        internal static string ValidatePlanName(string planName)
        {
            if (string.IsNullOrWhiteSpace(planName))
            {
                return "이름이 비어 있습니다.";
            }

            var name = planName.Trim();
            var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }).ToArray();
            if (name.IndexOfAny(invalid) >= 0)
            {
                return "파일 이름에 쓸 수 없는 글자(/ \\ : * ? \" < > | 등)가 있습니다.";
            }

            if (name.StartsWith(".", StringComparison.Ordinal) || name.EndsWith(".", StringComparison.Ordinal))
            {
                return "이름이 점(.)으로 시작하거나 끝날 수 없습니다.";
            }

            return null;
        }

        /// <summary>새 계획이 만들 파일 이름들(계획 1개 + 라운드 구성). 만들기 전 확인 창에 보여 준다.</summary>
        internal static IEnumerable<string> PlannedFileNames(string planName, int roundCount = DefaultRoundCount)
        {
            var name = planName?.Trim();
            yield return $"{name}.asset";
            for (var index = 0; index < roundCount; index++)
            {
                yield return $"{name}_Round{index + 1}.asset";
            }
        }

        /// <summary>
        /// 새 계획을 만든다. 파일 이름 규칙: 계획은 "{이름}.asset", 라운드 웨이브 구성은 "{이름}_Round{n}.asset"(n은 1부터).
        /// 같은 이름의 파일이 있으면 Unity 방식으로 뒤에 번호를 붙인 이름을 쓴다.
        /// 실행 취소 기록을 남기지 않는다(새 파일을 Ctrl+Z로 반쯤 되돌리면 라운드만 빠지고 파일은 남는다).
        /// 중간에 실패하면 만든 파일을 지우고 예외를 다시 던진다.
        /// </summary>
        internal static MatchPlanAsset CreatePlan(string folder, string planName, int roundCount = DefaultRoundCount,
            int entranceCount = FallbackEntranceCount)
        {
            var nameProblem = ValidatePlanName(planName);
            if (nameProblem != null)
            {
                throw new ArgumentException(nameProblem, nameof(planName));
            }

            if (roundCount < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(roundCount));
            }

            EnsureFolder(folder);
            var created = new List<string>();
            try
            {
                var plan = ScriptableObject.CreateInstance<MatchPlanAsset>();
                var path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{planName.Trim()}.asset");
                AssetDatabase.CreateAsset(plan, path);
                created.Add(path);
                var data = new SerializedObject(plan);
                var rounds = data.FindProperty("rounds");
                rounds.arraySize = roundCount;
                for (var index = 0; index < roundCount; index++)
                {
                    var waves = CreateRoundWaves(plan, index, entranceCount);
                    created.Add(AssetDatabase.GetAssetPath(waves));
                    var round = rounds.GetArrayElementAtIndex(index);
                    round.FindPropertyRelative("waves").objectReferenceValue = waves;
                    round.FindPropertyRelative("bosses").arraySize = 0;
                }

                data.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(plan);
                return plan;
            }
            catch
            {
                foreach (var path in created)
                {
                    AssetDatabase.DeleteAsset(path);
                }

                throw;
            }
        }

        /// <summary>
        /// 계획 끝에 라운드를 하나 붙이고, 그 라운드용 웨이브 구성을 계획 옆에 둔다(실행 취소 가능).
        /// 규칙상의 파일("{계획}_Round{n}")이 이미 있고 어느 계획도 쓰지 않으며 웨이브가 비어 있으면 그 파일을 다시 쓴다.
        /// 라운드 추가를 Ctrl+Z로 되돌리면 파일만 남는데, 다시 추가할 때 번호가 붙은 새 파일이 쌓이지 않게 하기 위해서다.
        /// </summary>
        internal static RoundWavesAsset AddRound(MatchPlanAsset plan, int entranceCount = FallbackEntranceCount)
        {
            var data = new SerializedObject(plan);
            var rounds = data.FindProperty("rounds");
            var index = rounds.arraySize;
            var waves = FindReusableRoundWaves(plan, index) ?? CreateRoundWaves(plan, index, entranceCount);
            rounds.arraySize = index + 1;
            var round = rounds.GetArrayElementAtIndex(index);
            round.FindPropertyRelative("waves").objectReferenceValue = waves;
            round.FindPropertyRelative("bosses").arraySize = 0;
            data.ApplyModifiedProperties();
            return waves;
        }

        /// <summary>
        /// 라운드를 계획에서 뺀다. 웨이브 구성 파일은 다른 계획이 쓸 수 있어 지우지 않는다.
        /// 빠진 라운드의 웨이브 구성을 돌려준다(창이 저장 대상에 남겨 둔다).
        /// </summary>
        internal static RoundWavesAsset RemoveRound(MatchPlanAsset plan, int roundIndex)
        {
            var data = new SerializedObject(plan);
            var rounds = data.FindProperty("rounds");
            var waves = rounds.GetArrayElementAtIndex(roundIndex).FindPropertyRelative("waves").objectReferenceValue as RoundWavesAsset;
            rounds.DeleteArrayElementAtIndex(roundIndex);
            data.ApplyModifiedProperties();
            return waves;
        }

        /// <summary>라운드 순서를 바꾼다. offset -1은 앞으로, +1은 뒤로. 범위를 벗어나면 아무 일도 하지 않는다.</summary>
        internal static bool MoveRound(MatchPlanAsset plan, int roundIndex, int offset)
        {
            var data = new SerializedObject(plan);
            return Move(data, data.FindProperty("rounds"), roundIndex, offset);
        }

        /// <summary>라운드가 쓰는 웨이브 구성을 바꾼다(기존 구성표를 고르거나 복사본으로 갈아 끼울 때).</summary>
        internal static void SetRoundWaves(MatchPlanAsset plan, int roundIndex, RoundWavesAsset waves)
        {
            var data = new SerializedObject(plan);
            Round(data, roundIndex).FindPropertyRelative("waves").objectReferenceValue = waves;
            data.ApplyModifiedProperties();
        }

        /// <summary>웨이브 구성이 비어 있는 라운드에 새 웨이브 구성 파일을 만들어 넣는다.</summary>
        internal static RoundWavesAsset CreateRoundWavesFor(MatchPlanAsset plan, int roundIndex,
            int entranceCount = FallbackEntranceCount)
        {
            var waves = CreateRoundWaves(plan, roundIndex, entranceCount);
            SetRoundWaves(plan, roundIndex, waves);
            return waves;
        }

        /// <summary>
        /// 라운드의 웨이브 구성을 복사해 이 라운드만 쓰는 새 파일로 바꾼다.
        /// 한 구성표를 여러 라운드나 다른 계획이 함께 쓰면 한쪽을 고칠 때 다른 쪽도 바뀌기 때문이다.
        /// </summary>
        internal static RoundWavesAsset MakeRoundWavesUnique(MatchPlanAsset plan, int roundIndex)
        {
            var source = plan.GetWaves(roundIndex);
            if (source == null)
            {
                throw new InvalidOperationException($"{roundIndex + 1}라운드의 웨이브 구성이 비어 있다.");
            }

            // 파일 복사(CopyAsset)가 아니라 메모리의 값을 복제한다. 저장하지 않은 편집도 복사본에 들어가야 한다.
            var copy = UnityEngine.Object.Instantiate(source);
            AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath(RoundWavesPath(plan, roundIndex)));
            AssetDatabase.SaveAssetIfDirty(copy);
            SetRoundWaves(plan, roundIndex, copy);
            return copy;
        }

        internal static string GetNote(MatchPlanAsset plan)
        {
            return new SerializedObject(plan).FindProperty("note").stringValue;
        }

        internal static void SetNote(MatchPlanAsset plan, string note)
        {
            var data = new SerializedObject(plan);
            data.FindProperty("note").stringValue = note;
            data.ApplyModifiedProperties();
        }

        /// <summary>
        /// 이 웨이브 구성을 쓰는 곳 전부(프로젝트의 모든 판 계획). (계획, 라운드 번호 0부터) 목록이다.
        /// 다른 계획이 같은 구성표를 쓰고 있으면 여기서 고친 값이 그 계획에도 들어간다.
        /// </summary>
        internal static List<(MatchPlanAsset Plan, int Round)> FindUsers(RoundWavesAsset waves)
        {
            var users = new List<(MatchPlanAsset, int)>();
            if (waves == null)
            {
                return users;
            }

            foreach (var plan in AllPlans())
            {
                for (var index = 0; index < plan.RoundCount; index++)
                {
                    if (plan.GetWaves(index) == waves)
                    {
                        users.Add((plan, index));
                    }
                }
            }

            return users;
        }

        internal static IEnumerable<MatchPlanAsset> AllPlans()
        {
            return AssetDatabase.FindAssets($"t:{nameof(MatchPlanAsset)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<MatchPlanAsset>)
                .Where(plan => plan != null);
        }

        // ---------- 보스 ----------

        internal static int GetBossCount(MatchPlanAsset plan, int roundIndex)
        {
            return Bosses(new SerializedObject(plan), roundIndex).arraySize;
        }

        internal static (EnemyTypeAsset Enemy, int Entrance) GetBoss(MatchPlanAsset plan, int roundIndex, int bossIndex)
        {
            var boss = Bosses(new SerializedObject(plan), roundIndex).GetArrayElementAtIndex(bossIndex);
            return (boss.FindPropertyRelative("enemy").objectReferenceValue as EnemyTypeAsset,
                boss.FindPropertyRelative("entrance").intValue);
        }

        /// <summary>보스를 목록 끝에 더한다. 보스 입구는 돌아가며(-1)가 없어 입구 번호를 직접 받는다.</summary>
        internal static int AddBoss(MatchPlanAsset plan, int roundIndex, EnemyTypeAsset enemy, int entrance)
        {
            var data = new SerializedObject(plan);
            var bosses = Bosses(data, roundIndex);
            var index = bosses.arraySize;
            bosses.arraySize = index + 1;
            var boss = bosses.GetArrayElementAtIndex(index);
            boss.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            boss.FindPropertyRelative("entrance").intValue = entrance;
            data.ApplyModifiedProperties();
            return index;
        }

        internal static void SetBossEnemy(MatchPlanAsset plan, int roundIndex, int bossIndex, EnemyTypeAsset enemy)
        {
            var data = new SerializedObject(plan);
            Bosses(data, roundIndex).GetArrayElementAtIndex(bossIndex).FindPropertyRelative("enemy").objectReferenceValue = enemy;
            data.ApplyModifiedProperties();
        }

        internal static void SetBossEntrance(MatchPlanAsset plan, int roundIndex, int bossIndex, int entrance)
        {
            var data = new SerializedObject(plan);
            Bosses(data, roundIndex).GetArrayElementAtIndex(bossIndex).FindPropertyRelative("entrance").intValue =
                Mathf.Clamp(entrance, 0, MaxEntranceCount - 1);
            data.ApplyModifiedProperties();
        }

        internal static void RemoveBoss(MatchPlanAsset plan, int roundIndex, int bossIndex)
        {
            var data = new SerializedObject(plan);
            Bosses(data, roundIndex).DeleteArrayElementAtIndex(bossIndex);
            data.ApplyModifiedProperties();
        }

        internal static bool MoveBoss(MatchPlanAsset plan, int roundIndex, int bossIndex, int offset)
        {
            var data = new SerializedObject(plan);
            return Move(data, Bosses(data, roundIndex), bossIndex, offset);
        }

        // ---------- 라운드 웨이브 구성 ----------

        internal static void SetDuration(RoundWavesAsset round, float duration)
        {
            var data = new SerializedObject(round);
            data.FindProperty("duration").floatValue = ClampSeconds(duration);
            data.ApplyModifiedProperties();
        }

        internal static void SetEntranceCount(RoundWavesAsset round, int entranceCount)
        {
            var data = new SerializedObject(round);
            data.FindProperty("entranceCount").intValue = Mathf.Clamp(entranceCount, 1, MaxEntranceCount);
            data.ApplyModifiedProperties();
        }

        internal static float GetDuration(RoundWavesAsset round)
        {
            return new SerializedObject(round).FindProperty("duration").floatValue;
        }

        internal static int GetWaveCount(RoundWavesAsset round)
        {
            return new SerializedObject(round).FindProperty("waves").arraySize;
        }

        internal static (string Name, float StartTime) GetWave(RoundWavesAsset round, int waveIndex)
        {
            var wave = Wave(new SerializedObject(round), waveIndex);
            return (wave.FindPropertyRelative("name").stringValue, wave.FindPropertyRelative("startTime").floatValue);
        }

        /// <summary>
        /// 웨이브를 끝에 더한다. 시작 시각은 마지막 웨이브보다 30초 뒤(첫 웨이브면 0초)이고,
        /// 항목 한 줄을 넣어 둔다(라운드의 마지막 항목과 같은 적, 없으면 비어 있음). 빈 웨이브는 문제로 보고되기 때문이다.
        /// </summary>
        internal static int AddWave(RoundWavesAsset round)
        {
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            var index = waves.arraySize;
            var startTime = 0f;
            EnemyTypeAsset enemy = null;
            for (var waveIndex = 0; waveIndex < index; waveIndex++)
            {
                var wave = waves.GetArrayElementAtIndex(waveIndex);
                startTime = Mathf.Max(startTime, wave.FindPropertyRelative("startTime").floatValue + NewWaveGap);
                var entries = wave.FindPropertyRelative("entries");
                if (entries.arraySize > 0)
                {
                    enemy = entries.GetArrayElementAtIndex(entries.arraySize - 1)
                        .FindPropertyRelative("enemy").objectReferenceValue as EnemyTypeAsset;
                }
            }

            waves.arraySize = index + 1;
            var added = waves.GetArrayElementAtIndex(index);
            added.FindPropertyRelative("name").stringValue = $"{index + 1}. 웨이브";
            added.FindPropertyRelative("startTime").floatValue = ClampSeconds(startTime);
            var addedEntries = added.FindPropertyRelative("entries");
            addedEntries.arraySize = 1;
            var entry = addedEntries.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            entry.FindPropertyRelative("entrance").intValue = WaveSpawnEntry.AllEntrances;
            entry.FindPropertyRelative("count").intValue = 1;
            entry.FindPropertyRelative("interval").floatValue = 0f;
            entry.FindPropertyRelative("startDelay").floatValue = 0f;
            data.ApplyModifiedProperties();
            return index;
        }

        internal static void SetWaveName(RoundWavesAsset round, int waveIndex, string name)
        {
            var data = new SerializedObject(round);
            Wave(data, waveIndex).FindPropertyRelative("name").stringValue = name;
            data.ApplyModifiedProperties();
        }

        internal static void SetWaveStartTime(RoundWavesAsset round, int waveIndex, float startTime)
        {
            var data = new SerializedObject(round);
            Wave(data, waveIndex).FindPropertyRelative("startTime").floatValue = ClampSeconds(startTime);
            data.ApplyModifiedProperties();
        }

        /// <summary>웨이브를 바로 아래에 복제한다. 이름 뒤에 "(복사)"를 붙여 원본과 구분한다.</summary>
        internal static int DuplicateWave(RoundWavesAsset round, int waveIndex)
        {
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            waves.InsertArrayElementAtIndex(waveIndex);
            var copy = waves.GetArrayElementAtIndex(waveIndex + 1);
            var name = copy.FindPropertyRelative("name");
            name.stringValue = $"{name.stringValue} (복사)";
            data.ApplyModifiedProperties();
            return waveIndex + 1;
        }

        internal static void RemoveWave(RoundWavesAsset round, int waveIndex)
        {
            var data = new SerializedObject(round);
            data.FindProperty("waves").DeleteArrayElementAtIndex(waveIndex);
            data.ApplyModifiedProperties();
        }

        internal static bool MoveWave(RoundWavesAsset round, int waveIndex, int offset)
        {
            var data = new SerializedObject(round);
            return Move(data, data.FindProperty("waves"), waveIndex, offset);
        }

        /// <summary>
        /// 웨이브를 시작 시각순으로 줄 세운다. 시각이 같으면 지금 순서를 지킨다(게임도 같은 시각이면 위에 있는 것부터 시작한다).
        /// 게임 결과는 바뀌지 않고 표만 읽기 쉬워진다(Core가 어차피 시각순으로 정렬한다).
        /// </summary>
        internal static void SortWavesByStartTime(RoundWavesAsset round)
        {
            var data = new SerializedObject(round);
            var waves = data.FindProperty("waves");
            var times = new List<float>();
            for (var index = 0; index < waves.arraySize; index++)
            {
                times.Add(waves.GetArrayElementAtIndex(index).FindPropertyRelative("startTime").floatValue);
            }

            // OrderBy는 같은 값의 순서를 지킨다.
            var order = Enumerable.Range(0, times.Count).OrderBy(index => times[index]).ToList();
            var current = Enumerable.Range(0, times.Count).ToList();
            for (var target = 0; target < order.Count; target++)
            {
                var from = current.IndexOf(order[target]);
                if (from == target)
                {
                    continue;
                }

                waves.MoveArrayElement(from, target);
                current.RemoveAt(from);
                current.Insert(target, order[target]);
            }

            data.ApplyModifiedProperties();
        }

        // ---------- 항목(행) ----------

        internal static int GetEntryCount(RoundWavesAsset round, int waveIndex)
        {
            return Entries(new SerializedObject(round), waveIndex).arraySize;
        }

        internal static (EnemyTypeAsset Enemy, int Entrance, int Count, float Interval, float StartDelay) GetEntry(
            RoundWavesAsset round, int waveIndex, int entryIndex)
        {
            var entry = Entry(new SerializedObject(round), waveIndex, entryIndex);
            return (entry.FindPropertyRelative("enemy").objectReferenceValue as EnemyTypeAsset,
                entry.FindPropertyRelative("entrance").intValue,
                entry.FindPropertyRelative("count").intValue,
                entry.FindPropertyRelative("interval").floatValue,
                entry.FindPropertyRelative("startDelay").floatValue);
        }

        /// <summary>적 참조가 있었는데 그 에셋이 없어진(Missing) 행인지. 화면에 따로 표시한다.</summary>
        internal static bool IsEntryEnemyMissing(RoundWavesAsset round, int waveIndex, int entryIndex)
        {
            var enemy = Entry(new SerializedObject(round), waveIndex, entryIndex).FindPropertyRelative("enemy");
            return enemy.objectReferenceValue == null && enemy.objectReferenceInstanceIDValue != 0;
        }

        /// <summary>항목을 웨이브 끝에 더한다. 마지막 행이 있으면 그 값을 이어받는다(비슷한 행을 연달아 적는 일이 많다).</summary>
        internal static int AddEntry(RoundWavesAsset round, int waveIndex)
        {
            var data = new SerializedObject(round);
            var entries = Entries(data, waveIndex);
            var index = entries.arraySize;
            if (index == 0)
            {
                entries.arraySize = 1;
                var entry = entries.GetArrayElementAtIndex(0);
                entry.FindPropertyRelative("enemy").objectReferenceValue = null;
                entry.FindPropertyRelative("entrance").intValue = WaveSpawnEntry.AllEntrances;
                entry.FindPropertyRelative("count").intValue = 1;
                entry.FindPropertyRelative("interval").floatValue = 0f;
                entry.FindPropertyRelative("startDelay").floatValue = 0f;
            }
            else
            {
                entries.InsertArrayElementAtIndex(index - 1);
            }

            data.ApplyModifiedProperties();
            return index;
        }

        internal static void SetEntryEnemy(RoundWavesAsset round, int waveIndex, int entryIndex, EnemyTypeAsset enemy)
        {
            var data = new SerializedObject(round);
            Entry(data, waveIndex, entryIndex).FindPropertyRelative("enemy").objectReferenceValue = enemy;
            data.ApplyModifiedProperties();
        }

        /// <summary>입구 번호(0부터, -1은 돌아가며).</summary>
        internal static void SetEntryEntrance(RoundWavesAsset round, int waveIndex, int entryIndex, int entrance)
        {
            var data = new SerializedObject(round);
            Entry(data, waveIndex, entryIndex).FindPropertyRelative("entrance").intValue =
                Mathf.Clamp(entrance, WaveSpawnEntry.AllEntrances, MaxEntranceCount - 1);
            data.ApplyModifiedProperties();
        }

        /// <summary>
        /// 스폰 수. 상한 MaxCount. 하한은 두지 않는다(0은 문제로 표시된다).
        /// 입력 중 지운 칸(0)이 바로 1로 바뀌어 다음 글자와 섞이지 않게 하기 위해서다.
        /// </summary>
        internal static void SetEntryCount(RoundWavesAsset round, int waveIndex, int entryIndex, int count)
        {
            var data = new SerializedObject(round);
            Entry(data, waveIndex, entryIndex).FindPropertyRelative("count").intValue = Mathf.Clamp(count, 0, MaxCount);
            data.ApplyModifiedProperties();
        }

        internal static void SetEntryInterval(RoundWavesAsset round, int waveIndex, int entryIndex, float interval)
        {
            var data = new SerializedObject(round);
            Entry(data, waveIndex, entryIndex).FindPropertyRelative("interval").floatValue = ClampSeconds(interval);
            data.ApplyModifiedProperties();
        }

        internal static void SetEntryStartDelay(RoundWavesAsset round, int waveIndex, int entryIndex, float startDelay)
        {
            var data = new SerializedObject(round);
            Entry(data, waveIndex, entryIndex).FindPropertyRelative("startDelay").floatValue = ClampSeconds(startDelay);
            data.ApplyModifiedProperties();
        }

        /// <summary>한 행의 값을 한꺼번에 적는다(칸마다 같은 상한을 쓴다). 창은 칸 하나만 고치는 함수를 쓴다.</summary>
        internal static void SetEntry(RoundWavesAsset round, int waveIndex, int entryIndex, EnemyTypeAsset enemy,
            int entrance, int count, float interval, float startDelay)
        {
            SetEntryEnemy(round, waveIndex, entryIndex, enemy);
            SetEntryEntrance(round, waveIndex, entryIndex, entrance);
            SetEntryCount(round, waveIndex, entryIndex, count);
            SetEntryInterval(round, waveIndex, entryIndex, interval);
            SetEntryStartDelay(round, waveIndex, entryIndex, startDelay);
        }

        internal static int DuplicateEntry(RoundWavesAsset round, int waveIndex, int entryIndex)
        {
            var data = new SerializedObject(round);
            Entries(data, waveIndex).InsertArrayElementAtIndex(entryIndex);
            data.ApplyModifiedProperties();
            return entryIndex + 1;
        }

        internal static void RemoveEntry(RoundWavesAsset round, int waveIndex, int entryIndex)
        {
            var data = new SerializedObject(round);
            Entries(data, waveIndex).DeleteArrayElementAtIndex(entryIndex);
            data.ApplyModifiedProperties();
        }

        internal static bool MoveEntry(RoundWavesAsset round, int waveIndex, int entryIndex, int offset)
        {
            var data = new SerializedObject(round);
            return Move(data, Entries(data, waveIndex), entryIndex, offset);
        }

        // ---------- 문제 모으기 ----------

        /// <summary>
        /// 계획 전체의 문제를 라운드마다 모은다. 문제가 있어도 저장은 된다.
        /// <list type="bullet">
        /// <item>라운드 웨이브 구성의 Validate()(행 위치는 인스펙터 배열 기준).</item>
        /// <item>ToRounds()가 막는 것(빈 구성, 빈 보스 적). ToRounds는 첫 오류에서 멈추므로 같은 검사를 라운드마다 직접 한다.</item>
        /// <item>보스 적의 ID 공백, 유닛 데이터·프리팹 누락(게임에서 보스가 나오지 않아 보스 구간이 바로 끝난다), 입구 번호 범위.</item>
        /// <item>Match 씬 입구 수(sceneEntranceCount, 모르면 null)와 다른 라운드 입구 수. WaveSpawner는 씬 입구 수를 넘는 입구의 스폰을 건너뛴다.</item>
        /// <item>계획 전체에서 같은 ID를 가진 서로 다른 적 에셋(게임은 처음 찾은 것을 쓴다).</item>
        /// </list>
        /// </summary>
        internal static List<PlanProblem> CollectProblems(MatchPlanAsset plan, int? sceneEntranceCount)
        {
            var problems = new List<PlanProblem>();
            if (plan.RoundCount == 0)
            {
                problems.Add(new PlanProblem(-1, -1, -1, -1, "라운드가 없다. 게임은 라운드 진행 없이 시작한다.", true));
                return problems;
            }

            var enemiesById = new Dictionary<string, EnemyTypeAsset>(StringComparer.Ordinal);
            var reportedIds = new HashSet<string>(StringComparer.Ordinal);
            for (var roundIndex = 0; roundIndex < plan.RoundCount; roundIndex++)
            {
                var waves = plan.GetWaves(roundIndex);
                if (waves == null)
                {
                    problems.Add(new PlanProblem(roundIndex, -1, -1, -1,
                        "웨이브 구성이 비어 있다. 게임은 이 계획을 읽지 못해 라운드 진행 없이 시작한다.", true));
                }
                else
                {
                    foreach (var problem in waves.Validate())
                    {
                        problems.Add(new PlanProblem(roundIndex, problem.WaveIndex, problem.EntryIndex, -1, problem.Message, true));
                    }

                    if (sceneEntranceCount.HasValue && waves.EntranceCount != sceneEntranceCount.Value)
                    {
                        var dropped = waves.EntranceCount > sceneEntranceCount.Value
                            ? $" {sceneEntranceCount.Value + 1}번 이후 입구로 정해진 적은 나오지 않는다."
                            : string.Empty;
                        problems.Add(new PlanProblem(roundIndex, -1, -1, -1,
                            $"라운드 입구 수({waves.EntranceCount})가 Match 씬 입구 수({sceneEntranceCount.Value})와 다르다.{dropped}", false));
                    }

                    for (var waveIndex = 0; waveIndex < GetWaveCount(waves); waveIndex++)
                    {
                        for (var entryIndex = 0; entryIndex < GetEntryCount(waves, waveIndex); entryIndex++)
                        {
                            CheckSameId(GetEntry(waves, waveIndex, entryIndex).Enemy, roundIndex, enemiesById, reportedIds, problems);
                        }
                    }
                }

                var bossCount = GetBossCount(plan, roundIndex);
                for (var bossIndex = 0; bossIndex < bossCount; bossIndex++)
                {
                    var boss = GetBoss(plan, roundIndex, bossIndex);
                    CheckBoss(boss.Enemy, boss.Entrance, waves, sceneEntranceCount, roundIndex, bossIndex, problems);
                    CheckSameId(boss.Enemy, roundIndex, enemiesById, reportedIds, problems);
                }
            }

            if (!problems.Any(problem => problem.IsError))
            {
                // 위 검사로 잡지 못한 읽기 실패가 있으면 그대로 알린다(게임이 라운드 진행 없이 시작하는 문제라서).
                try
                {
                    plan.ToRounds();
                }
                catch (ArgumentException exception)
                {
                    problems.Add(new PlanProblem(-1, -1, -1, -1, $"게임에서 계획을 읽을 수 없다: {exception.Message}", true));
                }
            }

            return problems;
        }

        private static void CheckBoss(EnemyTypeAsset enemy, int entrance, RoundWavesAsset waves, int? sceneEntranceCount,
            int roundIndex, int bossIndex, List<PlanProblem> problems)
        {
            void Add(string message) => problems.Add(new PlanProblem(roundIndex, -1, -1, bossIndex, message, true));

            if (enemy == null)
            {
                Add("보스의 적 종류가 비어 있다. 게임은 이 계획을 읽지 못한다.");
            }
            else if (string.IsNullOrWhiteSpace(enemy.Id))
            {
                Add($"보스 적 '{enemy.name}'의 ID가 비어 있다. 게임은 이 계획을 읽지 못한다.");
            }
            else if (enemy.Unit == null || enemy.Prefab == null)
            {
                Add($"보스 적 '{enemy.Id}'의 유닛 데이터 또는 프리팹이 비어 있다. 이 보스는 나오지 않는다(남은 보스가 없으면 보스 구간이 바로 끝난다).");
            }

            if (entrance < 0)
            {
                Add("보스 입구 번호가 음수다.");
            }
            else if (waves != null && entrance >= waves.EntranceCount)
            {
                Add("보스 입구 번호가 라운드 입구 수를 넘는다.");
            }
            else if (sceneEntranceCount.HasValue && entrance >= sceneEntranceCount.Value)
            {
                Add($"보스 입구 번호가 Match 씬 입구 수({sceneEntranceCount.Value})를 넘는다. 이 보스는 나오지 않는다.");
            }
        }

        private static void CheckSameId(EnemyTypeAsset enemy, int roundIndex, Dictionary<string, EnemyTypeAsset> enemiesById,
            HashSet<string> reportedIds, List<PlanProblem> problems)
        {
            if (enemy == null || string.IsNullOrWhiteSpace(enemy.Id))
            {
                return;
            }

            if (!enemiesById.TryGetValue(enemy.Id, out var known))
            {
                enemiesById.Add(enemy.Id, enemy);
            }
            else if (known != enemy && reportedIds.Add(enemy.Id))
            {
                problems.Add(new PlanProblem(roundIndex, -1, -1, -1,
                    $"적 ID '{enemy.Id}'를 서로 다른 에셋 '{known.name}', '{enemy.name}'가 쓴다. 게임은 처음 찾은 '{known.name}'만 쓴다.", false));
            }
        }

        // ---------- Match 씬 ----------

        /// <summary>
        /// Match 씬의 MatchRunner가 쓰는 계획. 씬이 열려 있으면 열린 씬(저장 전 값 포함)에서, 아니면 씬 파일에서 읽는다.
        /// 씬을 열지 않고 읽는 이유: 창을 그릴 때마다 기획자가 보던 씬을 바꾸면 안 된다.
        /// </summary>
        internal static MatchPlanAsset ReadMatchScenePlan(string scenePath = MatchScenePath)
        {
            var scene = SceneManager.GetSceneByPath(scenePath);
            if (scene.IsValid() && scene.isLoaded)
            {
                var runner = FindInScene<MatchRunner>(scene);
                return runner != null ? runner.Plan : null;
            }

            var guid = File.Exists(scenePath) ? ParseRunnerPlanGuid(File.ReadAllText(scenePath)) : null;
            return string.IsNullOrEmpty(guid)
                ? null
                : AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(AssetDatabase.GUIDToAssetPath(guid));
        }

        /// <summary>
        /// Match 씬 WaveSpawner의 입구 수. 게임이 실제로 쓰는 값이다(이 수를 넘는 입구 번호의 스폰은 건너뛴다).
        /// 씬이 열려 있으면 열린 씬에서, 아니면 씬 파일에서 읽는다. 읽지 못하면 null.
        /// </summary>
        internal static int? ReadMatchSceneEntranceCount(string scenePath = MatchScenePath)
        {
            var scene = SceneManager.GetSceneByPath(scenePath);
            if (scene.IsValid() && scene.isLoaded)
            {
                var spawner = FindInScene<WaveSpawner>(scene);
                return spawner != null ? new SerializedObject(spawner).FindProperty("entrances").arraySize : (int?)null;
            }

            return File.Exists(scenePath) ? ParseSpawnerEntranceCount(File.ReadAllText(scenePath)) : null;
        }

        /// <summary>씬 YAML에서 MatchRunner 컴포넌트의 plan 참조 GUID를 찾는다. 없거나 비어 있으면 null.</summary>
        internal static string ParseRunnerPlanGuid(string sceneYaml)
        {
            var document = FindComponentDocument(sceneYaml, "Game.MatchFlow.MatchRunner");
            if (document == null)
            {
                return null;
            }

            var match = Regex.Match(document, @"^\s*plan:\s*\{[^}]*guid:\s*([0-9a-fA-F]+)", RegexOptions.Multiline);
            return match.Success ? match.Groups[1].Value : null;
        }

        /// <summary>
        /// 씬 YAML에서 WaveSpawner 컴포넌트의 entrances 목록 길이를 센다. 컴포넌트나 목록을 찾지 못하면 null.
        /// (WaveSpawner가 프리팹 안으로 옮겨지면 씬 YAML에는 없으므로 null이 되고, 창은 "알 수 없음"으로 표시한다.)
        /// </summary>
        internal static int? ParseSpawnerEntranceCount(string sceneYaml)
        {
            var document = FindComponentDocument(sceneYaml, "Game.Waves.WaveSpawner");
            if (document == null)
            {
                return null;
            }

            var lines = document.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
            for (var index = 0; index < lines.Length; index++)
            {
                var match = Regex.Match(lines[index], @"^(\s*)entrances:\s*(\[\s*\])?\s*$");
                if (!match.Success)
                {
                    continue;
                }

                if (match.Groups[2].Success)
                {
                    return 0;
                }

                // 목록 항목은 "  - {fileID: ...}" 줄이다. 같은 들여쓰기의 다음 필드가 나오면 끝난다.
                var indent = match.Groups[1].Value;
                var count = 0;
                for (var next = index + 1; next < lines.Length; next++)
                {
                    if (lines[next].StartsWith(indent + "- ", StringComparison.Ordinal))
                    {
                        count++;
                    }
                    else
                    {
                        break;
                    }
                }

                return count;
            }

            return null;
        }

        private static string FindComponentDocument(string sceneYaml, string className)
        {
            // 문서는 "--- !u!" 로 나뉜다. 클래스 식별자가 들어 있는 문서만 본다.
            var identifier = new Regex($@"^\s*m_EditorClassIdentifier:\s*\S*::{Regex.Escape(className)}\s*$", RegexOptions.Multiline);
            return sceneYaml.Split(new[] { "--- !u!" }, StringSplitOptions.None).FirstOrDefault(identifier.IsMatch);
        }

        /// <summary>
        /// Match 씬의 MatchRunner에 계획을 지정하고 씬을 저장한다. 저장에 성공하면 true.
        /// <list type="bullet">
        /// <item>씬이 열려 있으면 그 씬에 지정하고 저장한다(그 씬의 저장 안 된 다른 변경도 함께 저장된다. 창이 미리 묻는다).</item>
        /// <item>씬이 Hierarchy에 언로드 상태로 있으면 불러와 저장한 뒤 다시 언로드한다(목록에서 빼지 않는다).</item>
        /// <item>씬이 없으면 추가로 열었다가 저장 후 닫는다.</item>
        /// </list>
        /// 저장에 실패하면 지정을 되돌리고 false. 지정은 실행 취소 기록을 남기지 않는다(웨이브 편집을 Ctrl+Z로 되돌리다 씬 지정이 풀리지 않게).
        /// 씬 파일을 바꾸므로 창에서는 버튼을 누를 때만 부른다. 플레이 중에는 할 수 없다.
        /// </summary>
        internal static bool AssignToMatchScene(MatchPlanAsset plan, string scenePath = MatchScenePath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("플레이 중에는 Match 씬을 바꿀 수 없다.");
            }

            var scene = SceneManager.GetSceneByPath(scenePath);
            var wasInHierarchy = scene.IsValid();
            var wasLoaded = wasInHierarchy && scene.isLoaded;
            if (!wasLoaded)
            {
                // 여는 데 실패하면 이 예외가 그대로 나간다(아래 finally가 가리지 않게 try 밖에서 연다).
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            }

            try
            {
                var runner = FindInScene<MatchRunner>(scene);
                if (runner == null)
                {
                    throw new InvalidOperationException($"{scenePath}에 MatchRunner가 없다.");
                }

                var data = new SerializedObject(runner);
                var planProperty = data.FindProperty("plan");
                var previous = planProperty.objectReferenceValue;
                planProperty.objectReferenceValue = plan;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (EditorSceneManager.SaveScene(scene))
                {
                    return true;
                }

                // 저장하지 못했으면 메모리의 지정도 되돌려, 창이 디스크와 다른 계획을 "쓰는 중"으로 보이지 않게 한다.
                planProperty.objectReferenceValue = previous;
                data.ApplyModifiedPropertiesWithoutUndo();
                return false;
            }
            finally
            {
                if (!wasLoaded)
                {
                    // 원래 언로드 상태로 Hierarchy에 있었으면 언로드만, 없었으면 목록에서도 뺀다.
                    EditorSceneManager.CloseScene(scene, !wasInHierarchy);
                }
            }
        }

        private static T FindInScene<T>(Scene scene) where T : Component
        {
            return scene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<T>(true))
                .FirstOrDefault(component => component != null);
        }

        // ---------- 내부 ----------

        private static float ClampSeconds(float seconds)
        {
            // 시각·간격은 0 미만이 의미가 없어 0으로, NaN도 0으로 자른다.
            return float.IsNaN(seconds) ? 0f : Mathf.Clamp(seconds, 0f, MaxSeconds);
        }

        private static RoundWavesAsset CreateRoundWaves(MatchPlanAsset plan, int roundIndex, int entranceCount)
        {
            var waves = ScriptableObject.CreateInstance<RoundWavesAsset>();
            AssetDatabase.CreateAsset(waves, AssetDatabase.GenerateUniqueAssetPath(RoundWavesPath(plan, roundIndex)));
            var data = new SerializedObject(waves);
            data.FindProperty("duration").floatValue = DefaultDuration;
            data.FindProperty("entranceCount").intValue = Mathf.Clamp(entranceCount, 1, MaxEntranceCount);
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(waves);
            return waves;
        }

        private static RoundWavesAsset FindReusableRoundWaves(MatchPlanAsset plan, int roundIndex)
        {
            var existing = AssetDatabase.LoadAssetAtPath<RoundWavesAsset>(RoundWavesPath(plan, roundIndex));
            if (existing == null || GetWaveCount(existing) > 0 || FindUsers(existing).Count > 0)
            {
                return null;
            }

            return existing;
        }

        private static string RoundWavesPath(MatchPlanAsset plan, int roundIndex)
        {
            var folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(plan))?.Replace('\\', '/');
            return $"{folder}/{plan.name}_Round{roundIndex + 1}.asset";
        }

        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !(folder == "Assets" || folder.StartsWith("Assets/", StringComparison.Ordinal)))
            {
                throw new ArgumentException($"Assets 아래 폴더가 아니다: {folder}", nameof(folder));
            }

            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static bool Move(SerializedObject data, SerializedProperty array, int index, int offset)
        {
            var target = index + offset;
            if (index < 0 || index >= array.arraySize || target < 0 || target >= array.arraySize || offset == 0)
            {
                return false;
            }

            array.MoveArrayElement(index, target);
            data.ApplyModifiedProperties();
            return true;
        }

        private static SerializedProperty Round(SerializedObject plan, int roundIndex)
        {
            return plan.FindProperty("rounds").GetArrayElementAtIndex(roundIndex);
        }

        private static SerializedProperty Bosses(SerializedObject plan, int roundIndex)
        {
            return Round(plan, roundIndex).FindPropertyRelative("bosses");
        }

        private static SerializedProperty Wave(SerializedObject round, int waveIndex)
        {
            return round.FindProperty("waves").GetArrayElementAtIndex(waveIndex);
        }

        private static SerializedProperty Entries(SerializedObject round, int waveIndex)
        {
            return Wave(round, waveIndex).FindPropertyRelative("entries");
        }

        private static SerializedProperty Entry(SerializedObject round, int waveIndex, int entryIndex)
        {
            return Entries(round, waveIndex).GetArrayElementAtIndex(entryIndex);
        }
    }

    /// <summary>
    /// 창에 표시할 문제 하나. 번호는 직렬화 배열 기준(0부터)이고, 해당 없는 칸은 -1이다.
    /// IsError가 false이면 경고(게임은 돌지만 의도와 다를 수 있음)다.
    /// </summary>
    internal readonly struct PlanProblem
    {
        public int Round { get; }
        public int Wave { get; }
        public int Entry { get; }
        public int Boss { get; }
        public string Message { get; }
        public bool IsError { get; }

        public PlanProblem(int round, int wave, int entry, int boss, string message, bool isError)
        {
            Round = round;
            Wave = wave;
            Entry = entry;
            Boss = boss;
            Message = message;
            IsError = isError;
        }
    }
}
