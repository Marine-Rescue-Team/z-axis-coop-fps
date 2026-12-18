using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Data;
using UnityEditor;
using UnityEngine;

namespace Game.WaveTool.Editor
{
    /// <summary>
    /// 웨이브 툴(#203). 기획자가 한 판 계획(MatchPlanAsset)의 라운드별 웨이브(시작 시각, 적 종류와 수, 입구)와 보스를 편성하는 창.
    /// <para>
    /// IMGUI로 만든 이유: 웨이브와 행 수가 편집할 때마다 바뀌는 표라 매 프레임 데이터에서 다시 그리는 쪽이 단순하고,
    /// UXML·USS 파일 없이 코드 한 곳에 모인다. 프로젝트에 UI Toolkit 에디터 코드가 없어 새 방식을 들이지 않는다.
    /// </para>
    /// <para>
    /// 값은 모두 WavePlanEditing(SerializedObject)으로 고친다. 그래서 실행 취소(Ctrl+Z)가 되고, 저장은 저장 버튼이나 Ctrl+S다.
    /// 행 추가·삭제처럼 배열 길이가 바뀌는 연산은 그리기가 끝난 뒤에 실행한다(그리는 도중 번호가 밀리지 않게).
    /// </para>
    /// </summary>
    internal sealed class WaveToolWindow : EditorWindow
    {
        private static readonly float[] BucketChoices = { 10f, 15f, 30f, 60f };
        private static readonly string[] BucketLabels = { "10초", "15초", "30초", "60초" };
        private static readonly string[] PlayerLabels = { "1명", "2명", "3명" };

        private const float EnemyWidth = 170f;
        private const float EntranceWidth = 80f;
        private const float NumberWidth = 56f;
        private const float SmallButtonWidth = 24f;
        private const float SummaryWidth = 360f;

        [SerializeField] private MatchPlanAsset plan;
        [SerializeField] private int roundIndex;
        [SerializeField] private string newPlanName = "MatchPlan";
        [SerializeField] private int bucketChoice = 2;
        [SerializeField] private int summaryPlayers = PlayerCountScaling.FullPlayerCount;
        [SerializeField] private bool showProblems = true;

        private Vector2 editScroll;
        private Vector2 summaryScroll;
        private Vector2 problemScroll;
        private EnemyTypeAsset[] enemies = Array.Empty<EnemyTypeAsset>();
        private string[] enemyOptions = Array.Empty<string>();
        private MatchPlanAsset matchScenePlan;
        private readonly HashSet<int> collapsedWaves = new HashSet<int>();

        // 배열 길이를 바꾸는 연산. 그리기가 끝난 뒤 한 번 실행한다.
        private Action pending;

        [MenuItem("Game/Tools/웨이브 편성")]
        private static void Open()
        {
            GetWindow<WaveToolWindow>("웨이브 편성").Show();
        }

        private void OnEnable()
        {
            minSize = new Vector2(900f, 400f);
            RefreshEnemies();
            RefreshMatchScenePlan();
            Undo.undoRedoPerformed += Repaint;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;
        }

        private void OnFocus()
        {
            RefreshMatchScenePlan();
        }

        private void OnProjectChange()
        {
            RefreshEnemies();
            RefreshMatchScenePlan();
            Repaint();
        }

        private void OnHierarchyChange()
        {
            RefreshMatchScenePlan();
            Repaint();
        }

        private void OnGUI()
        {
            DrawPlanBar();
            if (plan == null)
            {
                EditorGUILayout.HelpBox(
                    "편성할 한 판 계획을 위에서 고르거나 새로 만드세요.\n" +
                    "새 계획은 Data/Waves 폴더에 계획 파일과 라운드별 웨이브 구성 파일(이름_Round1…3)로 만들어집니다.",
                    MessageType.Info);
                RunPending();
                return;
            }

            var problems = WavePlanEditing.CollectProblems(plan, WavePlanEditing.MapEntranceCount);
            DrawProblemList(problems);
            DrawRoundTabs();
            if (plan.RoundCount > 0)
            {
                roundIndex = Mathf.Clamp(roundIndex, 0, plan.RoundCount - 1);
                EditorGUILayout.BeginHorizontal();
                editScroll = EditorGUILayout.BeginScrollView(editScroll);
                DrawRound(problems.Where(problem => problem.Round == roundIndex).ToList());
                EditorGUILayout.EndScrollView();
                summaryScroll = EditorGUILayout.BeginScrollView(summaryScroll, GUILayout.Width(SummaryWidth));
                DrawSummary();
                EditorGUILayout.EndScrollView();
                EditorGUILayout.EndHorizontal();
            }

            RunPending();
        }

        // ---------- 계획 고르기·만들기·Match 씬 ----------

        private void DrawPlanBar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            EditorGUILayout.LabelField("한 판 계획", GUILayout.Width(70f));
            var picked = (MatchPlanAsset)EditorGUILayout.ObjectField(plan, typeof(MatchPlanAsset), false, GUILayout.Width(260f));
            if (picked != plan)
            {
                plan = picked;
                roundIndex = 0;
                collapsedWaves.Clear();
            }

            using (new EditorGUI.DisabledScope(plan == null))
            {
                if (GUILayout.Button("저장", EditorStyles.toolbarButton, GUILayout.Width(50f)))
                {
                    SavePlan();
                }
            }

            GUILayout.Space(16f);
            newPlanName = EditorGUILayout.TextField(newPlanName, GUILayout.Width(160f));
            if (GUILayout.Button($"새 계획 만들기 ({WavePlanEditing.DefaultRoundCount}라운드)", EditorStyles.toolbarButton,
                    GUILayout.Width(170f)))
            {
                var name = newPlanName;
                pending = () =>
                {
                    plan = WavePlanEditing.CreatePlan(WavePlanEditing.WavesFolder, name);
                    roundIndex = 0;
                    collapsedWaves.Clear();
                    EditorGUIUtility.PingObject(plan);
                };
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            var sceneLabel = matchScenePlan != null ? matchScenePlan.name : "(지정 안 됨)";
            EditorGUILayout.LabelField($"Match 씬이 쓰는 계획: {sceneLabel}", EditorStyles.boldLabel, GUILayout.Width(360f));
            using (new EditorGUI.DisabledScope(plan == null || plan == matchScenePlan || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("이 계획을 Match 씬에 지정", GUILayout.Width(180f)))
                {
                    pending = AssignToMatchScene;
                }
            }

            if (plan != null && plan == matchScenePlan)
            {
                EditorGUILayout.LabelField("게임에서 이 계획을 씁니다.", EditorStyles.miniLabel);
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            if (plan != null)
            {
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.LabelField("메모 (게임에는 쓰지 않음)", EditorStyles.miniLabel);
                var note = EditorGUILayout.TextArea(WavePlanEditing.GetNote(plan), GUILayout.MinHeight(32f));
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetNote(plan, note);
                }
            }
        }

        private void AssignToMatchScene()
        {
            if (!EditorUtility.DisplayDialog("Match 씬에 지정",
                    $"Match 씬의 계획을 '{plan.name}'(으)로 바꾸고 씬 파일을 저장합니다.\n" +
                    "Match 씬이 열려 있고 저장하지 않은 다른 변경이 있으면 함께 저장됩니다.", "지정", "취소"))
            {
                return;
            }

            SavePlan();
            WavePlanEditing.AssignToMatchScene(plan);
            RefreshMatchScenePlan();
        }

        private void SavePlan()
        {
            AssetDatabase.SaveAssetIfDirty(plan);
            for (var index = 0; index < plan.RoundCount; index++)
            {
                var waves = plan.GetWaves(index);
                if (waves != null)
                {
                    AssetDatabase.SaveAssetIfDirty(waves);
                }
            }
        }

        // ---------- 문제 목록 ----------

        private void DrawProblemList(List<PlanProblem> problems)
        {
            var errors = problems.Count(problem => problem.IsError);
            var warnings = problems.Count - errors;
            if (problems.Count == 0)
            {
                EditorGUILayout.HelpBox("문제 없음. 게임에서 이 편성 그대로 나옵니다.", MessageType.None);
                return;
            }

            showProblems = EditorGUILayout.Foldout(showProblems, $"문제 {errors}개, 경고 {warnings}개 (문제가 있어도 저장은 됩니다)", true);
            if (!showProblems)
            {
                return;
            }

            // 문제가 많아도 편집 화면을 밀어내지 않게 높이를 묶는다.
            problemScroll = EditorGUILayout.BeginScrollView(problemScroll, GUILayout.MaxHeight(140f));
            foreach (var problem in problems)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.HelpBox($"{Where(problem)} {problem.Message}", problem.IsError ? MessageType.Error : MessageType.Warning);
                if (problem.Round >= 0 && GUILayout.Button("보기", GUILayout.Width(44f), GUILayout.Height(38f)))
                {
                    roundIndex = problem.Round;
                    collapsedWaves.Remove(problem.Wave);
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndScrollView();
        }

        private string Where(PlanProblem problem)
        {
            if (problem.Round < 0)
            {
                return "[계획]";
            }

            var text = WaveToolText.RoundLabel(problem.Round, plan.RoundCount);
            if (problem.Boss >= 0)
            {
                text += $" 보스 {problem.Boss + 1}";
            }

            if (problem.Wave >= 0)
            {
                text += $" / {WaveName(plan.GetWaves(problem.Round), problem.Wave)}";
            }

            if (problem.Entry >= 0)
            {
                text += $" / {problem.Entry + 1}행";
            }

            return $"[{text}]";
        }

        private static string WaveName(RoundWavesAsset waves, int waveIndex)
        {
            if (waves == null || waveIndex >= WavePlanEditing.GetWaveCount(waves))
            {
                return $"웨이브 {waveIndex + 1}";
            }

            var name = WavePlanEditing.GetWave(waves, waveIndex).Name;
            return string.IsNullOrWhiteSpace(name) ? $"웨이브 {waveIndex + 1}" : name;
        }

        // ---------- 라운드 탭 ----------

        private void DrawRoundTabs()
        {
            EditorGUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            var count = plan.RoundCount;
            if (count > 0)
            {
                var labels = Enumerable.Range(0, count).Select(index => WaveToolText.RoundLabel(index, count)).ToArray();
                var selected = GUILayout.Toolbar(Mathf.Clamp(roundIndex, 0, count - 1), labels, GUILayout.Height(24f));
                if (selected != roundIndex)
                {
                    roundIndex = selected;
                    collapsedWaves.Clear();
                }
            }
            else
            {
                EditorGUILayout.LabelField("라운드가 없습니다. 라운드를 추가하세요.");
            }

            if (GUILayout.Button("라운드 추가", GUILayout.Width(80f), GUILayout.Height(24f)))
            {
                pending = () =>
                {
                    WavePlanEditing.AddRound(plan);
                    roundIndex = plan.RoundCount - 1;
                };
            }

            using (new EditorGUI.DisabledScope(count == 0))
            {
                if (GUILayout.Button("◀", GUILayout.Width(28f), GUILayout.Height(24f)))
                {
                    var index = roundIndex;
                    pending = () =>
                    {
                        if (WavePlanEditing.MoveRound(plan, index, -1))
                        {
                            roundIndex = index - 1;
                        }
                    };
                }

                if (GUILayout.Button("▶", GUILayout.Width(28f), GUILayout.Height(24f)))
                {
                    var index = roundIndex;
                    pending = () =>
                    {
                        if (WavePlanEditing.MoveRound(plan, index, 1))
                        {
                            roundIndex = index + 1;
                        }
                    };
                }

                if (GUILayout.Button("라운드 삭제", GUILayout.Width(80f), GUILayout.Height(24f)))
                {
                    var index = roundIndex;
                    pending = () =>
                    {
                        if (EditorUtility.DisplayDialog("라운드 삭제",
                                $"{index + 1}라운드를 계획에서 뺍니다. 웨이브 구성 파일은 지우지 않고 남겨 둡니다(Ctrl+Z로 되돌릴 수 있음).",
                                "삭제", "취소"))
                        {
                            WavePlanEditing.RemoveRound(plan, index);
                            roundIndex = Mathf.Max(0, index - 1);
                        }
                    };
                }
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("마지막 라운드의 보스 구간이 최종전입니다. 라운드는 일반 구간(웨이브) → 보스 구간 순서로 진행됩니다.",
                EditorStyles.miniLabel);
        }

        // ---------- 라운드 편집 ----------

        private void DrawRound(List<PlanProblem> problems)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("웨이브 구성 파일", GUILayout.Width(100f));
            var waves = plan.GetWaves(roundIndex);
            var pickedWaves = (RoundWavesAsset)EditorGUILayout.ObjectField(waves, typeof(RoundWavesAsset), false);
            if (pickedWaves != waves)
            {
                WavePlanEditing.SetRoundWaves(plan, roundIndex, pickedWaves);
                waves = pickedWaves;
            }

            if (waves == null && GUILayout.Button("새로 만들기", GUILayout.Width(80f)))
            {
                var index = roundIndex;
                pending = () => WavePlanEditing.CreateRoundWavesFor(plan, index);
            }

            EditorGUILayout.EndHorizontal();

            if (waves != null)
            {
                var sharing = WavePlanEditing.RoundsUsing(plan, waves);
                if (sharing.Count > 1)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.HelpBox(
                        $"이 웨이브 구성은 {string.Join(", ", sharing.Select(index => $"{index + 1}라운드"))}가 함께 씁니다. " +
                        "고치면 모두 바뀝니다.", MessageType.Warning);
                    if (GUILayout.Button("이 라운드 전용\n복사본 만들기", GUILayout.Width(110f), GUILayout.Height(38f)))
                    {
                        var index = roundIndex;
                        pending = () => WavePlanEditing.MakeRoundWavesUnique(plan, index);
                    }

                    EditorGUILayout.EndHorizontal();
                }
            }

            foreach (var problem in problems.Where(problem => problem.Wave < 0 && problem.Boss < 0))
            {
                EditorGUILayout.HelpBox(problem.Message, problem.IsError ? MessageType.Error : MessageType.Warning);
            }

            var entranceCount = waves != null ? waves.EntranceCount : WavePlanEditing.MapEntranceCount;
            if (waves != null)
            {
                DrawRoundSettings(waves);
            }

            EditorGUILayout.Space(6f);
            DrawBosses(entranceCount, problems);
            if (waves == null)
            {
                return;
            }

            EditorGUILayout.Space(6f);
            DrawWaves(waves, problems);
        }

        private static void DrawRoundSettings(RoundWavesAsset waves)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.LabelField("일반 구간 길이(초)", GUILayout.Width(110f));
            var duration = EditorGUILayout.FloatField(WavePlanEditing.GetDuration(waves), GUILayout.Width(NumberWidth));
            EditorGUILayout.LabelField(WaveToolText.FormatTime(duration), GUILayout.Width(56f));
            GUILayout.Space(16f);
            EditorGUILayout.LabelField("입구 수", GUILayout.Width(44f));
            var entrances = EditorGUILayout.IntField(waves.EntranceCount, GUILayout.Width(36f));
            var map = WavePlanEditing.MapEntranceCount;
            EditorGUILayout.LabelField(entrances == map ? $"(하역장 맵: {map})" : $"(하역장 맵은 {map}개입니다)",
                entrances == map ? EditorStyles.miniLabel : EditorStyles.boldLabel);
            if (EditorGUI.EndChangeCheck())
            {
                WavePlanEditing.SetRoundSettings(waves, Mathf.Max(0.01f, duration), Mathf.Max(1, entrances));
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawBosses(int entranceCount, List<PlanProblem> problems)
        {
            EditorGUILayout.LabelField(roundIndex == plan.RoundCount - 1 ? "보스 (최종전, 위에서부터 나옴)" : "보스 (일반 적이 다 나온 뒤, 위에서부터 나옴)",
                EditorStyles.boldLabel);
            var count = WavePlanEditing.GetBossCount(plan, roundIndex);
            for (var bossIndex = 0; bossIndex < count; bossIndex++)
            {
                var boss = WavePlanEditing.GetBoss(plan, roundIndex, bossIndex);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"{bossIndex + 1}", GUILayout.Width(20f));
                EditorGUI.BeginChangeCheck();
                var enemy = EnemyPopup(boss.Enemy);
                var entrance = EntrancePopup(boss.Entrance, entranceCount, false);
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetBoss(plan, roundIndex, bossIndex, enemy, entrance);
                }

                var index = bossIndex;
                var round = roundIndex;
                if (SmallButton("▲", "위로"))
                {
                    pending = () => WavePlanEditing.MoveBoss(plan, round, index, -1);
                }

                if (SmallButton("▼", "아래로"))
                {
                    pending = () => WavePlanEditing.MoveBoss(plan, round, index, 1);
                }

                if (SmallButton("×", "삭제"))
                {
                    pending = () => WavePlanEditing.RemoveBoss(plan, round, index);
                }

                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
                foreach (var problem in problems.Where(problem => problem.Boss == bossIndex))
                {
                    EditorGUILayout.HelpBox(problem.Message, problem.IsError ? MessageType.Error : MessageType.Warning);
                }
            }

            if (GUILayout.Button("보스 추가", GUILayout.Width(80f)))
            {
                var round = roundIndex;
                pending = () => WavePlanEditing.AddBoss(plan, round, null, 0);
            }
        }

        private void DrawWaves(RoundWavesAsset waves, List<PlanProblem> problems)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("웨이브", EditorStyles.boldLabel, GUILayout.Width(60f));
            if (GUILayout.Button("웨이브 추가", GUILayout.Width(80f)))
            {
                pending = () => WavePlanEditing.AddWave(waves);
            }

            if (GUILayout.Button("시작 시각순 정렬", GUILayout.Width(110f)))
            {
                pending = () =>
                {
                    WavePlanEditing.SortWavesByStartTime(waves);
                    collapsedWaves.Clear();
                };
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("시각은 초로 입력합니다(옆에 분:초). 입구 \"돌아가며\"는 그 행의 적을 1번 → 2번 → 3번 입구 순서로 나눕니다.",
                EditorStyles.miniLabel);

            var waveCount = WavePlanEditing.GetWaveCount(waves);
            for (var waveIndex = 0; waveIndex < waveCount; waveIndex++)
            {
                DrawWave(waves, waveIndex, problems);
            }
        }

        private void DrawWave(RoundWavesAsset waves, int waveIndex, List<PlanProblem> problems)
        {
            var wave = WavePlanEditing.GetWave(waves, waveIndex);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            var expanded = !collapsedWaves.Contains(waveIndex);
            var nowExpanded = EditorGUILayout.Foldout(expanded, $"{waveIndex + 1}", true);
            if (nowExpanded != expanded)
            {
                if (nowExpanded)
                {
                    collapsedWaves.Remove(waveIndex);
                }
                else
                {
                    collapsedWaves.Add(waveIndex);
                }
            }

            EditorGUI.BeginChangeCheck();
            var name = EditorGUILayout.TextField(wave.Name, GUILayout.Width(180f));
            EditorGUILayout.LabelField("시작(초)", GUILayout.Width(50f));
            var startTime = EditorGUILayout.FloatField(wave.StartTime, GUILayout.Width(NumberWidth));
            if (EditorGUI.EndChangeCheck())
            {
                WavePlanEditing.SetWave(waves, waveIndex, name, Mathf.Max(0f, startTime));
            }

            EditorGUILayout.LabelField(WaveToolText.FormatTime(startTime), GUILayout.Width(52f));
            GUILayout.FlexibleSpace();
            var index = waveIndex;
            if (GUILayout.Button("웨이브 복제", GUILayout.Width(76f)))
            {
                pending = () => WavePlanEditing.DuplicateWave(waves, index);
            }

            if (SmallButton("▲", "웨이브를 위로"))
            {
                pending = () => WavePlanEditing.MoveWave(waves, index, -1);
            }

            if (SmallButton("▼", "웨이브를 아래로"))
            {
                pending = () => WavePlanEditing.MoveWave(waves, index, 1);
            }

            if (SmallButton("×", "웨이브 삭제(Ctrl+Z로 되돌림)"))
            {
                pending = () =>
                {
                    WavePlanEditing.RemoveWave(waves, index);
                    collapsedWaves.Clear();
                };
            }

            EditorGUILayout.EndHorizontal();

            foreach (var problem in problems.Where(problem => problem.Wave == waveIndex && problem.Entry < 0))
            {
                EditorGUILayout.HelpBox(problem.Message, problem.IsError ? MessageType.Error : MessageType.Warning);
            }

            if (nowExpanded)
            {
                DrawEntryHeader();
                var entryCount = WavePlanEditing.GetEntryCount(waves, waveIndex);
                for (var entryIndex = 0; entryIndex < entryCount; entryIndex++)
                {
                    DrawEntry(waves, waveIndex, entryIndex, wave.StartTime, problems);
                }

                if (GUILayout.Button("행 추가", GUILayout.Width(60f)))
                {
                    pending = () => WavePlanEditing.AddEntry(waves, index);
                }
            }

            EditorGUILayout.EndVertical();
        }

        private static void DrawEntryHeader()
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(24f);
            EditorGUILayout.LabelField("적 종류", EditorStyles.miniBoldLabel, GUILayout.Width(EnemyWidth));
            EditorGUILayout.LabelField("입구", EditorStyles.miniBoldLabel, GUILayout.Width(EntranceWidth));
            EditorGUILayout.LabelField("수", EditorStyles.miniBoldLabel, GUILayout.Width(NumberWidth));
            EditorGUILayout.LabelField("간격(초)", EditorStyles.miniBoldLabel, GUILayout.Width(NumberWidth));
            EditorGUILayout.LabelField("첫 지연(초)", EditorStyles.miniBoldLabel, GUILayout.Width(NumberWidth + 8f));
            EditorGUILayout.LabelField("나오는 시각", EditorStyles.miniBoldLabel, GUILayout.Width(100f));
            EditorGUILayout.EndHorizontal();
        }

        private void DrawEntry(RoundWavesAsset waves, int waveIndex, int entryIndex, float waveStart,
            List<PlanProblem> problems)
        {
            var entry = WavePlanEditing.GetEntry(waves, waveIndex, entryIndex);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"{entryIndex + 1}", GUILayout.Width(20f));
            EditorGUI.BeginChangeCheck();
            var enemy = EnemyPopup(entry.Enemy);
            var entrance = EntrancePopup(entry.Entrance, waves.EntranceCount, true);
            var count = Mathf.Max(1, EditorGUILayout.IntField(entry.Count, GUILayout.Width(NumberWidth)));
            var interval = Mathf.Max(0f, EditorGUILayout.FloatField(entry.Interval, GUILayout.Width(NumberWidth)));
            var startDelay = Mathf.Max(0f, EditorGUILayout.FloatField(entry.StartDelay, GUILayout.Width(NumberWidth + 8f)));
            if (EditorGUI.EndChangeCheck())
            {
                WavePlanEditing.SetEntry(waves, waveIndex, entryIndex, enemy, entrance, count, interval, startDelay);
            }

            // 게임과 같은 계산: 첫 적 = 웨이브 시작 + 첫 지연, 마지막 적 = 첫 적 + 간격 × (수 - 1).
            var first = waveStart + startDelay;
            var last = first + interval * (count - 1);
            EditorGUILayout.LabelField(count > 1 && interval > 0f
                    ? $"{WaveToolText.FormatTime(first)} ~ {WaveToolText.FormatTime(last)}"
                    : WaveToolText.FormatTime(first),
                GUILayout.Width(100f));

            var wave = waveIndex;
            var index = entryIndex;
            if (SmallButton("▲", "행을 위로(같은 시각이면 위 행부터 나옴)"))
            {
                pending = () => WavePlanEditing.MoveEntry(waves, wave, index, -1);
            }

            if (SmallButton("▼", "행을 아래로"))
            {
                pending = () => WavePlanEditing.MoveEntry(waves, wave, index, 1);
            }

            // 에디터 글꼴에 복제 기호(⧉)가 없어 글자로 적는다.
            if (GUILayout.Button(new GUIContent("복제", "행 복제"), GUILayout.Width(40f)))
            {
                pending = () => WavePlanEditing.DuplicateEntry(waves, wave, index);
            }

            if (SmallButton("×", "행 삭제(Ctrl+Z로 되돌림)"))
            {
                pending = () => WavePlanEditing.RemoveEntry(waves, wave, index);
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            foreach (var problem in problems.Where(problem => problem.Wave == waveIndex && problem.Entry == entryIndex))
            {
                EditorGUILayout.HelpBox(problem.Message, problem.IsError ? MessageType.Error : MessageType.Warning);
            }
        }

        // ---------- 요약 ----------

        private void DrawSummary()
        {
            EditorGUILayout.LabelField($"요약: {WaveToolText.RoundLabel(roundIndex, plan.RoundCount)} 일반 구간", EditorStyles.boldLabel);
            var waves = plan.GetWaves(roundIndex);
            if (waves == null)
            {
                EditorGUILayout.HelpBox("웨이브 구성이 비어 있습니다.", MessageType.None);
                return;
            }

            RoundWaveDefinition definition;
            try
            {
                definition = waves.ToDefinition();
            }
            catch (ArgumentException exception)
            {
                EditorGUILayout.HelpBox($"요약을 만들 수 없습니다. 위의 문제를 먼저 고치세요.\n{exception.Message}", MessageType.Warning);
                return;
            }

            var bucket = BucketChoices[Mathf.Clamp(bucketChoice, 0, BucketChoices.Length - 1)];
            var byPlayers = Enumerable.Range(1, PlayerCountScaling.FullPlayerCount)
                .Select(players => WaveSummary.ForPlayers(definition, players, bucket))
                .ToArray();

            EditorGUILayout.LabelField("적 종류별 수 (판 시작 인원 보정 적용)", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("적 종류", EditorStyles.miniBoldLabel, GUILayout.Width(150f));
            foreach (var label in PlayerLabels)
            {
                EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel, GUILayout.Width(50f));
            }

            EditorGUILayout.EndHorizontal();
            foreach (var (enemyId, _) in byPlayers[PlayerCountScaling.FullPlayerCount - 1].CountsByEnemy)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(EnemyLabel(enemyId), GUILayout.Width(150f));
                foreach (var summary in byPlayers)
                {
                    var count = summary.CountsByEnemy.FirstOrDefault(item => item.EnemyId == enemyId).Count;
                    EditorGUILayout.LabelField(count.ToString(), GUILayout.Width(50f));
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("합계", EditorStyles.boldLabel, GUILayout.Width(150f));
            foreach (var summary in byPlayers)
            {
                EditorGUILayout.LabelField(summary.Total.ToString(), EditorStyles.boldLabel, GUILayout.Width(50f));
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("2명 보정(0.75)은 기획 확인 전 임시 값입니다.", EditorStyles.miniLabel);

            EditorGUILayout.Space(8f);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("아래 수치 기준 인원", GUILayout.Width(110f));
            summaryPlayers = GUILayout.Toolbar(Mathf.Clamp(summaryPlayers, 1, PlayerCountScaling.FullPlayerCount) - 1, PlayerLabels) + 1;
            EditorGUILayout.EndHorizontal();
            var selected = byPlayers[summaryPlayers - 1];

            EditorGUILayout.LabelField("마지막 스폰",
                selected.LastSpawnTime.HasValue
                    ? $"{WaveToolText.FormatTime(selected.LastSpawnTime.Value)} (일반 구간 {WaveToolText.FormatTime(definition.Duration)})"
                    : "없음");

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("입구별 수", EditorStyles.miniBoldLabel);
            for (var entrance = 0; entrance < selected.CountsByEntrance.Count; entrance++)
            {
                var outside = entrance >= definition.EntranceCount ? " (범위 밖)" : string.Empty;
                DrawBar($"{WaveToolText.EntranceLabel(entrance)}{outside}", selected.CountsByEntrance[entrance],
                    Math.Max(1, selected.CountsByEntrance.Max()));
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("시간 구간별 스폰 수", EditorStyles.miniBoldLabel, GUILayout.Width(120f));
            bucketChoice = EditorGUILayout.Popup(bucketChoice, BucketLabels, GUILayout.Width(60f));
            EditorGUILayout.EndHorizontal();
            var max = Math.Max(1, selected.CountsByBucket.Max());
            for (var index = 0; index < selected.CountsByBucket.Count; index++)
            {
                var from = WaveToolText.FormatTime(index * selected.BucketSeconds);
                var to = WaveToolText.FormatTime((index + 1) * selected.BucketSeconds);
                DrawBar($"{from}~{to}", selected.CountsByBucket[index], max);
            }

            EditorGUILayout.Space(8f);
            DrawPlanOverview();
        }

        // 계획 전체를 한눈에: 라운드마다 일반 적 수(3명 기준)와 보스.
        private void DrawPlanOverview()
        {
            EditorGUILayout.LabelField("계획 전체 (3명 기준)", EditorStyles.miniBoldLabel);
            for (var index = 0; index < plan.RoundCount; index++)
            {
                var waves = plan.GetWaves(index);
                string total;
                try
                {
                    total = waves != null ? $"일반 적 {WaveSummary.Build(waves.ToDefinition(), 30f).Total}" : "웨이브 구성 없음";
                }
                catch (ArgumentException)
                {
                    total = "읽을 수 없음";
                }

                var bosses = Enumerable.Range(0, WavePlanEditing.GetBossCount(plan, index))
                    .Select(boss => WavePlanEditing.GetBoss(plan, index, boss))
                    .Select(boss => $"{(boss.Enemy != null ? EnemyLabel(boss.Enemy.Id) : "(비어 있음)")}@{WaveToolText.EntranceLabel(boss.Entrance)}");
                EditorGUILayout.LabelField(WaveToolText.RoundLabel(index, plan.RoundCount),
                    $"{total}, 보스: {string.Join(", ", bosses)}", EditorStyles.wordWrappedMiniLabel);
            }
        }

        private static void DrawBar(string label, int value, int max)
        {
            var rect = GUILayoutUtility.GetRect(SummaryWidth - 30f, EditorGUIUtility.singleLineHeight);
            var labelRect = new Rect(rect.x, rect.y, 110f, rect.height);
            var barArea = new Rect(rect.x + 112f, rect.y + 2f, rect.width - 150f, rect.height - 4f);
            GUI.Label(labelRect, label, EditorStyles.miniLabel);
            EditorGUI.DrawRect(barArea, new Color(0f, 0f, 0f, 0.15f));
            EditorGUI.DrawRect(new Rect(barArea.x, barArea.y, barArea.width * value / max, barArea.height),
                new Color(0.35f, 0.6f, 0.9f));
            GUI.Label(new Rect(barArea.xMax + 4f, rect.y, 34f, rect.height), value.ToString(), EditorStyles.miniLabel);
        }

        // ---------- 드롭다운 ----------

        private EnemyTypeAsset EnemyPopup(EnemyTypeAsset current)
        {
            var index = current != null ? Array.IndexOf(enemies, current) + 1 : 0;
            var options = enemyOptions;
            if (current != null && index == 0)
            {
                // 목록에 없는 적(새로 고치기 전)도 값을 잃지 않게 보여 준다.
                options = enemyOptions.Append($"{current.name} (목록에 없음)").ToArray();
                index = options.Length - 1;
            }

            var picked = EditorGUILayout.Popup(index, options, GUILayout.Width(EnemyWidth));
            if (picked == index)
            {
                return current;
            }

            return picked == 0 || picked > enemies.Length ? null : enemies[picked - 1];
        }

        /// <summary>입구 드롭다운. 항목은 "돌아가며"(-1)를 고를 수 있고, 보스는 고를 수 없다. 범위 밖 값은 그대로 보여 준다.</summary>
        private static int EntrancePopup(int current, int entranceCount, bool allowRotate)
        {
            var options = (allowRotate
                ? WaveToolText.EntryEntranceOptions(entranceCount)
                : WaveToolText.EntranceOptions(entranceCount)).ToList();
            var offset = allowRotate ? 1 : 0;
            var index = current + offset;
            if (current >= entranceCount)
            {
                options.Add($"{WaveToolText.EntranceLabel(current)} (범위 밖)");
                index = options.Count - 1;
            }

            var picked = EditorGUILayout.Popup(index, options.ToArray(), GUILayout.Width(EntranceWidth));
            if (picked == index)
            {
                return current;
            }

            return picked - offset;
        }

        private static bool SmallButton(string text, string tooltip)
        {
            return GUILayout.Button(new GUIContent(text, tooltip), GUILayout.Width(SmallButtonWidth));
        }

        private string EnemyLabel(string enemyId)
        {
            var enemy = enemies.FirstOrDefault(item => item.Id == enemyId);
            return enemy != null && !string.IsNullOrWhiteSpace(enemy.DisplayName) ? enemy.DisplayName : enemyId;
        }

        private void RefreshEnemies()
        {
            enemies = AssetDatabase.FindAssets($"t:{nameof(EnemyTypeAsset)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>)
                .Where(enemy => enemy != null)
                .OrderBy(enemy => enemy.name, StringComparer.Ordinal)
                .ToArray();
            enemyOptions = new[] { "(비어 있음)" }
                .Concat(enemies.Select(enemy => string.IsNullOrWhiteSpace(enemy.DisplayName)
                    ? enemy.name
                    : $"{enemy.DisplayName} ({enemy.Id})"))
                .ToArray();
        }

        private void RefreshMatchScenePlan()
        {
            matchScenePlan = WavePlanEditing.ReadMatchScenePlan();
        }

        private void RunPending()
        {
            if (pending == null)
            {
                return;
            }

            var action = pending;
            pending = null;
            action();
            Repaint();
        }
    }
}
