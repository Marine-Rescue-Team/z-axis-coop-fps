using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace Game.Maps.Editor
{
    /// <summary>
    /// 맵 편집 창(#205). 기획자가 하역장 배치 파일(Data/Maps/LoadingDock.json)의 물체를 위에서 내려다본 평면도에서 고르고 옮기고
    /// 크기·회전을 바꿔 저장하고, 버튼 하나로 맵 프리팹과 개발 씬을 다시 만든다. 층·계단·난간·입구·거점은 보기만 한다.
    /// 창은 씬 오브젝트를 고치지 않는다. 편집은 모두 MapLayoutEditSession으로 하고, 파일이 정본이다(MapLayoutFileStore).
    /// <para>
    /// IMGUI로 만든 이유: 웨이브 편성 창(#203)과 방식을 맞추고, 평면도를 매 프레임 세션에서 다시 그리면 되기 때문이다.
    /// IMGUI는 한 번의 그리기에서 Layout 이벤트와 입력 이벤트의 컨트롤 수가 같아야 하므로,
    /// <list type="bullet">
    /// <item>버튼·숫자 칸이 부르는 명령은 Later로 미뤄 그리기가 끝난 뒤 실행한다.</item>
    /// <item>캔버스 입력(마우스·키)은 모든 GUILayout 컨트롤을 그린 뒤 맨 끝에서 처리한다. 그래서 그 자리에서 세션을 바꿔도 이번 그리기의 컨트롤 수가 흔들리지 않는다.</item>
    /// <item>고른 물체가 바뀌면 키보드 포커스를 풀고, 바로 다음 그리기에서 숫자 칸이 돌려주는 값은 버린다(입력 중이던 값이 다른 물체에 들어가지 않게).</item>
    /// </list>
    /// </para>
    /// <para>
    /// 되돌리기: 창의 편집은 Unity 오브젝트를 바꾸지 않으므로 Unity 전역 Undo에 남지 않는다. 대신 이 창에 포커스가 있을 때만 쓰는
    /// 단축키(ShortcutManager의 창 컨텍스트: Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z, Ctrl+S, Ctrl+D)가 세션의 Undo·Redo를 부른다.
    /// 창 컨텍스트 단축키는 같은 키의 전역 단축키보다 먼저라, 창에 포커스가 있으면 씬의 Undo가 함께 불리지 않는다.
    /// </para>
    /// <para>
    /// 문제 목록은 배치가 바뀔 때마다 다시 검사하지 않는다. 드래그 중에는 끌기가 끝나거나 ProblemsIdleSeconds 동안 멈췄을 때만 다시 읽는다.
    /// </para>
    /// </summary>
    internal sealed class MapEditorWindow : EditorWindow
    {
        private const string Title = "맵 편집";
        private const float SidePanelWidth = 330f;
        private const float RotateStep = 15f;
        private const float DragStartPixels = 4f;
        private const float ClickSamePlacePixels = 4f;
        private const double ProblemsIdleSeconds = 0.35;

        private static readonly float[] SnapSteps = { 0f, 0.1f, 0.25f, 0.5f, 1f };
        private static readonly string[] SnapLabels = { "끔", "0.1m", "0.25m", "0.5m", "1m" };
        private static readonly float[] RotateSnapSteps = { 0f, 5f, 15f, 45f, 90f };
        private static readonly string[] RotateSnapLabels = { "끔", "5°", "15°", "45°", "90°" };
        private static readonly PropKind[] Kinds =
            { PropKind.WoodenCrate, PropKind.GiftCrate, PropKind.IcePillar, PropKind.GantryPillar, PropKind.Conveyor };

        // 평면도 색. 빌더의 머티리얼 색과 비슷하게(LoadingDockBuilder.MapMaterials).
        private static readonly Color GroundColor = new Color(0.24f, 0.24f, 0.25f);
        private static readonly Color Floor15Color = new Color(0.42f, 0.46f, 0.62f);
        private static readonly Color Floor2Color = new Color(0.24f, 0.27f, 0.45f);
        private static readonly Color StairsColor = new Color(0.7f, 0.7f, 0.7f);
        private static readonly Color RailingColor = new Color(1f, 0.55f, 0.2f);
        private static readonly Color EntranceColor = new Color(1f, 0.42f, 0.6f);
        private static readonly Color GateColor = new Color(0.91f, 0.83f, 0.45f);
        private static readonly Color RespawnColor = new Color(0.45f, 0.9f, 0.5f);
        private static readonly Color TreeColor = new Color(0.19f, 0.5f, 0.3f);
        private static readonly Color BeamColor = new Color(0.75f, 0.47f, 0.23f, 0.35f);
        private static readonly Color ProblemColor = new Color(1f, 0.2f, 0.2f);
        private static readonly Color SelectedColor = Color.white;

        [SerializeField] private string layoutPath = LoadingDockLayoutFile.AssetPath;
        [SerializeField] private MapView view;
        [SerializeField] private bool viewReady;
        [SerializeField] private int snapChoice = 3;
        [SerializeField] private int rotateSnapChoice = 2;
        [SerializeField] private MapFloorLevels visible = MapFloorLevels.All;
        [SerializeField] private string selected;
        [SerializeField] private int addKindChoice;
        [SerializeField] private Vector2 sideScroll;
        [SerializeField] private bool showBuildProblems = true;

        // 스크립트 다시 불러오기(도메인 리로드) 뒤 편집 중이던 배치를 되살리기 위해 남겨 두는 글. 되돌리기 기록은 되살리지 않는다.
        [SerializeField] private string keptText;
        [SerializeField] private string keptSavedText;
        [SerializeField] private string keptFileText;

        // 마지막 "맵 다시 만들기" 결과.
        [SerializeField] private bool hasBuildResult;
        [SerializeField] private MapBuildStatus buildStatus;
        [SerializeField] private string buildMessage;
        [SerializeField] private List<string> buildProblems = new List<string>();

        private MapLayoutEditSession session;
        private MapLayoutFileStore store;
        // 스크립트 다시 불러오기 때 Unity는 private 필드도 옮겨 담는다. 화면 상태가 아닌 것은 옮기지 않는다.
        [NonSerialized] private string loadError;
        [NonSerialized] private string renameError;

        // 그리기가 끝난 뒤 실행할 일.
        private readonly List<Action> pending = new List<Action>();
        private bool clearFocus;
        private int ignoreFieldCommits;

        // 문제 목록(배치가 바뀔 때 바로 다시 읽지 않는다).
        private IReadOnlyList<MapLayoutIssue> problems = Array.Empty<MapLayoutIssue>();
        private HashSet<string> problemNames = new HashSet<string>();
        private int problemsRevision = -1;
        private double lastChangeTime;

        // 캔버스 끌기.
        private enum DragMode
        {
            None,
            Pending,
            Move,
            Resize,
            Rotate,
            Pan,
        }

        [NonSerialized] private DragMode drag;
        private MapGrip dragGrip;
        private Vector2 dragStartMouse;
        private Vector2 grabOffset;
        private bool cycleOnClick;
        [NonSerialized] private bool dragGroupOpen;
        private Vector2 lastClickMouse = new Vector2(float.NaN, float.NaN);
        private Rect canvasRect;
        private Vector2 mousePlan;
        private bool mouseInCanvas;

        [NonSerialized] private GUIStyle labelStyle;
        [NonSerialized] private GUIStyle smallLabelStyle;

        [MenuItem("Game/Tools/맵 편집")]
        private static void Open()
        {
            GetWindow<MapEditorWindow>(Title).Show();
        }

        /// <summary>지금 세션(읽지 못했으면 null). 확인 스크립트와 테스트가 창과 같은 경로로 편집할 때 쓴다.</summary>
        internal MapLayoutEditSession Session => session;

        /// <summary>고른 물체 이름(없으면 null).</summary>
        internal string Selected => selected;

        internal IReadOnlyList<MapLayoutIssue> ShownProblems => problems;

        private float Snap => SnapSteps[Mathf.Clamp(snapChoice, 0, SnapSteps.Length - 1)];
        private float RotateSnap => RotateSnapSteps[Mathf.Clamp(rotateSnapChoice, 0, RotateSnapSteps.Length - 1)];

        private void OnEnable()
        {
            titleContent = new GUIContent(Title);
            minSize = new Vector2(820f, 480f);
            wantsMouseMove = true;
            saveChangesMessage = "맵 배치에 저장하지 않은 변경이 있습니다. 저장할까요?";
            store = new MapLayoutFileStore(layoutPath);
            if (!viewReady)
            {
                // 첫 그리기에서 전체 보기로 맞추기 전까지 쓸 값(0으로 나누지 않게).
                view = new MapView(Vector2.zero, 12f);
            }

            if (keptText != null && TryRestore())
            {
                return;
            }

            OpenFromFile();
        }

        private void OnDisable()
        {
            EndDrag(cancel: false);
            if (session != null)
            {
                keptText = session.Text;
                keptSavedText = session.SavedText;
                keptFileText = store.KnownText;
            }
        }

        private void OnFocus()
        {
            // 대화 상자는 포커스 이벤트 안에서 띄우지 않고 다음 틈에 띄운다.
            EditorApplication.delayCall += CheckOutsideChange;
        }

        private void OnLostFocus()
        {
            EndDrag(cancel: false);
        }

        private void OnInspectorUpdate()
        {
            // 드래그 중 멈춰 있으면 문제 목록을 다시 읽도록 그린다.
            if (session != null && problemsRevision != session.Revision)
            {
                Repaint();
            }
        }

        public override void SaveChanges()
        {
            SaveNow();
            base.SaveChanges();
        }

        // ---- 확인 스크립트·테스트용 진입점(창의 버튼과 같은 일) ----

        /// <summary>배치 파일 경로를 바꾸고 그 파일을 새로 읽는다.</summary>
        internal void UseLayoutFile(string path)
        {
            layoutPath = path;
            store = new MapLayoutFileStore(path);
            OpenFromFile();
        }

        /// <summary>물체를 고른다(없는 이름이면 고르지 않은 상태). 숫자 칸의 포커스를 푼다.</summary>
        internal void Select(string name)
        {
            if (name != null && (session == null || !session.TryGetProp(name, out _)))
            {
                name = null;
            }

            if (name == selected)
            {
                return;
            }

            selected = name;
            renameError = null;
            ReleaseFocus();
            Repaint();
        }

        /// <summary>저장 버튼: 파일에 쓰고 결과를 알린다. 저장한 배치의 문제를 돌려준다.</summary>
        internal IReadOnlyList<MapLayoutIssue> SaveNow()
        {
            if (session == null)
            {
                return Array.Empty<MapLayoutIssue>();
            }

            var saved = store.Save(session);
            hasUnsavedChanges = session.IsDirty;
            RefreshProblems(force: true);
            ShowNotification(new GUIContent(saved.Problems.Count == 0
                ? "저장했습니다."
                : $"저장했습니다. 문제 {saved.Problems.Count}개가 남아 있습니다(맵 다시 만들기는 멈춥니다)."));
            return saved.Problems;
        }

        /// <summary>"맵 다시 만들기": 저장 안 한 변경이 있으면 먼저 저장하고 빌더를 돌려 결과를 창에 남긴다.</summary>
        internal MapBuildResult RebuildNow()
        {
            if (session != null && session.IsDirty)
            {
                SaveNow();
            }

            var result = LoadingDockBuilder.BuildForEditor(layoutPath);
            hasBuildResult = true;
            buildStatus = result.Status;
            buildMessage = result.Message;
            buildProblems = result.Problems.ToList();
            showBuildProblems = true;
            Repaint();
            return result;
        }

        /// <summary>보이는 영역을 맵 전체로.</summary>
        internal void FrameAll()
        {
            if (session == null)
            {
                return;
            }

            var layout = session.Layout;
            var size = canvasRect.width > 10f ? canvasRect.size : new Vector2(position.width - SidePanelWidth, position.height - 90f);
            view = MapView.Fit(new MapRect(-1f, -1f, layout.Width + layout.EntranceAlcoveDepth + 1f, layout.Depth + 1f), size, 24f);
            viewReady = true;
            Repaint();
        }

        // ---- 그리기 ----

        private void OnGUI()
        {
            EnsureStyles();
            if (clearFocus)
            {
                clearFocus = false;
                ReleaseFocus();
            }

            if (session == null)
            {
                DrawLoadError();
                RunPending();
                return;
            }

            if (!viewReady && Event.current.type == EventType.Repaint)
            {
                Later(FrameAll);
            }

            if (Event.current.type == EventType.Layout)
            {
                RefreshProblems(force: false);
                hasUnsavedChanges = session.IsDirty;
            }

            DrawToolbar();
            DrawBuildResult();
            using (new EditorGUILayout.HorizontalScope())
            {
                var canvas = GUILayoutUtility.GetRect(100f, 100f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                if (Event.current.type == EventType.Repaint)
                {
                    canvasRect = canvas;
                }

                DrawSidePanel();
            }

            DrawStatusBar();

            // 캔버스는 모든 GUILayout 컨트롤 뒤에 그리고 입력을 받는다.
            HandleCanvasInput();
            HandleKeys();
            if (Event.current.type == EventType.Repaint)
            {
                DrawCanvas();
                if (ignoreFieldCommits > 0)
                {
                    ignoreFieldCommits--;
                }
            }

            RunPending();
        }

        private void DrawLoadError()
        {
            EditorGUILayout.HelpBox($"배치 파일을 열지 못했습니다.\n{loadError}", MessageType.Error);
            if (GUILayout.Button("다시 읽기", GUILayout.Width(120f)))
            {
                Later(OpenFromFile);
            }
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var saveLabel = session.IsDirty ? "저장 *" : "저장";
                if (GUILayout.Button(new GUIContent(saveLabel, "배치 파일에 씁니다(Ctrl+S)."), EditorStyles.toolbarButton,
                        GUILayout.Width(60f)))
                {
                    Later(() => SaveNow());
                }

                if (GUILayout.Button(new GUIContent("파일에서 다시 읽기", "저장하지 않은 변경을 버리고 파일 내용으로 돌아갑니다."),
                        EditorStyles.toolbarButton, GUILayout.Width(110f)))
                {
                    Later(ReloadAsked);
                }

                GUILayout.Space(8f);
                using (new EditorGUI.DisabledScope(!session.CanUndo))
                {
                    var tip = session.UndoLabel == null ? "되돌릴 것이 없습니다." : $"되돌리기: {session.UndoLabel} (Ctrl+Z)";
                    if (GUILayout.Button(new GUIContent("↶ 되돌리기", tip), EditorStyles.toolbarButton, GUILayout.Width(76f)))
                    {
                        Later(UndoCommand);
                    }
                }

                using (new EditorGUI.DisabledScope(!session.CanRedo))
                {
                    var tip = session.RedoLabel == null ? "다시 할 것이 없습니다." : $"다시 하기: {session.RedoLabel} (Ctrl+Y)";
                    if (GUILayout.Button(new GUIContent("↷ 다시 하기", tip), EditorStyles.toolbarButton, GUILayout.Width(76f)))
                    {
                        Later(RedoCommand);
                    }
                }

                GUILayout.Label(session.UndoLabel == null ? "" : $"되돌릴 일: {session.UndoLabel}", EditorStyles.miniLabel,
                    GUILayout.MinWidth(80f));
                GUILayout.FlexibleSpace();

                GUILayout.Label("격자", EditorStyles.miniLabel);
                snapChoice = EditorGUILayout.Popup(snapChoice, SnapLabels, EditorStyles.toolbarPopup, GUILayout.Width(56f));
                GUILayout.Label("회전", EditorStyles.miniLabel);
                rotateSnapChoice = EditorGUILayout.Popup(rotateSnapChoice, RotateSnapLabels, EditorStyles.toolbarPopup,
                    GUILayout.Width(48f));
                GUILayout.Space(8f);

                visible = FloorToggle(visible, MapFloorLevels.Floor1, "1F");
                visible = FloorToggle(visible, MapFloorLevels.Floor15, "1.5F");
                visible = FloorToggle(visible, MapFloorLevels.Floor2, "2F");
                GUILayout.Space(8f);
                if (GUILayout.Button("전체 보기", EditorStyles.toolbarButton, GUILayout.Width(60f)))
                {
                    Later(FrameAll);
                }

                GUILayout.Space(8f);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    var tip = EditorApplication.isPlayingOrWillChangePlaymode
                        ? "플레이 중에는 맵을 다시 만들 수 없습니다."
                        : "저장한 뒤 맵 프리팹과 개발 씬(LoadingDockDev)을 다시 만듭니다. 적 길(NavMesh)은 플레이를 시작할 때 새 맵으로 굽습니다.";
                    if (GUILayout.Button(new GUIContent("맵 다시 만들기", tip), EditorStyles.toolbarButton, GUILayout.Width(90f)))
                    {
                        // 빌더는 씬을 바꾸므로 그리기 안이 아니라 다음 틈에 돌린다.
                        Later(() => EditorApplication.delayCall += () => RebuildNow());
                    }

                    if (GUILayout.Button(new GUIContent("확인용 씬 열기", "LoadingDockDev 씬을 엽니다. 플레이하면 적이 새 배치로 거점까지 오는지 볼 수 있습니다."),
                            EditorStyles.toolbarButton, GUILayout.Width(86f)))
                    {
                        Later(() => EditorApplication.delayCall += OpenDevScene);
                    }
                }
            }
        }

        private static MapFloorLevels FloorToggle(MapFloorLevels levels, MapFloorLevels level, string label)
        {
            var on = GUILayout.Toggle((levels & level) != 0, new GUIContent(label, $"{label}의 물체를 보이고 고를 수 있게 합니다."),
                EditorStyles.toolbarButton, GUILayout.Width(36f));
            return on ? levels | level : levels & ~level;
        }

        private void DrawBuildResult()
        {
            if (!hasBuildResult)
            {
                return;
            }

            var type = buildStatus == MapBuildStatus.Built ? MessageType.Info
                : buildStatus == MapBuildStatus.Cancelled ? MessageType.Warning : MessageType.Error;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox(buildMessage, type);
                if (GUILayout.Button("닫기", GUILayout.Width(44f), GUILayout.Height(38f)))
                {
                    Later(() => hasBuildResult = false);
                }
            }

            if (buildProblems.Count > 0)
            {
                showBuildProblems = EditorGUILayout.Foldout(showBuildProblems, $"멈춘 이유 {buildProblems.Count}개", true);
                if (showBuildProblems)
                {
                    foreach (var problem in buildProblems.Take(8))
                    {
                        EditorGUILayout.LabelField("• " + problem, EditorStyles.wordWrappedMiniLabel);
                    }

                    if (buildProblems.Count > 8)
                    {
                        EditorGUILayout.LabelField($"… 외 {buildProblems.Count - 8}개(오른쪽 문제 목록에서 볼 수 있습니다)", EditorStyles.miniLabel);
                    }
                }
            }
        }

        private void DrawSidePanel()
        {
            using (var scroll = new EditorGUILayout.ScrollViewScope(sideScroll, GUILayout.Width(SidePanelWidth)))
            {
                sideScroll = scroll.scrollPosition;
                DrawSelection();
                EditorGUILayout.Space(6f);
                DrawAdd();
                EditorGUILayout.Space(6f);
                DrawProblemList();
            }
        }

        private void DrawSelection()
        {
            EditorGUILayout.LabelField("고른 물체", EditorStyles.boldLabel);
            if (selected == null || !session.TryGetProp(selected, out var prop))
            {
                EditorGUILayout.HelpBox("평면도에서 물체를 누르면 고릅니다. 같은 자리를 다시 누르면 겹친 다음 물체를 고릅니다.\n" +
                    "끌기: 옮기기 · 흰 네모: 크기 · 위 동그라미: 회전 · Q/E: 15도 · Delete: 지우기 · Ctrl+D: 복제", MessageType.None);
                return;
            }

            var target = prop.Name;
            var name = EditorGUILayout.DelayedTextField("이름", prop.Name);
            if (name != prop.Name && AcceptField())
            {
                Later(() =>
                {
                    if (session.RenameProp(target, name, out var error))
                    {
                        selected = name;
                        renameError = null;
                    }
                    else
                    {
                        renameError = error;
                    }
                });
            }

            if (renameError != null)
            {
                EditorGUILayout.HelpBox(renameError, MessageType.Warning);
            }

            EditorGUILayout.LabelField("종류", $"{KindLabel(prop.Kind)} ({prop.Kind}) · {LevelLabel(session.LevelOf(target))}");
            var x = NumberField("가운데 x (m)", prop.Area.CenterX, out var xChanged);
            var y = NumberField("가운데 y (m)", prop.Area.CenterY, out var yChanged);
            if ((xChanged || yChanged) && AcceptField())
            {
                Later(() => session.MoveProp(target, x, y));
            }

            var sizeX = NumberField("가로 (m)", prop.Area.SizeX, out var sizeXChanged);
            var sizeY = NumberField("세로 (m)", prop.Area.SizeY, out var sizeYChanged);
            if ((sizeXChanged || sizeYChanged) && AcceptField())
            {
                if (prop.Kind == PropKind.IcePillar)
                {
                    // 원기둥은 정사각형을 지킨다: 바꾼 칸의 값을 두 축에 쓴다.
                    var size = sizeXChanged ? sizeX : sizeY;
                    sizeX = sizeY = size;
                }

                Later(() => session.ResizeProp(target, sizeX, sizeY));
            }

            var height = NumberField("높이 (m)", prop.Height, out var heightChanged);
            if (heightChanged && AcceptField())
            {
                Later(() => session.SetPropHeight(target, height));
            }

            var canRotate = MapLayoutValidator.CanRotate(prop.Kind);
            using (new EditorGUI.DisabledScope(!canRotate))
            {
                var rotation = NumberField("회전 (도)", prop.Rotation, out var rotationChanged);
                if (rotationChanged && AcceptField())
                {
                    Later(() => session.RotateProp(target, rotation));
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(EditorGUIUtility.labelWidth);
                    if (GUILayout.Button($"−{RotateStep:0}° (Q)"))
                    {
                        Later(() => RotateBy(-RotateStep));
                    }

                    if (GUILayout.Button($"+{RotateStep:0}° (E)"))
                    {
                        Later(() => RotateBy(RotateStep));
                    }
                }
            }

            if (!canRotate)
            {
                EditorGUILayout.HelpBox(NoRotateReason(prop.Kind) + (prop.Rotation != 0f ? " 지금 회전은 0으로 되돌릴 수 있습니다." : ""),
                    MessageType.None);
                if (prop.Rotation != 0f && GUILayout.Button("회전 0으로"))
                {
                    Later(() => session.RotateProp(target, 0f));
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("복제 (Ctrl+D)"))
                {
                    Later(DuplicateSelected);
                }

                if (GUILayout.Button("지우기 (Delete)"))
                {
                    Later(DeleteSelected);
                }
            }

            var own = problems.Where(issue => issue.ObjectNames.Contains(target)).ToList();
            if (own.Count > 0)
            {
                EditorGUILayout.LabelField($"이 물체의 문제 {own.Count}개", EditorStyles.boldLabel);
                foreach (var issue in own)
                {
                    EditorGUILayout.HelpBox(issue.Message, MessageType.Warning);
                }
            }
        }

        private void DrawAdd()
        {
            EditorGUILayout.LabelField("물체 더하기", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                addKindChoice = EditorGUILayout.Popup(Mathf.Clamp(addKindChoice, 0, Kinds.Length - 1),
                    Kinds.Select(KindLabel).ToArray());
                if (GUILayout.Button("보이는 곳 가운데에 더하기", GUILayout.Width(160f)))
                {
                    var kind = Kinds[Mathf.Clamp(addKindChoice, 0, Kinds.Length - 1)];
                    Later(() => AddAtViewCenter(kind));
                }
            }

            EditorGUILayout.LabelField("크기·높이는 지금 맵의 같은 종류를 따릅니다. 갠트리 기둥은 보 아래에, 높이는 보까지 맞춥니다.",
                EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawProblemList()
        {
            var stale = problemsRevision != session.Revision;
            EditorGUILayout.LabelField(problems.Count == 0 ? "문제 없음" : $"문제 {problems.Count}개" + (stale ? " (다시 검사 중)" : ""),
                EditorStyles.boldLabel);
            if (problems.Count == 0)
            {
                EditorGUILayout.HelpBox("배치 규칙을 모두 지킵니다. 저장하고 맵을 다시 만들 수 있습니다.", MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField("누르면 관련 물체를 고르고 그리로 옮깁니다. 문제가 있어도 저장은 되지만 맵 다시 만들기는 멈춥니다.",
                EditorStyles.wordWrappedMiniLabel);
            foreach (var issue in problems)
            {
                if (GUILayout.Button(issue.Message, EditorStyles.helpBox))
                {
                    var target = issue;
                    Later(() => FocusIssue(target));
                }
            }
        }

        private void DrawStatusBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (mouseInCanvas)
                {
                    var level = session.LevelAt(mousePlan.x, mousePlan.y);
                    GUILayout.Label($"x {mousePlan.x:0.00}, y {mousePlan.y:0.00} · {LevelLabel(level)} (바닥 {session.Layout.FloorAt(mousePlan.x, mousePlan.y):0.##}m)",
                        EditorStyles.miniLabel, GUILayout.Width(300f));
                }
                else
                {
                    GUILayout.Label("", EditorStyles.miniLabel, GUILayout.Width(300f));
                }

                GUILayout.Label($"확대 {view.Zoom:0.#}px/m · 휠: 확대 · 가운데 버튼이나 Alt+끌기: 이동", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label(System.IO.Path.GetFileName(layoutPath) + (session.IsDirty ? " (저장 안 됨)" : ""), EditorStyles.miniLabel);
            }
        }

        // ---- 캔버스 그리기 ----

        private void DrawCanvas()
        {
            var layout = session.Layout;
            EditorGUI.DrawRect(canvasRect, new Color(0.11f, 0.11f, 0.12f));
            GUI.BeginClip(canvasRect);
            try
            {
                var ground = new MapRect(0f, 0f, layout.Width, layout.Depth);
                Fill(Corners(ground), GroundColor);
                DrawGrid(layout);

                foreach (var block in layout.Floors.OrderBy(block => block.Top))
                {
                    Fill(Corners(block.Area), block.Top >= layout.Floor2 ? Floor2Color : Floor15Color);
                    Label(block.Area, block.Name, new Color(1f, 1f, 1f, 0.35f), small: true, top: true);
                }

                foreach (var ramp in layout.Ramps)
                {
                    Fill(Corners(ramp.Area), StairsColor * new Color(1f, 1f, 1f, 0.8f));
                    DrawRampArrow(ramp);
                }

                foreach (var beam in layout.GantryBeams)
                {
                    Fill(Corners(beam), BeamColor);
                }

                DrawEntrances(layout);
                Fill(Corners(layout.Gate), GateColor);
                Label(layout.Gate, "거점", Color.black, small: false, top: false);
                Outline(Corners(layout.RespawnZone), RespawnColor, 2f);
                Label(layout.RespawnZone, "부활 구역", RespawnColor, small: true, top: false);
                Disc(new Vector2(layout.TreeFoliage.CenterX, layout.TreeFoliage.CenterY), layout.TreeFoliage.SizeX * 0.5f,
                    new Color(TreeColor.r, TreeColor.g, TreeColor.b, 0.6f));
                Disc(new Vector2(layout.TreeTrunk.CenterX, layout.TreeTrunk.CenterY), layout.TreeTrunk.SizeX * 0.5f,
                    new Color(0.52f, 0.3f, 0.18f));

                foreach (var railing in layout.Railings)
                {
                    Fill(Corners(railing.Area), RailingColor);
                }

                Outline(Corners(ground), new Color(0.05f, 0.05f, 0.05f), 3f);
                DrawProps(layout);
                DrawSelectionHandles();
            }
            finally
            {
                GUI.EndClip();
            }
        }

        private void DrawGrid(MapLayout layout)
        {
            var step = view.Zoom >= 14f ? 1f : 5f;
            var major = 5f;
            var minor = new Color(1f, 1f, 1f, 0.05f);
            var strong = new Color(1f, 1f, 1f, 0.14f);
            for (var x = 0f; x <= layout.Width + 1e-3f; x += step)
            {
                Line(new Vector2(x, 0f), new Vector2(x, layout.Depth), Mathf.Repeat(x, major) < 1e-3f ? strong : minor, 1f);
                if (Mathf.Repeat(x, 10f) < 1e-3f)
                {
                    var at = view.ToCanvas(new Vector2(x, 0f));
                    GUI.Label(new Rect(at.x + 2f, Mathf.Max(at.y - 14f, 0f), 40f, 14f), $"{x:0}", smallLabelStyle);
                }
            }

            for (var y = 0f; y <= layout.Depth + 1e-3f; y += step)
            {
                Line(new Vector2(0f, y), new Vector2(layout.Width, y), Mathf.Repeat(y, major) < 1e-3f ? strong : minor, 1f);
                if (Mathf.Repeat(y, 10f) < 1e-3f)
                {
                    var at = view.ToCanvas(new Vector2(0f, y));
                    GUI.Label(new Rect(Mathf.Max(at.x - 22f, 0f), at.y - 7f, 22f, 14f), $"{y:0}", smallLabelStyle);
                }
            }
        }

        private void DrawRampArrow(Ramp ramp)
        {
            var area = ramp.Area;
            // 높은 쪽에서 낮은 쪽으로(MapLayoutValidator.CheckRamps와 같은 방향).
            var (from, to) = ramp.DescendsAlongX
                ? (new Vector2(area.MinX + area.SizeX * 0.2f, area.CenterY), new Vector2(area.MaxX - area.SizeX * 0.2f, area.CenterY))
                : (new Vector2(area.CenterX, area.MinY + area.SizeY * 0.2f), new Vector2(area.CenterX, area.MaxY - area.SizeY * 0.2f));
            var color = new Color(0.15f, 0.15f, 0.15f);
            Line(from, to, color, 3f);
            var direction = (to - from).normalized;
            var side = new Vector2(-direction.y, direction.x);
            var head = Mathf.Min(area.SizeX, area.SizeY) * 0.2f;
            Line(to, to - direction * head + side * head * 0.6f, color, 3f);
            Line(to, to - direction * head - side * head * 0.6f, color, 3f);
            Label(area, $"{ramp.Name}\n{ramp.High:0.#}m → {ramp.Low:0.#}m", new Color(0.1f, 0.1f, 0.1f), small: true, top: true);
        }

        private void DrawEntrances(MapLayout layout)
        {
            var radius = layout.EntranceSpawnSpread + MapLayoutValidator.PotbellyRadius;
            foreach (var entrance in layout.Entrances)
            {
                var gap = new MapRect(layout.Width, entrance.MinY, layout.Width + layout.EntranceAlcoveDepth, entrance.MaxY);
                Fill(Corners(gap), EntranceColor);
                Fill(Corners(entrance.Area), new Color(EntranceColor.r, EntranceColor.g, EntranceColor.b, 0.25f));
                var center = new Vector2(layout.EntranceSpawnX, entrance.CenterY);
                Circle(center, radius, EntranceColor, 2f);
                Label(gap, $"입구 {entrance.Number}", Color.black, small: true, top: false);
            }
        }

        private void DrawProps(MapLayout layout)
        {
            foreach (var prop in layout.Props)
            {
                var level = session.LevelAt(prop.Area.CenterX, prop.Area.CenterY);
                var shown = (level & visible) != 0;
                var color = KindColor(prop.Kind);
                color.a = shown ? 0.95f : 0.12f;
                var footprint = prop.Footprint;
                if (prop.Kind == PropKind.IcePillar)
                {
                    Disc(new Vector2(footprint.CenterX, footprint.CenterY), prop.Area.SizeX * 0.5f, color);
                }
                else
                {
                    Fill(footprint.Corners(), color);
                }

                var problem = problemNames.Contains(prop.Name);
                var edge = problem ? new Color(ProblemColor.r, ProblemColor.g, ProblemColor.b, shown ? 1f : 0.35f) : new Color(0f, 0f, 0f, 0.6f);
                if (problem || shown)
                {
                    if (prop.Kind == PropKind.IcePillar)
                    {
                        Circle(new Vector2(footprint.CenterX, footprint.CenterY), prop.Area.SizeX * 0.5f, edge, problem ? 3f : 1f);
                    }
                    else
                    {
                        if (problem)
                        {
                            Outline(footprint.Corners(), new Color(0f, 0f, 0f, edge.a), 6f);
                        }

                        Outline(footprint.Corners(), edge, problem ? 3f : 1f);
                    }
                }

                if (shown && view.Zoom >= 9f)
                {
                    Label(footprint.Bounds, problem ? "! " + prop.Name : prop.Name, Color.white, small: true, top: false);
                }
            }
        }

        private void DrawSelectionHandles()
        {
            if (selected == null || !session.TryGetProp(selected, out var prop))
            {
                return;
            }

            var footprint = prop.Footprint;
            Outline(footprint.Corners(), SelectedColor, 3f);
            var half = 4f;
            foreach (var (_, plan) in MapCanvasMath.ResizeGrips(footprint))
            {
                var at = view.ToCanvas(plan);
                var rect = new Rect(at.x - half, at.y - half, half * 2f, half * 2f);
                EditorGUI.DrawRect(rect, Color.black);
                EditorGUI.DrawRect(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), Color.white);
            }

            if (MapLayoutValidator.CanRotate(prop.Kind))
            {
                var top = footprint.ToPlan(0f, -footprint.HalfY);
                var grip = MapCanvasMath.RotateGripPlan(footprint, view.Zoom);
                Line(top, grip, SelectedColor, 2f);
                Handles.color = new Color(0.3f, 0.8f, 1f);
                Handles.DrawSolidDisc(view.ToCanvas(grip), Vector3.forward, 6f);
                Handles.color = Color.white;
                Handles.DrawWireDisc(view.ToCanvas(grip), Vector3.forward, 6f);
            }
        }

        private void Fill(IReadOnlyList<Vector2> plan, Color color)
        {
            Handles.color = color;
            Handles.DrawAAConvexPolygon(plan.Select(point => (Vector3)view.ToCanvas(point)).ToArray());
        }

        private void Outline(IReadOnlyList<Vector2> plan, Color color, float width)
        {
            Handles.color = color;
            var points = plan.Select(point => (Vector3)view.ToCanvas(point)).ToList();
            points.Add(points[0]);
            Handles.DrawAAPolyLine(width, points.ToArray());
        }

        private void Line(Vector2 from, Vector2 to, Color color, float width)
        {
            Handles.color = color;
            Handles.DrawAAPolyLine(width, view.ToCanvas(from), view.ToCanvas(to));
        }

        private void Disc(Vector2 center, float radius, Color color)
        {
            Handles.color = color;
            Handles.DrawSolidDisc(view.ToCanvas(center), Vector3.forward, radius * view.Zoom);
        }

        private void Circle(Vector2 center, float radius, Color color, float width)
        {
            Handles.color = color;
            Handles.DrawWireDisc(view.ToCanvas(center), Vector3.forward, radius * view.Zoom, width);
        }

        private void Label(MapRect area, string text, Color color, bool small, bool top)
        {
            var min = view.ToCanvas(new Vector2(area.MinX, area.MinY));
            var max = view.ToCanvas(new Vector2(area.MaxX, area.MaxY));
            var rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            var style = small ? smallLabelStyle : labelStyle;
            style.normal.textColor = color;
            style.alignment = top ? TextAnchor.UpperLeft : TextAnchor.MiddleCenter;
            GUI.Label(rect, text, style);
        }

        private static Vector2[] Corners(MapRect rect)
        {
            return new[]
            {
                new Vector2(rect.MinX, rect.MinY), new Vector2(rect.MaxX, rect.MinY), new Vector2(rect.MaxX, rect.MaxY),
                new Vector2(rect.MinX, rect.MaxY),
            };
        }

        // ---- 캔버스 입력 ----

        private void HandleCanvasInput()
        {
            var e = Event.current;
            var id = GUIUtility.GetControlID(FocusType.Passive);
            var type = e.GetTypeForControl(id);
            var inCanvas = canvasRect.Contains(e.mousePosition);
            var local = e.mousePosition - canvasRect.position;
            if (type == EventType.MouseMove || type == EventType.MouseDrag || type == EventType.MouseDown)
            {
                mouseInCanvas = inCanvas;
                if (inCanvas)
                {
                    mousePlan = view.ToPlan(local);
                }

                if (type == EventType.MouseMove)
                {
                    Repaint();
                }
            }

            switch (type)
            {
                case EventType.ScrollWheel when inCanvas:
                    view = view.ZoomAround(local, e.delta.y > 0f ? 1f / 1.15f : 1.15f);
                    e.Use();
                    break;

                case EventType.MouseDown when inCanvas:
                    GUIUtility.hotControl = id;
                    GUIUtility.keyboardControl = 0;
                    if (e.button == 2 || (e.button == 0 && e.alt))
                    {
                        drag = DragMode.Pan;
                    }
                    else if (e.button == 0)
                    {
                        BeginPointer(view.ToPlan(local), e.mousePosition);
                    }

                    e.Use();
                    break;

                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (drag == DragMode.Pan)
                    {
                        view = view.Pan(e.delta);
                    }
                    else
                    {
                        ContinuePointer(view.ToPlan(local), e.mousePosition);
                    }

                    e.Use();
                    break;

                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    FinishPointer(view.ToPlan(local), e.mousePosition);
                    e.Use();
                    break;
            }
        }

        private void BeginPointer(Vector2 plan, Vector2 mouse)
        {
            dragStartMouse = mouse;
            dragGroupOpen = false;
            if (selected != null && session.TryGetProp(selected, out var prop) && IsShown(prop))
            {
                var grip = MapCanvasMath.HitGrip(prop.Footprint, plan, view.Zoom, MapLayoutValidator.CanRotate(prop.Kind));
                if (grip.Kind == MapGripKind.Rotate || grip.Kind == MapGripKind.Resize)
                {
                    dragGrip = grip;
                    drag = grip.Kind == MapGripKind.Rotate ? DragMode.Rotate : DragMode.Resize;
                    return;
                }
            }

            var candidates = session.PropsAt(plan.x, plan.y, visible);
            if (candidates.Count == 0)
            {
                Select(null);
                drag = DragMode.None;
                return;
            }

            cycleOnClick = selected != null && candidates.Contains(selected)
                && Vector2.Distance(mouse, lastClickMouse) <= ClickSamePlacePixels;
            if (!candidates.Contains(selected))
            {
                Select(candidates[0]);
            }

            session.TryGetProp(selected, out var target);
            grabOffset = plan - new Vector2(target.Area.CenterX, target.Area.CenterY);
            drag = DragMode.Pending;
        }

        private void ContinuePointer(Vector2 plan, Vector2 mouse)
        {
            if (drag == DragMode.None || selected == null || !session.TryGetProp(selected, out var prop))
            {
                return;
            }

            if (!dragGroupOpen)
            {
                if (Vector2.Distance(mouse, dragStartMouse) < DragStartPixels)
                {
                    return;
                }

                var label = drag == DragMode.Rotate ? "돌리기" : drag == DragMode.Resize ? "크기 바꾸기" : "옮기기";
                session.BeginGroup($"{selected} {label}");
                dragGroupOpen = true;
                if (drag == DragMode.Pending)
                {
                    drag = DragMode.Move;
                }
            }

            switch (drag)
            {
                case DragMode.Move:
                    var center = plan - grabOffset;
                    session.MoveProp(selected, center.x, center.y, Snap);
                    break;
                case DragMode.Resize:
                    var (sizeX, sizeY, anchorX, anchorY) = MapCanvasMath.ResizeTarget(prop.Footprint, dragGrip, plan,
                        Mathf.Max(MapLayoutValidator.MinPropSize, Snap), prop.Kind == PropKind.IcePillar);
                    if (prop.Kind == PropKind.IcePillar)
                    {
                        // 원기둥은 정사각형이라 크기가 두 축에서 함께 바뀐다. 두 축 모두 잡은 쪽 반대를 고정해 가운데가 한쪽으로만 밀리게 한다.
                        anchorX = dragGrip.X != 0 ? anchorX : MapResizeAnchor.Center;
                        anchorY = dragGrip.Y != 0 ? anchorY : MapResizeAnchor.Center;
                    }

                    session.ResizeProp(selected, sizeX, sizeY, anchorX, anchorY, Snap);
                    break;
                case DragMode.Rotate:
                    var rotation = MapCanvasMath.RotationTowards(new Vector2(prop.Footprint.CenterX, prop.Footprint.CenterY), plan,
                        prop.Rotation);
                    session.RotateProp(selected, rotation, RotateSnap);
                    break;
            }

            lastChangeTime = EditorApplication.timeSinceStartup;
        }

        private void FinishPointer(Vector2 plan, Vector2 mouse)
        {
            var wasClick = !dragGroupOpen && drag == DragMode.Pending;
            EndDrag(cancel: false);
            if (wasClick)
            {
                if (cycleOnClick)
                {
                    Select(MapCanvasMath.NextCandidate(session.PropsAt(plan.x, plan.y, visible), selected));
                }

                lastClickMouse = mouse;
            }
        }

        private void EndDrag(bool cancel)
        {
            if (dragGroupOpen && session != null)
            {
                if (cancel)
                {
                    session.CancelGroup();
                }
                else
                {
                    session.EndGroup();
                }
            }

            dragGroupOpen = false;
            drag = DragMode.None;
            if (GUIUtility.hotControl != 0 && cancel)
            {
                GUIUtility.hotControl = 0;
            }

            lastChangeTime = 0;
        }

        private void HandleKeys()
        {
            var e = Event.current;
            if ((e.type == EventType.ValidateCommand || e.type == EventType.ExecuteCommand)
                && (e.commandName == "SoftDelete" || e.commandName == "Delete" || e.commandName == "Duplicate")
                && !EditorGUIUtility.editingTextField && selected != null)
            {
                if (e.type == EventType.ExecuteCommand)
                {
                    Later(e.commandName == "Duplicate" ? (Action)DuplicateSelected : DeleteSelected);
                }

                e.Use();
                return;
            }

            if (e.type != EventType.KeyDown || EditorGUIUtility.editingTextField)
            {
                return;
            }

            switch (e.keyCode)
            {
                case KeyCode.Escape when drag != DragMode.None:
                    EndDrag(cancel: true);
                    e.Use();
                    break;
                case KeyCode.Escape when selected != null:
                    Select(null);
                    e.Use();
                    break;
                case KeyCode.Q when !e.control && !e.command:
                    Later(() => RotateBy(-RotateStep));
                    e.Use();
                    break;
                case KeyCode.E when !e.control && !e.command:
                    Later(() => RotateBy(RotateStep));
                    e.Use();
                    break;
                case KeyCode.Delete:
                case KeyCode.Backspace when e.command:
                    Later(DeleteSelected);
                    e.Use();
                    break;
                case KeyCode.F when !e.control && !e.command:
                    Later(FrameSelectedOrAll);
                    e.Use();
                    break;
            }
        }

        // ---- 창 컨텍스트 단축키 ----

        [Shortcut("Game/Map Editor/Undo", typeof(MapEditorWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments arguments) => (arguments.context as MapEditorWindow)?.Later(((MapEditorWindow)arguments.context).UndoCommand);

        [Shortcut("Game/Map Editor/Redo", typeof(MapEditorWindow), KeyCode.Y, ShortcutModifiers.Action)]
        private static void RedoShortcut(ShortcutArguments arguments) => (arguments.context as MapEditorWindow)?.Later(((MapEditorWindow)arguments.context).RedoCommand);

        [Shortcut("Game/Map Editor/Redo (Shift+Z)", typeof(MapEditorWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShiftShortcut(ShortcutArguments arguments) => (arguments.context as MapEditorWindow)?.Later(((MapEditorWindow)arguments.context).RedoCommand);

        [Shortcut("Game/Map Editor/Save", typeof(MapEditorWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments arguments) => (arguments.context as MapEditorWindow)?.Later(() => ((MapEditorWindow)arguments.context).SaveNow());

        [Shortcut("Game/Map Editor/Duplicate", typeof(MapEditorWindow), KeyCode.D, ShortcutModifiers.Action)]
        private static void DuplicateShortcut(ShortcutArguments arguments) => (arguments.context as MapEditorWindow)?.Later(((MapEditorWindow)arguments.context).DuplicateSelected);

        // ---- 명령 ----

        private void UndoCommand()
        {
            EndDrag(cancel: false);
            ReleaseFocus();
            session?.Undo();
            KeepSelection();
        }

        private void RedoCommand()
        {
            EndDrag(cancel: false);
            ReleaseFocus();
            session?.Redo();
            KeepSelection();
        }

        private void RotateBy(float degrees)
        {
            if (selected == null || !session.TryGetProp(selected, out var prop))
            {
                return;
            }

            if (!MapLayoutValidator.CanRotate(prop.Kind))
            {
                ShowNotification(new GUIContent(NoRotateReason(prop.Kind)));
                return;
            }

            session.RotateProp(selected, prop.Rotation + degrees, RotateSnap);
        }

        private void DeleteSelected()
        {
            if (selected != null && session.RemoveProp(selected))
            {
                Select(null);
            }
        }

        private void DuplicateSelected()
        {
            if (selected == null || !session.TryGetProp(selected, out var prop))
            {
                return;
            }

            // 원래 물체 옆(오른쪽 아래로 한 칸)에 놓는다.
            var step = Mathf.Max(Snap, 1f);
            var copy = session.DuplicateProp(selected, prop.Area.CenterX + step, prop.Area.CenterY + step, Snap);
            if (copy != null)
            {
                Select(copy);
            }
        }

        private void AddAtViewCenter(PropKind kind)
        {
            var center = view.ToPlan(canvasRect.size * 0.5f);
            var layout = session.Layout;
            center.x = Mathf.Clamp(center.x, 1f, layout.Width - 1f);
            center.y = Mathf.Clamp(center.y, 1f, layout.Depth - 1f);
            var (sizeX, sizeY, height) = MapPropDefaults.For(layout, kind, center.x, center.y);
            var name = session.AddProp(kind, center.x, center.y, sizeX, sizeY, height, Snap);
            if (name != null)
            {
                Select(name);
            }
        }

        private void FocusIssue(MapLayoutIssue issue)
        {
            var layout = session.Layout;
            foreach (var name in issue.ObjectNames)
            {
                if (session.TryGetProp(name, out var prop))
                {
                    if ((session.LevelOf(name) & visible) == 0)
                    {
                        visible |= session.LevelOf(name);
                    }

                    Select(name);
                    CenterOn(new Vector2(prop.Area.CenterX, prop.Area.CenterY));
                    return;
                }
            }

            foreach (var name in issue.ObjectNames)
            {
                var area = layout.Floors.Where(item => item.Name == name).Select(item => (MapRect?)item.Area)
                    .Concat(layout.Ramps.Where(item => item.Name == name).Select(item => (MapRect?)item.Area))
                    .Concat(layout.Railings.Where(item => item.Name == name).Select(item => (MapRect?)item.Area))
                    .FirstOrDefault();
                if (area.HasValue)
                {
                    CenterOn(new Vector2(area.Value.CenterX, area.Value.CenterY));
                    return;
                }
            }

            ShowNotification(new GUIContent("이 문제는 고를 물체가 없습니다(입구·거점 같은 맵 설정 값)."));
        }

        private void FrameSelectedOrAll()
        {
            if (selected != null && session.TryGetProp(selected, out var prop))
            {
                CenterOn(new Vector2(prop.Area.CenterX, prop.Area.CenterY));
            }
            else
            {
                FrameAll();
            }
        }

        private void CenterOn(Vector2 plan)
        {
            view = MapView.CenterOn(plan, canvasRect.size, Mathf.Max(view.Zoom, 18f));
            viewReady = true;
            Repaint();
        }

        private void OpenDevScene()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(LoadingDockBuilder.ScenePath);
            }
        }

        // ---- 파일 ----

        private void OpenFromFile()
        {
            try
            {
                SetSession(store.Open());
                loadError = null;
            }
            catch (InvalidOperationException exception)
            {
                SetSession(null);
                loadError = exception.Message;
            }
        }

        private bool TryRestore()
        {
            try
            {
                var restored = new MapLayoutEditSession(MapLayoutJson.Parse(keptText));
                if (keptSavedText != null)
                {
                    restored.MarkSaved(keptSavedText);
                }

                store.Restore(keptFileText);
                SetSession(restored);
                return true;
            }
            catch (Exception exception) when (exception is FormatException || exception is ArgumentException)
            {
                return false;
            }
            finally
            {
                keptText = null;
                keptSavedText = null;
                keptFileText = null;
            }
        }

        private void ReloadAsked()
        {
            if (session != null && session.IsDirty && !EditorUtility.DisplayDialog(Title,
                    "저장하지 않은 변경을 버리고 파일에서 다시 읽을까요?", "버리고 다시 읽기", "취소"))
            {
                return;
            }

            OpenFromFile();
        }

        private void CheckOutsideChange()
        {
            if (this == null || store == null || !store.ChangedOutside())
            {
                return;
            }

            var dirty = session != null && session.IsDirty;
            var message = "배치 파일이 이 창 밖에서 바뀌었습니다(git pull 등). 파일에서 다시 읽을까요?"
                + (dirty ? "\n다시 읽으면 이 창에서 저장하지 않은 변경은 사라집니다." : "");
            if (EditorUtility.DisplayDialog(Title, message, "다시 읽기", "지금 것 유지"))
            {
                OpenFromFile();
            }
            else
            {
                store.AcceptOutsideChange();
            }
        }

        private void SetSession(MapLayoutEditSession next)
        {
            if (session != null)
            {
                session.Changed -= OnSessionChanged;
                session.StateChanged -= OnSessionStateChanged;
            }

            EndDrag(cancel: false);
            session = next;
            problemsRevision = -1;
            problems = Array.Empty<MapLayoutIssue>();
            problemNames = new HashSet<string>();
            if (session != null)
            {
                session.Changed += OnSessionChanged;
                session.StateChanged += OnSessionStateChanged;
                hasUnsavedChanges = session.IsDirty;
                RefreshProblems(force: true);
            }

            KeepSelection();
            ReleaseFocus();
            Repaint();
        }

        private void OnSessionChanged()
        {
            lastChangeTime = EditorApplication.timeSinceStartup;
            Repaint();
        }

        private void OnSessionStateChanged()
        {
            hasUnsavedChanges = session != null && session.IsDirty;
            Repaint();
        }

        // ---- 도움 ----

        private void RefreshProblems(bool force)
        {
            if (session == null || problemsRevision == session.Revision)
            {
                return;
            }

            var dragging = dragGroupOpen;
            if (!force && dragging && EditorApplication.timeSinceStartup - lastChangeTime < ProblemsIdleSeconds)
            {
                return;
            }

            problems = session.Problems;
            problemNames = new HashSet<string>(problems.SelectMany(issue => issue.ObjectNames));
            problemsRevision = session.Revision;
        }

        private void KeepSelection()
        {
            if (selected != null && (session == null || !session.TryGetProp(selected, out _)))
            {
                selected = null;
            }
        }

        private bool IsShown(Prop prop)
        {
            return (session.LevelAt(prop.Area.CenterX, prop.Area.CenterY) & visible) != 0;
        }

        /// <summary>
        /// 숫자 칸. 파일 값의 float 끝자리(2.700001)가 보이지 않게 소수 넷째 자리로 반올림해 보이고, 사용자가 값을 바꿨을 때만 changed다
        /// (반올림한 값을 그대로 두면 원래 값이 바뀌지 않는다).
        /// </summary>
        private static float NumberField(string label, float value, out bool changed)
        {
            var shown = (float)Math.Round(value, 4);
            var result = EditorGUILayout.DelayedFloatField(label, shown);
            changed = result != shown;
            return changed ? result : value;
        }

        // 고른 물체가 막 바뀐 뒤의 숫자 칸 값은 이전 물체에 입력하던 것이라 버린다.
        private bool AcceptField() => ignoreFieldCommits == 0;

        private void ReleaseFocus()
        {
            GUI.FocusControl(null);
            GUIUtility.keyboardControl = 0;
            EditorGUIUtility.editingTextField = false;
            ignoreFieldCommits = 2;
        }

        private void Later(Action action)
        {
            pending.Add(action);
            Repaint();
        }

        private void RunPending()
        {
            if (pending.Count == 0 || Event.current.type == EventType.Layout)
            {
                return;
            }

            var actions = pending.ToList();
            pending.Clear();
            clearFocus = true;
            foreach (var action in actions)
            {
                action();
            }

            KeepSelection();
            Repaint();
        }

        private void EnsureStyles()
        {
            if (labelStyle != null)
            {
                return;
            }

            labelStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, wordWrap = true, clipping = TextClipping.Clip };
            smallLabelStyle = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true, clipping = TextClipping.Clip };
        }

        private static string KindLabel(PropKind kind)
        {
            switch (kind)
            {
                case PropKind.WoodenCrate:
                    return "나무 상자";
                case PropKind.GiftCrate:
                    return "선물 상자";
                case PropKind.IcePillar:
                    return "얼음 기둥";
                case PropKind.GantryPillar:
                    return "갠트리 기둥";
                case PropKind.Conveyor:
                    return "컨베이어";
                default:
                    return kind.ToString();
            }
        }

        private static Color KindColor(PropKind kind)
        {
            switch (kind)
            {
                case PropKind.WoodenCrate:
                    return new Color(0.62f, 0.42f, 0.22f);
                // 선물 상자는 보라색으로: 빨강은 문제 표시에 쓴다.
                case PropKind.GiftCrate:
                    return new Color(0.6f, 0.38f, 0.78f);
                case PropKind.IcePillar:
                    return new Color(0.45f, 0.6f, 0.95f);
                case PropKind.GantryPillar:
                    return new Color(0.8f, 0.5f, 0.2f);
                default:
                    return new Color(0.5f, 0.5f, 0.52f);
            }
        }

        private static string NoRotateReason(PropKind kind)
        {
            return kind == PropKind.IcePillar
                ? "얼음 기둥은 원기둥이라 돌리지 않습니다."
                : "갠트리 기둥은 축에 맞춘 보를 받쳐 돌리지 않습니다.";
        }

        private static string LevelLabel(MapFloorLevels level)
        {
            switch (level)
            {
                case MapFloorLevels.Floor1:
                    return "1F";
                case MapFloorLevels.Floor15:
                    return "1.5F";
                case MapFloorLevels.Floor2:
                    return "2F";
                default:
                    return "-";
            }
        }
    }
}
