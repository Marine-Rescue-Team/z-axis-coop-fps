using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Data;
using Game.Maps.Editor;
using Game.MatchFlow;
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
    /// </para>
    /// </summary>
    internal static class WavePlanEditing
    {
        /// <summary>새 계획과 라운드 웨이브 구성을 만드는 폴더. 기존 계획(MatchPlanPlaceholder)과 같은 곳이다.</summary>
        internal const string WavesFolder = "Assets/Game/Data/Waves";

        /// <summary>한 판 씬. 이 씬의 MatchRunner.plan이 게임에서 쓰는 계획이다.</summary>
        internal const string MatchScenePath = "Assets/Game/Scenes/Match/Match.unity";

        /// <summary>새 계획의 라운드 수. 기획서의 한 판은 3라운드이고 마지막(3라운드)의 보스 구간이 최종전이다.</summary>
        internal const int DefaultRoundCount = 3;

        // 새 라운드의 기본 길이. 기획서의 라운드 일반 구간 "약 4분".
        private const float DefaultDuration = 240f;

        // 새 웨이브를 마지막 웨이브보다 이만큼 늦게 둔다. 기획자가 바로 시각만 고치면 되도록 겹치지 않게 한다.
        private const float NewWaveGap = 30f;

        /// <summary>하역장 맵의 입구 수. 라운드 입구 수가 이와 다르면 경고한다(맵에 없는 입구 번호는 스폰되지 않는다).</summary>
        internal static int MapEntranceCount => LoadingDockLayout.Entrances.Length;

        // ---------- 판 계획 ----------

        /// <summary>
        /// 새 계획을 만든다. 파일 이름 규칙: 계획은 "{이름}.asset", 라운드 웨이브 구성은 "{이름}_Round{n}.asset"(n은 1부터).
        /// 같은 이름의 파일이 있으면 Unity 방식으로 뒤에 번호를 붙인 이름을 쓴다.
        /// </summary>
        internal static MatchPlanAsset CreatePlan(string folder, string planName, int roundCount = DefaultRoundCount)
        {
            if (string.IsNullOrWhiteSpace(planName))
            {
                throw new ArgumentException("계획 이름이 비어 있다.", nameof(planName));
            }

            if (roundCount < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(roundCount));
            }

            EnsureFolder(folder);
            var plan = ScriptableObject.CreateInstance<MatchPlanAsset>();
            var path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{planName.Trim()}.asset");
            AssetDatabase.CreateAsset(plan, path);
            for (var index = 0; index < roundCount; index++)
            {
                AddRound(plan);
            }

            AssetDatabase.SaveAssetIfDirty(plan);
            return plan;
        }

        /// <summary>계획 끝에 라운드를 하나 붙이고, 그 라운드용 새 웨이브 구성을 계획 옆에 만든다.</summary>
        internal static RoundWavesAsset AddRound(MatchPlanAsset plan)
        {
            var data = new SerializedObject(plan);
            var rounds = data.FindProperty("rounds");
            var index = rounds.arraySize;
            var waves = CreateRoundWaves(plan, index);
            rounds.arraySize = index + 1;
            var round = rounds.GetArrayElementAtIndex(index);
            round.FindPropertyRelative("waves").objectReferenceValue = waves;
            round.FindPropertyRelative("bosses").arraySize = 0;
            data.ApplyModifiedProperties();
            return waves;
        }

        /// <summary>
        /// 라운드를 계획에서 뺀다. 웨이브 구성 파일은 다른 계획이 쓸 수 있어 지우지 않는다.
        /// 빠진 라운드의 웨이브 구성을 돌려준다(창이 파일을 지울지 물어볼 때 쓴다).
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

        /// <summary>
        /// 라운드의 웨이브 구성을 복사해 이 라운드만 쓰는 새 파일로 바꾼다.
        /// 한 구성표를 여러 라운드가 함께 쓰면(임시 계획처럼) 한 라운드를 고칠 때 다른 라운드도 바뀌기 때문이다.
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

        /// <summary>웨이브 구성이 비어 있는 라운드에 새 웨이브 구성 파일을 만들어 넣는다.</summary>
        internal static RoundWavesAsset CreateRoundWavesFor(MatchPlanAsset plan, int roundIndex)
        {
            var waves = CreateRoundWaves(plan, roundIndex);
            SetRoundWaves(plan, roundIndex, waves);
            return waves;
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

        /// <summary>계획 안에서 이 웨이브 구성을 쓰는 라운드 번호들(0부터).</summary>
        internal static List<int> RoundsUsing(MatchPlanAsset plan, RoundWavesAsset waves)
        {
            var result = new List<int>();
            for (var index = 0; index < plan.RoundCount; index++)
            {
                if (waves != null && plan.GetWaves(index) == waves)
                {
                    result.Add(index);
                }
            }

            return result;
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
            data.ApplyModifiedProperties();
            SetBoss(plan, roundIndex, index, enemy, entrance);
            return index;
        }

        internal static void SetBoss(MatchPlanAsset plan, int roundIndex, int bossIndex, EnemyTypeAsset enemy, int entrance)
        {
            var data = new SerializedObject(plan);
            var boss = Bosses(data, roundIndex).GetArrayElementAtIndex(bossIndex);
            boss.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            boss.FindPropertyRelative("entrance").intValue = entrance;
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

        internal static void SetRoundSettings(RoundWavesAsset round, float duration, int entranceCount)
        {
            var data = new SerializedObject(round);
            data.FindProperty("duration").floatValue = duration;
            data.FindProperty("entranceCount").intValue = entranceCount;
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
            added.FindPropertyRelative("startTime").floatValue = startTime;
            var addedEntries = added.FindPropertyRelative("entries");
            addedEntries.arraySize = 1;
            WriteEntry(addedEntries.GetArrayElementAtIndex(0), enemy, WaveSpawnEntry.AllEntrances, 1, 0f, 0f);
            data.ApplyModifiedProperties();
            return index;
        }

        internal static void SetWave(RoundWavesAsset round, int waveIndex, string name, float startTime)
        {
            var data = new SerializedObject(round);
            var wave = Wave(data, waveIndex);
            wave.FindPropertyRelative("name").stringValue = name;
            wave.FindPropertyRelative("startTime").floatValue = startTime;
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
            var entry = Entries(new SerializedObject(round), waveIndex).GetArrayElementAtIndex(entryIndex);
            return (entry.FindPropertyRelative("enemy").objectReferenceValue as EnemyTypeAsset,
                entry.FindPropertyRelative("entrance").intValue,
                entry.FindPropertyRelative("count").intValue,
                entry.FindPropertyRelative("interval").floatValue,
                entry.FindPropertyRelative("startDelay").floatValue);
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
                WriteEntry(entries.GetArrayElementAtIndex(0), null, WaveSpawnEntry.AllEntrances, 1, 0f, 0f);
            }
            else
            {
                entries.InsertArrayElementAtIndex(index - 1);
            }

            data.ApplyModifiedProperties();
            return index;
        }

        internal static void SetEntry(RoundWavesAsset round, int waveIndex, int entryIndex, EnemyTypeAsset enemy,
            int entrance, int count, float interval, float startDelay)
        {
            var data = new SerializedObject(round);
            WriteEntry(Entries(data, waveIndex).GetArrayElementAtIndex(entryIndex), enemy, entrance, count, interval, startDelay);
            data.ApplyModifiedProperties();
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
        /// 계획 전체의 문제. 라운드 웨이브 구성의 Validate(), 계획의 ToRounds()가 막는 문제,
        /// 툴이 더 보는 것(입구 수가 맵과 다름, 보스 입구가 라운드 입구 수를 넘음)을 모은다. 문제가 있어도 저장은 된다.
        /// </summary>
        internal static List<PlanProblem> CollectProblems(MatchPlanAsset plan, int mapEntranceCount)
        {
            var problems = new List<PlanProblem>();
            try
            {
                plan.ToRounds();
            }
            catch (ArgumentException exception)
            {
                // ToRounds는 첫 문제에서 멈추고 메시지에 라운드 번호를 적는다. 판이 라운드 진행 없이 시작되는 문제라 따로 표시한다.
                problems.Add(new PlanProblem(-1, -1, -1, -1, $"게임에서 계획을 읽을 수 없다: {exception.Message}", true));
            }

            for (var roundIndex = 0; roundIndex < plan.RoundCount; roundIndex++)
            {
                var waves = plan.GetWaves(roundIndex);
                if (waves == null)
                {
                    continue;
                }

                foreach (var problem in waves.Validate())
                {
                    problems.Add(new PlanProblem(roundIndex, problem.WaveIndex, problem.EntryIndex, -1, problem.Message, true));
                }

                var entranceCount = waves.EntranceCount;
                if (entranceCount != mapEntranceCount)
                {
                    problems.Add(new PlanProblem(roundIndex, -1, -1, -1,
                        $"라운드 입구 수({entranceCount})가 하역장 맵의 입구 수({mapEntranceCount})와 다르다.", false));
                }

                var bossCount = GetBossCount(plan, roundIndex);
                for (var bossIndex = 0; bossIndex < bossCount; bossIndex++)
                {
                    var boss = GetBoss(plan, roundIndex, bossIndex);
                    if (boss.Enemy == null)
                    {
                        problems.Add(new PlanProblem(roundIndex, -1, -1, bossIndex, "보스의 적 종류가 비어 있다.", true));
                    }

                    if (boss.Entrance >= entranceCount)
                    {
                        problems.Add(new PlanProblem(roundIndex, -1, -1, bossIndex, "보스 입구 번호가 라운드 입구 수를 넘는다.", true));
                    }
                }
            }

            return problems;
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
                var runner = FindRunner(scene);
                return runner != null ? runner.Plan : null;
            }

            if (!File.Exists(scenePath))
            {
                return null;
            }

            var guid = ParseRunnerPlanGuid(File.ReadAllText(scenePath));
            return string.IsNullOrEmpty(guid)
                ? null
                : AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(AssetDatabase.GUIDToAssetPath(guid));
        }

        /// <summary>씬 YAML에서 MatchRunner 컴포넌트의 plan 참조 GUID를 찾는다. 없거나 비어 있으면 null.</summary>
        internal static string ParseRunnerPlanGuid(string sceneYaml)
        {
            // 문서는 "--- !u!" 로 나뉜다. MatchRunner 문서 안의 "plan:" 줄만 본다.
            foreach (var document in sceneYaml.Split(new[] { "--- !u!" }, StringSplitOptions.None))
            {
                if (!document.Contains("Game.MatchFlow.MatchRunner"))
                {
                    continue;
                }

                var match = Regex.Match(document, @"^\s*plan:\s*\{[^}]*guid:\s*([0-9a-fA-F]+)", RegexOptions.Multiline);
                return match.Success ? match.Groups[1].Value : null;
            }

            return null;
        }

        /// <summary>
        /// Match 씬의 MatchRunner에 계획을 지정하고 씬을 저장한다. 씬이 닫혀 있으면 추가로 열었다가 저장 후 닫는다.
        /// 씬 파일을 바꾸므로 창에서는 버튼을 누를 때만 부른다. 플레이 중에는 할 수 없다.
        /// </summary>
        internal static void AssignToMatchScene(MatchPlanAsset plan, string scenePath = MatchScenePath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("플레이 중에는 Match 씬을 바꿀 수 없다.");
            }

            var scene = SceneManager.GetSceneByPath(scenePath);
            var openedHere = !(scene.IsValid() && scene.isLoaded);
            if (openedHere)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            }

            try
            {
                var runner = FindRunner(scene);
                if (runner == null)
                {
                    throw new InvalidOperationException($"{scenePath}에 MatchRunner가 없다.");
                }

                var data = new SerializedObject(runner);
                data.FindProperty("plan").objectReferenceValue = plan;
                data.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (openedHere)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static MatchRunner FindRunner(Scene scene)
        {
            return scene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<MatchRunner>(true))
                .FirstOrDefault(runner => runner != null);
        }

        // ---------- 내부 ----------

        private static RoundWavesAsset CreateRoundWaves(MatchPlanAsset plan, int roundIndex)
        {
            var waves = ScriptableObject.CreateInstance<RoundWavesAsset>();
            AssetDatabase.CreateAsset(waves, AssetDatabase.GenerateUniqueAssetPath(RoundWavesPath(plan, roundIndex)));
            var data = new SerializedObject(waves);
            data.FindProperty("duration").floatValue = DefaultDuration;
            data.FindProperty("entranceCount").intValue = MapEntranceCount;
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(waves);
            return waves;
        }

        private static string RoundWavesPath(MatchPlanAsset plan, int roundIndex)
        {
            var folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(plan))?.Replace('\\', '/');
            return $"{folder}/{plan.name}_Round{roundIndex + 1}.asset";
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static void WriteEntry(SerializedProperty entry, EnemyTypeAsset enemy, int entrance, int count,
            float interval, float startDelay)
        {
            entry.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            entry.FindPropertyRelative("entrance").intValue = entrance;
            entry.FindPropertyRelative("count").intValue = count;
            entry.FindPropertyRelative("interval").floatValue = interval;
            entry.FindPropertyRelative("startDelay").floatValue = startDelay;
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
