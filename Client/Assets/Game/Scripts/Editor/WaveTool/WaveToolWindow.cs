using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Game.WaveTool.Editor
{
    /// <summary>
    /// 웨이브 툴(#203). 기획자가 한 판 계획(MatchPlanAsset)의 라운드별 웨이브(시작 시각, 적 종류와 수, 입구)와 보스를 편성하는 창.
    /// <para>
    /// IMGUI로 만든 이유: 웨이브와 행 수가 편집할 때마다 바뀌는 표라 매 프레임 데이터에서 다시 그리는 쪽이 단순하고,
    /// UXML·USS 파일 없이 코드 한 곳에 모인다. 프로젝트에 UI Toolkit 에디터 코드가 없어 새 방식을 들이지 않는다.
    /// </para>
    /// <para>
    /// IMGUI는 한 번의 그리기에서 Layout 이벤트와 입력 이벤트의 컨트롤 수가 같아야 한다. 그래서
    /// <list type="bullet">
    /// <item>컨트롤 수나 대상이 바뀌는 일(행 추가·삭제·이동, 라운드·계획 전환, 접기, 구성 파일 교체, 요약 기준 바꾸기)은
    /// Later로 미뤄 그리기가 끝난 뒤 한 번 실행하고, 그 전에 키보드 포커스를 풀어 입력 중이던 글이 다른 행에 들어가지 않게 한다.</item>
    /// <item>문제 목록·요약·공유 정보는 그리기 전에 한 번 계산해 두고(내용이 바뀔 때만 다시 계산), 그리는 동안 바꾸지 않는다.</item>
    /// <item>그리다 예외가 나면 미뤄 둔 일을 버리고 이번 그리기를 끝낸 뒤, 다음 그리기에서 오류 내용을 보여 준다.</item>
    /// </list>
    /// 값은 모두 WavePlanEditing(SerializedObject)으로 고친다. 그래서 실행 취소(Ctrl+Z)가 되고, 저장은 저장 버튼이나 Ctrl+S다.
    /// </para>
    /// </summary>
    internal sealed class WaveToolWindow : EditorWindow
    {
        private const string Title = "웨이브 편성";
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
        [SerializeField] private Vector2 editScroll;
        [SerializeField] private Vector2 summaryScroll;
        [SerializeField] private Vector2 problemScroll;

        private EnemyTypeAsset[] enemies = Array.Empty<EnemyTypeAsset>();
        private string[] enemyOptions = Array.Empty<string>();
        private MatchPlanAsset matchScenePlan;
        private int? sceneEntranceCount;

        // 접은 웨이브 번호. 웨이브 구조가 바뀌거나 라운드·계획이 바뀌면 모두 펼친다(번호가 다른 웨이브를 가리키지 않게).
        private readonly HashSet<int> collapsedWaves = new HashSet<int>();

        // 이 창에서 고친 에셋. 지금 계획에서 빠진 웨이브 구성도 저장되도록 모아 둔다.
        private readonly HashSet<Object> touched = new HashSet<Object>();

        // 그리기가 끝난 뒤 실행할 일과, 그 일이 웨이브 구조를 바꾸는지.
        private Action pending;
        private bool pendingStructural;
        private bool clearFocus;
        private string lastError;

        // 그리기 전에 계산해 두는 값(내용이 같으면 다시 계산하지 않는다).
        private string problemsKey;
        private List<PlanProblem> problems = new List<PlanProblem>();
        private readonly Dictionary<RoundWavesAsset, List<(MatchPlanAsset Plan, int Round)>> usersCache =
            new Dictionary<RoundWavesAsset, List<(MatchPlanAsset Plan, int Round)>>();
        private readonly Dictionary<string, SummaryView> summaryCache = new Dictionary<string, SummaryView>();
        private readonly Dictionary<RoundWavesAsset, SummaryView> frameSummaries = new Dictionary<RoundWavesAsset, SummaryView>();

        private sealed class SummaryView
        {
            public string Error;
            public WaveSummary[] ByPlayers;
            public float Duration;
            public int EntranceCount;
            public float BossTime;
        }

        [MenuItem("Game/Tools/웨이브 편성")]
        private static void Open()
        {
            GetWindow<WaveToolWindow>(Title).Show();
        }

        private void OnEnable()
        {
            minSize = new Vector2(900f, 400f);
            saveChangesMessage = "웨이브 편성에 저장하지 않은 변경이 있습니다. 저장할까요?";
            RefreshEnemies();
            RefreshMatchScene();
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        }

        private void OnFocus()
        {
            RefreshMatchScene();
            InvalidateCaches();
        }

        private void OnProjectChange()
        {
            RefreshEnemies();
            RefreshMatchScene();
            InvalidateCaches();
            Repaint();
        }

        private void OnHierarchyChange()
        {
            RefreshMatchScene();
            Repaint();
        }

        private void OnUndoRedo()
        {
            // 되돌린 뒤의 행·라운드 수가 다를 수 있어 포커스를 풀고, 접힘과 계산해 둔 값을 버린다.
            clearFocus = true;
            collapsedWaves.Clear();
            RefreshMatchScene();
            InvalidateCaches();
            Repaint();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            RefreshMatchScene();
            Repaint();
        }

        public override void SaveChanges()
        {
            SaveAll();
            base.SaveChanges();
        }

        private void OnGUI()
        {
            if (clearFocus)
            {
                GUI.FocusControl(null);
                EditorGUIUtility.editingTextField = false;
                clearFocus = false;
            }

            try
            {
                PrepareViews();
                DrawWindow();
            }
            catch (ExitGUIException)
            {
                throw;
            }
            catch (Exception exception)
            {
                // 레이아웃 그룹이 열린 채 끝나지 않게 이번 그리기를 끊고, 미뤄 둔 일은 버린다.
                pending = null;
                if (lastError != exception.Message)
                {
                    Debug.LogException(exception);
                }

                lastError = exception.Message;
                GUIUtility.ExitGUI();
            }

            RunPending();
            UpdateDirtyState();
        }

        // ---------- 계산해 두기 ----------

        private void PrepareViews()
        {
            if (plan == null)
            {
                return;
            }

            if (plan.RoundCount > 0)
            {
                roundIndex = Mathf.Clamp(roundIndex, 0, plan.RoundCount - 1);
            }

            var key = PlanKey();
            if (key != problemsKey)
            {
                problems = WavePlanEditing.CollectProblems(plan, sceneEntranceCount);
                problemsKey = key;
                usersCache.Clear();
            }

            // 요약도 그리기 전에 정해 둔다. 그리는 도중 값을 고쳐도 이번 그리기의 막대 수가 바뀌지 않게.
            frameSummaries.Clear();
            for (var index = 0; index < plan.RoundCount; index++)
            {
                var waves = plan.GetWaves(index);
                if (waves != null && !frameSummaries.ContainsKey(waves))
                {
                    frameSummaries[waves] = Summary(waves);
                }
            }
        }

        // 계획과 라운드 구성의 직렬화 내용. 바뀌었을 때만 문제와 요약을 다시 계산한다.
        private string PlanKey()
        {
            var parts = new List<string> { EditorJsonUtility.ToJson(plan), sceneEntranceCount?.ToString() ?? "?" };
            for (var index = 0; index < plan.RoundCount; index++)
            {
                var waves = plan.GetWaves(index);
                parts.Add(waves != null ? EditorJsonUtility.ToJson(waves) : "-");
            }

            return string.Join("\n", parts);
        }

        private void InvalidateCaches()
        {
            problemsKey = null;
            usersCache.Clear();
            summaryCache.Clear();
        }

        private List<(MatchPlanAsset Plan, int Round)> Users(RoundWavesAsset waves)
        {
            if (!usersCache.TryGetValue(waves, out var users))
            {
                users = WavePlanEditing.FindUsers(waves);
                usersCache[waves] = users;
            }

            return users;
        }

        private SummaryView Summary(RoundWavesAsset waves)
        {
            var bucket = BucketChoices[Mathf.Clamp(bucketChoice, 0, BucketChoices.Length - 1)];
            var key = $"{waves.GetInstanceID()}|{bucket}|{sceneEntranceCount}|{EditorJsonUtility.ToJson(waves)}";
            if (summaryCache.TryGetValue(key, out var view))
            {
                return view;
            }

            view = new SummaryView();
            try
            {
                var definition = waves.ToDefinition();
                view.Duration = definition.Duration;
                view.EntranceCount = definition.EntranceCount;
                view.Error = WaveSummary.CheckSize(definition, bucket);
                if (view.Error == null)
                {
                    view.BossTime = WaveSummary.BossTime(definition);
                    view.ByPlayers = Enumerable.Range(1, PlayerCountScaling.FullPlayerCount)
                        .Select(players => WaveSummary.ForPlayers(definition, players, bucket, sceneEntranceCount))
                        .ToArray();
                }
            }
            catch (ArgumentException exception)
            {
                view.Error = $"요약을 만들 수 없습니다. 위의 문제를 먼저 고치세요.\n{exception.Message}";
            }

            // 편집할 때마다 새 키가 생기므로 오래된 것은 버린다.
            if (summaryCache.Count > 64)
            {
                summaryCache.Clear();
            }

            summaryCache[key] = view;
            return view;
        }

        // ---------- 그리기 ----------

        private void DrawWindow()
        {
            if (lastError != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox($"창을 그리다 오류가 났습니다(콘솔 참고): {lastError}", MessageType.Error);
                    if (GUILayout.Button("닫기", GUILayout.Width(44f), GUILayout.Height(38f)))
                    {
                        Later(() => lastError = null, false);
                    }
                }
            }

            if (EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("플레이 중입니다. 여기서 고친 값은 지금 진행 중인 판에는 반영되지 않고, 다음 판(재시작)부터 적용됩니다.",
                    MessageType.Info);
            }

            var busy = EditorApplication.isCompiling || EditorApplication.isUpdating;
            if (busy)
            {
                EditorGUILayout.HelpBox("스크립트 컴파일이나 에셋 가져오기가 끝날 때까지 기다려 주세요.", MessageType.Info);
            }

            using (new EditorGUI.DisabledScope(busy))
            {
                DrawPlanBar();
                if (plan == null)
                {
                    EditorGUILayout.HelpBox(
                        "편성할 한 판 계획을 위에서 고르거나 새로 만드세요.\n" +
                        "새 계획은 Data/Waves 폴더에 계획 파일과 라운드별 웨이브 구성 파일(이름_Round1…3)로 만들어집니다.",
                        MessageType.Info);
                    return;
                }

                DrawProblemList();
                DrawRoundTabs();
                if (plan.RoundCount == 0)
                {
                    return;
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (var scroll = new EditorGUILayout.ScrollViewScope(editScroll))
                    {
                        editScroll = scroll.scrollPosition;
                        DrawRound(problems.Where(problem => problem.Round == roundIndex).ToList());
                    }

                    using (var scroll = new EditorGUILayout.ScrollViewScope(summaryScroll, GUILayout.Width(SummaryWidth)))
                    {
                        summaryScroll = scroll.scrollPosition;
                        DrawSummary();
                    }
                }
            }
        }

        // ---------- 계획 고르기·만들기·Match 씬 ----------

        private void DrawPlanBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                EditorGUILayout.LabelField("한 판 계획", GUILayout.Width(70f));
                var picked = (MatchPlanAsset)EditorGUILayout.ObjectField(plan, typeof(MatchPlanAsset), false, GUILayout.Width(260f));
                if (picked != plan)
                {
                    Later(() => SelectPlan(picked), true);
                }

                using (new EditorGUI.DisabledScope(plan == null))
                {
                    var dirty = HasUnsavedChanges();
                    if (GUILayout.Button(dirty ? "저장 *" : "저장", EditorStyles.toolbarButton, GUILayout.Width(56f)))
                    {
                        Later(SaveAll, false);
                    }
                }

                GUILayout.Space(16f);
                newPlanName = EditorGUILayout.TextField(newPlanName, GUILayout.Width(160f));
                var nameProblem = WavePlanEditing.ValidatePlanName(newPlanName);
                using (new EditorGUI.DisabledScope(nameProblem != null || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button($"새 계획 만들기 ({WavePlanEditing.DefaultRoundCount}라운드)", EditorStyles.toolbarButton,
                            GUILayout.Width(170f)))
                    {
                        var name = newPlanName;
                        Later(() => CreatePlan(name), true);
                    }
                }

                if (nameProblem != null)
                {
                    EditorGUILayout.LabelField(nameProblem, EditorStyles.miniBoldLabel);
                }

                GUILayout.FlexibleSpace();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                var sceneLabel = matchScenePlan != null ? matchScenePlan.name : "(지정 안 됨)";
                EditorGUILayout.LabelField($"Match 씬이 쓰는 계획: {sceneLabel}", EditorStyles.boldLabel, GUILayout.Width(360f));
                using (new EditorGUI.DisabledScope(plan == null || plan == matchScenePlan || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button("이 계획을 Match 씬에 지정", GUILayout.Width(180f)))
                    {
                        Later(AssignToMatchScene, false);
                    }
                }

                if (plan != null && plan == matchScenePlan)
                {
                    EditorGUILayout.LabelField("게임에서 이 계획을 씁니다.", EditorStyles.miniLabel);
                }

                GUILayout.FlexibleSpace();
            }

            if (plan != null)
            {
                EditorGUILayout.LabelField("메모 (게임에는 쓰지 않음)", EditorStyles.miniLabel);
                EditorGUI.BeginChangeCheck();
                var note = EditorGUILayout.TextArea(WavePlanEditing.GetNote(plan), GUILayout.MinHeight(32f));
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetNote(plan, note);
                }
            }
        }

        private void SelectPlan(MatchPlanAsset picked)
        {
            plan = picked;
            roundIndex = 0;
            if (plan != null)
            {
                touched.Add(plan);
            }

            InvalidateCaches();
        }

        private void CreatePlan(string name)
        {
            var files = string.Join("\n", WavePlanEditing.PlannedFileNames(name).Select(file => $"  {file}"));
            if (!EditorUtility.DisplayDialog("새 계획 만들기",
                    $"{WavePlanEditing.WavesFolder} 폴더에 파일 {WavePlanEditing.DefaultRoundCount + 1}개를 만듭니다.\n{files}\n" +
                    "같은 이름의 파일이 있으면 이름 뒤에 번호가 붙습니다. 새 계획은 실행 취소(Ctrl+Z)로 지워지지 않습니다.",
                    "만들기", "취소"))
            {
                return;
            }

            SelectPlan(WavePlanEditing.CreatePlan(WavePlanEditing.WavesFolder, name, WavePlanEditing.DefaultRoundCount,
                sceneEntranceCount ?? WavePlanEditing.FallbackEntranceCount));
            EditorGUIUtility.PingObject(plan);
        }

        private void AssignToMatchScene()
        {
            var scene = SceneManager.GetSceneByPath(WavePlanEditing.MatchScenePath);
            var message = $"Match 씬의 계획을 '{plan.name}'(으)로 바꾸고 씬 파일을 저장합니다.";
            if (scene.IsValid() && scene.isLoaded && scene.isDirty)
            {
                message += "\n\n주의: 열려 있는 Match 씬에 저장하지 않은 다른 변경이 있습니다. 함께 저장됩니다.";
            }

            var errors = problems.Count(problem => problem.IsError);
            if (errors > 0)
            {
                message += $"\n\n이 계획에는 문제가 {errors}개 있습니다. 게임에서 편성과 다르게 나오거나 라운드 진행 없이 시작할 수 있습니다.";
            }

            if (!EditorUtility.DisplayDialog("Match 씬에 지정", message, "지정", "취소"))
            {
                return;
            }

            SaveAll();
            if (!WavePlanEditing.AssignToMatchScene(plan))
            {
                EditorUtility.DisplayDialog("Match 씬에 지정", "Match 씬을 저장하지 못했습니다. 지정을 되돌렸습니다.", "확인");
            }

            RefreshMatchScene();
        }

        private void SaveAll()
        {
            foreach (var asset in SaveTargets())
            {
                AssetDatabase.SaveAssetIfDirty(asset);
            }
        }

        private IEnumerable<Object> SaveTargets()
        {
            var targets = new HashSet<Object>(touched.Where(asset => asset != null));
            if (plan != null)
            {
                targets.Add(plan);
                for (var index = 0; index < plan.RoundCount; index++)
                {
                    var waves = plan.GetWaves(index);
                    if (waves != null)
                    {
                        targets.Add(waves);
                    }
                }
            }

            return targets;
        }

        private bool HasUnsavedChanges()
        {
            return SaveTargets().Any(EditorUtility.IsDirty);
        }

        private void UpdateDirtyState()
        {
            var dirty = HasUnsavedChanges();
            hasUnsavedChanges = dirty;
            var title = dirty ? $"{Title} *" : Title;
            if (titleContent.text != title)
            {
                titleContent = new GUIContent(title);
            }
        }

        // ---------- 문제 목록 ----------

        private void DrawProblemList()
        {
            var errors = problems.Count(problem => problem.IsError);
            var warnings = problems.Count - errors;
            if (problems.Count == 0)
            {
                EditorGUILayout.HelpBox("문제 없음. 게임에서 이 편성 그대로 나옵니다.", MessageType.None);
                return;
            }

            var expanded = EditorGUILayout.Foldout(showProblems, $"문제 {errors}개, 경고 {warnings}개 (문제가 있어도 저장은 됩니다)", true);
            if (expanded != showProblems)
            {
                Later(() => showProblems = expanded, false);
            }

            if (!showProblems)
            {
                return;
            }

            // 문제가 많아도 편집 화면을 밀어내지 않게 높이를 묶는다.
            using (var scroll = new EditorGUILayout.ScrollViewScope(problemScroll, GUILayout.MaxHeight(140f)))
            {
                problemScroll = scroll.scrollPosition;
                foreach (var problem in problems)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox($"{Where(problem)} {problem.Message}", problem.IsError ? MessageType.Error : MessageType.Warning);
                        if (problem.Round >= 0 && GUILayout.Button("보기", GUILayout.Width(44f), GUILayout.Height(38f)))
                        {
                            var round = problem.Round;
                            Later(() => roundIndex = round, true);
                        }
                    }
                }
            }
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
            using (new EditorGUILayout.HorizontalScope())
            {
                var count = plan.RoundCount;
                if (count > 0)
                {
                    var labels = Enumerable.Range(0, count).Select(index => WaveToolText.RoundLabel(index, count)).ToArray();
                    var selected = GUILayout.Toolbar(roundIndex, labels, GUILayout.Height(24f));
                    if (selected != roundIndex)
                    {
                        Later(() => roundIndex = selected, true);
                    }
                }
                else
                {
                    EditorGUILayout.LabelField("라운드가 없습니다. 라운드를 추가하세요.");
                }

                if (GUILayout.Button("라운드 추가", GUILayout.Width(80f), GUILayout.Height(24f)))
                {
                    Later(() =>
                    {
                        Undo.SetCurrentGroupName("라운드 추가");
                        WavePlanEditing.AddRound(plan, sceneEntranceCount ?? WavePlanEditing.FallbackEntranceCount);
                        roundIndex = plan.RoundCount - 1;
                    }, true);
                }

                using (new EditorGUI.DisabledScope(count == 0))
                {
                    var index = roundIndex;
                    if (GUILayout.Button("◀", GUILayout.Width(28f), GUILayout.Height(24f)))
                    {
                        Later(() =>
                        {
                            if (WavePlanEditing.MoveRound(plan, index, -1))
                            {
                                roundIndex = index - 1;
                            }
                        }, true);
                    }

                    if (GUILayout.Button("▶", GUILayout.Width(28f), GUILayout.Height(24f)))
                    {
                        Later(() =>
                        {
                            if (WavePlanEditing.MoveRound(plan, index, 1))
                            {
                                roundIndex = index + 1;
                            }
                        }, true);
                    }

                    if (GUILayout.Button("라운드 삭제", GUILayout.Width(80f), GUILayout.Height(24f)))
                    {
                        Later(() =>
                        {
                            if (EditorUtility.DisplayDialog("라운드 삭제",
                                    $"{index + 1}라운드를 계획에서 뺍니다. 웨이브 구성 파일은 지우지 않고 남겨 둡니다(Ctrl+Z로 되돌릴 수 있음).",
                                    "삭제", "취소"))
                            {
                                var removed = WavePlanEditing.RemoveRound(plan, index);
                                if (removed != null)
                                {
                                    touched.Add(removed);
                                }

                                roundIndex = Mathf.Max(0, index - 1);
                            }
                        }, true);
                    }
                }
            }

            EditorGUILayout.LabelField("마지막 라운드의 보스 구간이 최종전입니다. 라운드는 일반 구간(웨이브) → 보스 구간 순서로 진행됩니다.",
                EditorStyles.miniLabel);
        }

        // ---------- 라운드 편집 ----------

        private void DrawRound(List<PlanProblem> roundProblems)
        {
            var waves = plan.GetWaves(roundIndex);
            if (waves != null)
            {
                touched.Add(waves);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("웨이브 구성 파일", GUILayout.Width(100f));
                var pickedWaves = (RoundWavesAsset)EditorGUILayout.ObjectField(waves, typeof(RoundWavesAsset), false);
                if (pickedWaves != waves)
                {
                    var index = roundIndex;
                    Later(() => WavePlanEditing.SetRoundWaves(plan, index, pickedWaves), true);
                }

                if (waves == null && GUILayout.Button("새로 만들기", GUILayout.Width(80f)))
                {
                    var index = roundIndex;
                    Later(() => WavePlanEditing.CreateRoundWavesFor(plan, index,
                        sceneEntranceCount ?? WavePlanEditing.FallbackEntranceCount), true);
                }
            }

            if (waves != null)
            {
                var users = Users(waves);
                if (users.Count > 1)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var names = users.Select(user => user.Plan == plan
                            ? $"이 계획 {user.Round + 1}라운드"
                            : $"'{user.Plan.name}' {user.Round + 1}라운드");
                        EditorGUILayout.HelpBox($"이 웨이브 구성을 {string.Join(", ", names)}가 함께 씁니다. 고치면 모두 바뀝니다.",
                            MessageType.Warning);
                        if (GUILayout.Button("이 라운드 전용\n복사본 만들기", GUILayout.Width(110f), GUILayout.Height(38f)))
                        {
                            var index = roundIndex;
                            Later(() => WavePlanEditing.MakeRoundWavesUnique(plan, index), true);
                        }
                    }
                }
            }

            foreach (var problem in roundProblems.Where(problem => problem.Wave < 0 && problem.Boss < 0))
            {
                EditorGUILayout.HelpBox(problem.Message, problem.IsError ? MessageType.Error : MessageType.Warning);
            }

            var entranceCount = waves != null ? waves.EntranceCount : sceneEntranceCount ?? WavePlanEditing.FallbackEntranceCount;
            if (waves != null)
            {
                DrawRoundSettings(waves);
            }

            EditorGUILayout.Space(6f);
            DrawBosses(entranceCount, roundProblems);
            if (waves == null)
            {
                return;
            }

            EditorGUILayout.Space(6f);
            DrawWaves(waves, roundProblems);
        }

        private void DrawRoundSettings(RoundWavesAsset waves)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("일반 구간 길이(초)", GUILayout.Width(110f));
                EditorGUI.BeginChangeCheck();
                var duration = EditorGUILayout.FloatField(WavePlanEditing.GetDuration(waves), GUILayout.Width(NumberWidth));
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetDuration(waves, duration);
                }

                EditorGUILayout.LabelField(WaveToolText.FormatTime(WavePlanEditing.GetDuration(waves)), GUILayout.Width(56f));
                GUILayout.Space(16f);
                EditorGUILayout.LabelField("입구 수", GUILayout.Width(44f));
                EditorGUI.BeginChangeCheck();
                var entrances = EditorGUILayout.IntField(waves.EntranceCount, GUILayout.Width(36f));
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetEntranceCount(waves, entrances);
                }

                var same = sceneEntranceCount == waves.EntranceCount;
                var sceneText = sceneEntranceCount.HasValue ? sceneEntranceCount.Value.ToString() : "알 수 없음";
                EditorGUILayout.LabelField($"(Match 씬 입구 수: {sceneText})",
                    same || !sceneEntranceCount.HasValue ? EditorStyles.miniLabel : EditorStyles.boldLabel);
            }

            EditorGUILayout.LabelField("길이 뒤에 나오는 스폰은 문제로 표시합니다. 보스는 이 길이가 아니라 마지막 스폰 직후에 나옵니다(오른쪽 요약의 보스 등장).",
                EditorStyles.miniLabel);
        }

        private void DrawBosses(int entranceCount, List<PlanProblem> roundProblems)
        {
            EditorGUILayout.LabelField(roundIndex == plan.RoundCount - 1 ? "보스 (최종전, 위에서부터 나옴)" : "보스 (일반 적이 다 나온 뒤, 위에서부터 나옴)",
                EditorStyles.boldLabel);
            var count = WavePlanEditing.GetBossCount(plan, roundIndex);
            var round = roundIndex;
            for (var bossIndex = 0; bossIndex < count; bossIndex++)
            {
                var boss = WavePlanEditing.GetBoss(plan, roundIndex, bossIndex);
                var index = bossIndex;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{bossIndex + 1}", GUILayout.Width(20f));
                    EditorGUI.BeginChangeCheck();
                    var enemy = EnemyPopup(boss.Enemy, false);
                    if (EditorGUI.EndChangeCheck())
                    {
                        WavePlanEditing.SetBossEnemy(plan, round, index, enemy);
                    }

                    EditorGUI.BeginChangeCheck();
                    var entrance = EntrancePopup(boss.Entrance, entranceCount, false);
                    if (EditorGUI.EndChangeCheck())
                    {
                        WavePlanEditing.SetBossEntrance(plan, round, index, entrance);
                    }

                    if (SmallButton("▲", "위로"))
                    {
                        Later(() => WavePlanEditing.MoveBoss(plan, round, index, -1), true);
                    }

                    if (SmallButton("▼", "아래로"))
                    {
                        Later(() => WavePlanEditing.MoveBoss(plan, round, index, 1), true);
                    }

                    if (SmallButton("×", "삭제(Ctrl+Z로 되돌림)"))
                    {
                        Later(() => WavePlanEditing.RemoveBoss(plan, round, index), true);
                    }

                    GUILayout.FlexibleSpace();
                }

                foreach (var problem in roundProblems.Where(problem => problem.Boss == bossIndex))
                {
                    EditorGUILayout.HelpBox(problem.Message, problem.IsError ? MessageType.Error : MessageType.Warning);
                }
            }

            if (GUILayout.Button("보스 추가", GUILayout.Width(80f)))
            {
                Later(() => WavePlanEditing.AddBoss(plan, round, null, 0), true);
            }
        }

        private void DrawWaves(RoundWavesAsset waves, List<PlanProblem> roundProblems)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("웨이브", EditorStyles.boldLabel, GUILayout.Width(60f));
                if (GUILayout.Button("웨이브 추가", GUILayout.Width(80f)))
                {
                    Later(() => WavePlanEditing.AddWave(waves), true);
                }

                if (GUILayout.Button("시작 시각순 정렬", GUILayout.Width(110f)))
                {
                    Later(() => WavePlanEditing.SortWavesByStartTime(waves), true);
                }

                GUILayout.FlexibleSpace();
            }

            EditorGUILayout.LabelField(
                $"시각은 초로 입력합니다(옆에 분:초, 최대 {WavePlanEditing.MaxSeconds:0}초). 한 행의 수는 최대 {WavePlanEditing.MaxCount}. " +
                "입구 \"돌아가며\"는 그 행의 적을 1번 → 2번 → 3번 입구 순서로 나눕니다.",
                EditorStyles.miniLabel);

            var waveCount = WavePlanEditing.GetWaveCount(waves);
            for (var waveIndex = 0; waveIndex < waveCount; waveIndex++)
            {
                DrawWave(waves, waveIndex, roundProblems);
            }
        }

        private void DrawWave(RoundWavesAsset waves, int waveIndex, List<PlanProblem> roundProblems)
        {
            var wave = WavePlanEditing.GetWave(waves, waveIndex);
            var index = waveIndex;
            var expanded = !collapsedWaves.Contains(waveIndex);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var nowExpanded = EditorGUILayout.Foldout(expanded, $"{waveIndex + 1}", true);
                    if (nowExpanded != expanded)
                    {
                        Later(() =>
                        {
                            if (nowExpanded)
                            {
                                collapsedWaves.Remove(index);
                            }
                            else
                            {
                                collapsedWaves.Add(index);
                            }
                        }, false);
                    }

                    EditorGUI.BeginChangeCheck();
                    var name = EditorGUILayout.TextField(wave.Name, GUILayout.Width(180f));
                    if (EditorGUI.EndChangeCheck())
                    {
                        WavePlanEditing.SetWaveName(waves, waveIndex, name);
                    }

                    EditorGUILayout.LabelField("시작(초)", GUILayout.Width(50f));
                    EditorGUI.BeginChangeCheck();
                    var startTime = EditorGUILayout.FloatField(wave.StartTime, GUILayout.Width(NumberWidth));
                    if (EditorGUI.EndChangeCheck())
                    {
                        WavePlanEditing.SetWaveStartTime(waves, waveIndex, startTime);
                    }

                    EditorGUILayout.LabelField(WaveToolText.FormatTime(WavePlanEditing.GetWave(waves, waveIndex).StartTime), GUILayout.Width(52f));
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("웨이브 복제", GUILayout.Width(76f)))
                    {
                        Later(() => WavePlanEditing.DuplicateWave(waves, index), true);
                    }

                    if (SmallButton("▲", "웨이브를 위로"))
                    {
                        Later(() => WavePlanEditing.MoveWave(waves, index, -1), true);
                    }

                    if (SmallButton("▼", "웨이브를 아래로"))
                    {
                        Later(() => WavePlanEditing.MoveWave(waves, index, 1), true);
                    }

                    if (SmallButton("×", "웨이브 삭제(Ctrl+Z로 되돌림)"))
                    {
                        Later(() => WavePlanEditing.RemoveWave(waves, index), true);
                    }
                }

                foreach (var problem in roundProblems.Where(problem => problem.Wave == waveIndex && problem.Entry < 0))
                {
                    EditorGUILayout.HelpBox(problem.Message, problem.IsError ? MessageType.Error : MessageType.Warning);
                }

                if (!expanded)
                {
                    return;
                }

                DrawEntryHeader();
                var entryCount = WavePlanEditing.GetEntryCount(waves, waveIndex);
                for (var entryIndex = 0; entryIndex < entryCount; entryIndex++)
                {
                    DrawEntry(waves, waveIndex, entryIndex, roundProblems);
                }

                if (GUILayout.Button("행 추가", GUILayout.Width(60f)))
                {
                    Later(() => WavePlanEditing.AddEntry(waves, index), true);
                }
            }
        }

        private static void DrawEntryHeader()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(24f);
                EditorGUILayout.LabelField("적 종류", EditorStyles.miniBoldLabel, GUILayout.Width(EnemyWidth));
                EditorGUILayout.LabelField("입구", EditorStyles.miniBoldLabel, GUILayout.Width(EntranceWidth));
                EditorGUILayout.LabelField("수", EditorStyles.miniBoldLabel, GUILayout.Width(NumberWidth));
                EditorGUILayout.LabelField("간격(초)", EditorStyles.miniBoldLabel, GUILayout.Width(NumberWidth));
                EditorGUILayout.LabelField("첫 지연(초)", EditorStyles.miniBoldLabel, GUILayout.Width(NumberWidth + 8f));
                EditorGUILayout.LabelField("나오는 시각", EditorStyles.miniBoldLabel, GUILayout.Width(100f));
            }
        }

        private void DrawEntry(RoundWavesAsset waves, int waveIndex, int entryIndex, List<PlanProblem> roundProblems)
        {
            var entry = WavePlanEditing.GetEntry(waves, waveIndex, entryIndex);
            var missing = WavePlanEditing.IsEntryEnemyMissing(waves, waveIndex, entryIndex);
            var wave = waveIndex;
            var index = entryIndex;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"{entryIndex + 1}", GUILayout.Width(20f));

                // 칸마다 따로 쓴다. 한 칸을 고칠 때 다른 칸(예: 없어진 에셋 참조)을 덮어쓰지 않게.
                EditorGUI.BeginChangeCheck();
                var enemy = EnemyPopup(entry.Enemy, missing);
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetEntryEnemy(waves, wave, index, enemy);
                }

                EditorGUI.BeginChangeCheck();
                var entrance = EntrancePopup(entry.Entrance, waves.EntranceCount, true);
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetEntryEntrance(waves, wave, index, entrance);
                }

                EditorGUI.BeginChangeCheck();
                var count = EditorGUILayout.IntField(entry.Count, GUILayout.Width(NumberWidth));
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetEntryCount(waves, wave, index, count);
                }

                EditorGUI.BeginChangeCheck();
                var interval = EditorGUILayout.FloatField(entry.Interval, GUILayout.Width(NumberWidth));
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetEntryInterval(waves, wave, index, interval);
                }

                EditorGUI.BeginChangeCheck();
                var startDelay = EditorGUILayout.FloatField(entry.StartDelay, GUILayout.Width(NumberWidth + 8f));
                if (EditorGUI.EndChangeCheck())
                {
                    WavePlanEditing.SetEntryStartDelay(waves, wave, index, startDelay);
                }

                // 게임과 같은 계산: 첫 적 = 웨이브 시작 + 첫 지연, 마지막 적 = 첫 적 + 간격 × (수 - 1).
                var now = WavePlanEditing.GetEntry(waves, waveIndex, entryIndex);
                var first = WavePlanEditing.GetWave(waves, waveIndex).StartTime + now.StartDelay;
                var last = first + now.Interval * Mathf.Max(0, now.Count - 1);
                EditorGUILayout.LabelField(now.Count > 1 && now.Interval > 0f
                        ? $"{WaveToolText.FormatTime(first)} ~ {WaveToolText.FormatTime(last)}"
                        : WaveToolText.FormatTime(first),
                    GUILayout.Width(100f));

                if (SmallButton("▲", "행을 위로(같은 시각이면 위 행부터 나옴)"))
                {
                    Later(() => WavePlanEditing.MoveEntry(waves, wave, index, -1), true);
                }

                if (SmallButton("▼", "행을 아래로"))
                {
                    Later(() => WavePlanEditing.MoveEntry(waves, wave, index, 1), true);
                }

                // 에디터 글꼴에 복제 기호(⧉)가 없어 글자로 적는다.
                if (GUILayout.Button(new GUIContent("복제", "행 복제"), GUILayout.Width(40f)))
                {
                    Later(() => WavePlanEditing.DuplicateEntry(waves, wave, index), true);
                }

                if (SmallButton("×", "행 삭제(Ctrl+Z로 되돌림)"))
                {
                    Later(() => WavePlanEditing.RemoveEntry(waves, wave, index), true);
                }

                GUILayout.FlexibleSpace();
            }

            foreach (var problem in roundProblems.Where(problem => problem.Wave == waveIndex && problem.Entry == entryIndex))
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

            var view = frameSummaries[waves];
            if (view.Error != null)
            {
                EditorGUILayout.HelpBox(view.Error, MessageType.Warning);
                return;
            }

            var full = view.ByPlayers[PlayerCountScaling.FullPlayerCount - 1];
            EditorGUILayout.LabelField("적 종류별 수 (판 시작 인원 보정 적용)", EditorStyles.miniBoldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("적 종류", EditorStyles.miniBoldLabel, GUILayout.Width(150f));
                foreach (var label in PlayerLabels)
                {
                    EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel, GUILayout.Width(50f));
                }
            }

            foreach (var (enemyId, _) in full.CountsByEnemy)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(EnemyLabel(enemyId), GUILayout.Width(150f));
                    foreach (var summary in view.ByPlayers)
                    {
                        var count = summary.CountsByEnemy.FirstOrDefault(item => item.EnemyId == enemyId).Count;
                        EditorGUILayout.LabelField(count.ToString(), GUILayout.Width(50f));
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("합계", EditorStyles.boldLabel, GUILayout.Width(150f));
                foreach (var summary in view.ByPlayers)
                {
                    EditorGUILayout.LabelField(summary.Total.ToString(), EditorStyles.boldLabel, GUILayout.Width(50f));
                }
            }

            if (view.ByPlayers.Any(summary => summary.Dropped > 0))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("나오지 않음(입구 없음)", EditorStyles.boldLabel, GUILayout.Width(150f));
                    foreach (var summary in view.ByPlayers)
                    {
                        EditorGUILayout.LabelField(summary.Dropped.ToString(), EditorStyles.boldLabel, GUILayout.Width(50f));
                    }
                }
            }

            EditorGUILayout.LabelField("2명 보정(0.75)은 기획 확인 전 임시 값입니다.", EditorStyles.miniLabel);

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("보스 등장", $"{WaveToolText.FormatTime(view.BossTime)} (마지막 스폰 직후)");

            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("아래 수치 기준 인원", GUILayout.Width(110f));
                var players = GUILayout.Toolbar(Mathf.Clamp(summaryPlayers, 1, PlayerCountScaling.FullPlayerCount) - 1, PlayerLabels) + 1;
                if (players != summaryPlayers)
                {
                    Later(() => summaryPlayers = players, false);
                }
            }

            var selected = view.ByPlayers[Mathf.Clamp(summaryPlayers, 1, PlayerCountScaling.FullPlayerCount) - 1];
            EditorGUILayout.LabelField("마지막 스폰",
                selected.LastSpawnTime.HasValue
                    ? $"{WaveToolText.FormatTime(selected.LastSpawnTime.Value)} (일반 구간 길이 {WaveToolText.FormatTime(view.Duration)})"
                    : "없음");

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("입구별 수", EditorStyles.miniBoldLabel);
            var entranceMax = Math.Max(1, selected.CountsByEntrance.DefaultIfEmpty(0).Max());
            for (var entrance = 0; entrance < selected.CountsByEntrance.Count; entrance++)
            {
                var outside = sceneEntranceCount.HasValue && entrance >= sceneEntranceCount.Value
                    ? " (나오지 않음)"
                    : entrance >= view.EntranceCount ? " (범위 밖)" : string.Empty;
                DrawBar($"{WaveToolText.EntranceLabel(entrance)}{outside}", selected.CountsByEntrance[entrance], entranceMax);
            }

            EditorGUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("시간 구간별 스폰 수", EditorStyles.miniBoldLabel, GUILayout.Width(120f));
                var choice = EditorGUILayout.Popup(bucketChoice, BucketLabels, GUILayout.Width(60f));
                if (choice != bucketChoice)
                {
                    Later(() => bucketChoice = choice, false);
                }
            }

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
                if (waves == null)
                {
                    total = "웨이브 구성 없음";
                }
                else
                {
                    var view = frameSummaries[waves];
                    total = view.Error != null
                        ? "요약 없음"
                        : $"일반 적 {view.ByPlayers[PlayerCountScaling.FullPlayerCount - 1].Total}, 보스 등장 {WaveToolText.FormatTime(view.BossTime)}";
                }

                var round = index;
                var bosses = Enumerable.Range(0, WavePlanEditing.GetBossCount(plan, index))
                    .Select(boss => WavePlanEditing.GetBoss(plan, round, boss))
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

        /// <summary>적 종류 드롭다운. 없어진 에셋(Missing)이나 목록에 없는 적도 값을 잃지 않게 따로 보여 준다.</summary>
        private EnemyTypeAsset EnemyPopup(EnemyTypeAsset current, bool missing)
        {
            var index = current != null ? Array.IndexOf(enemies, current) + 1 : 0;
            var options = enemyOptions;
            if (missing || (current != null && index == 0))
            {
                options = enemyOptions.Append(missing ? "(없어진 에셋)" : $"{current.name} (목록에 없음)").ToArray();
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
            if (current >= entranceCount || index < 0)
            {
                options.Add(current < 0 ? $"입구 {current} (잘못된 값)" : $"{WaveToolText.EntranceLabel(current)} (범위 밖)");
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
            var enemy = enemies.FirstOrDefault(item => item != null && item.Id == enemyId);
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

        private void RefreshMatchScene()
        {
            matchScenePlan = WavePlanEditing.ReadMatchScenePlan();
            var entrances = WavePlanEditing.ReadMatchSceneEntranceCount();
            if (entrances != sceneEntranceCount)
            {
                sceneEntranceCount = entrances;
                InvalidateCaches();
            }
        }

        // ---------- 미뤄 둔 일 ----------

        /// <summary>그리기가 끝난 뒤 실행한다. structural이면 웨이브 구조나 대상이 바뀌는 일이라 접힘을 모두 푼다.</summary>
        private void Later(Action action, bool structural)
        {
            pending = action;
            pendingStructural = structural;
        }

        private void RunPending()
        {
            if (pending == null)
            {
                return;
            }

            var action = pending;
            var structural = pendingStructural;
            pending = null;

            // 입력 중이던 칸의 글이 대상이 바뀐 뒤 다른 행에 들어가지 않게 먼저 포커스를 푼다.
            GUI.FocusControl(null);
            EditorGUIUtility.editingTextField = false;
            try
            {
                action();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog(Title, exception.Message, "확인");
            }

            if (structural)
            {
                collapsedWaves.Clear();
            }

            InvalidateCaches();
            Repaint();
            GUIUtility.ExitGUI();
        }
    }
}
