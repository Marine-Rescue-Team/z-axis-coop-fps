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
    /// <item>버튼·숫자 칸·층 토글이 부르는 일은 Later로 미뤄 그리기가 끝난 뒤 실행한다.</item>
    /// <item>캔버스 입력은 모든 GUILayout 컨트롤을 그린 뒤 맨 끝에서 처리하고, 캔버스의 컨트롤 ID는 OnGUI 맨 앞에서 받는다
    /// (선택이 바뀌어 옆 칸의 컨트롤 수가 달라져도 누르고 끄는 동안 ID가 그대로다).</item>
    /// <item>숫자 칸은 "칸을 편집하기 시작한 물체"(fieldOwner)에 적용한다. 편집 중 다른 물체를 고르면 포커스를 풀고,
    /// 확정되는 그리기 한 번 동안은 원래 물체의 칸을 그려 값이 원래 물체에 들어간다. 저장·빌드·되돌리기 같은 명령은 편집 중인 칸을 먼저 확정한 뒤 실행한다(RunAfterCommit).</item>
    /// </list>
    /// </para>
    /// <para>
    /// 되돌리기: 창의 편집은 Unity 오브젝트를 바꾸지 않으므로 Unity 전역 Undo에 남지 않는다. 대신 이 창에 포커스가 있을 때만 쓰는
    /// 단축키(ShortcutManager의 창 컨텍스트: Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z, Ctrl+S, Ctrl+D)가 세션의 Undo·Redo를 부른다.
    /// 창 컨텍스트 단축키는 같은 키의 전역 단축키보다 먼저라, 창에 포커스가 있으면 씬의 Undo가 함께 불리지 않는다.
    /// 글 입력 중에는 Ctrl+S만(칸을 확정한 뒤 저장) 동작하고 나머지는 무시한다.
    /// </para>
    /// <para>
    /// 문제 목록은 배치가 바뀔 때마다 다시 검사하지 않는다. 드래그 중에는 끌기가 끝나거나 ProblemsIdleSeconds 동안 멈췄을 때만 다시 읽는다.
    /// </para>
    /// </summary>
    internal sealed class MapEditorWindow : EditorWindow
    {
        private const string Title = "맵 편집";
        private const float SidePanelWidth = 330f;
        private const float DragStartPixels = 4f;
        private const float ClickSamePlacePixels = 4f;
        private const double ProblemsIdleSeconds = 0.35;
        private const string FieldPrefix = "MapEditor.Field.";
        private const int CanvasHint = 0x4d617045; // 캔버스 컨트롤 ID의 고정 힌트

        internal const string HistoryClearedNotice = "스크립트를 다시 불러와 되돌리기 기록이 비워졌습니다(배치는 그대로입니다).";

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
        // 입구 번호 차례(1, 2, 3).
        private static readonly Color[] RouteColors =
        {
            new Color(1f, 0.6f, 0.75f), new Color(1f, 0.8f, 0.3f), new Color(0.45f, 0.85f, 1f),
        };

        // 경로 점 동그라미의 반지름(화면 px).
        private const float PathPointPixels = 8f;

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

        // 진입 경로(#362): 고칠 입구 번호(0이면 고르지 않음)와 고른 경로 점(-1이면 없음). 물체와 경로 점은 함께 고르지 않는다.
        [SerializeField] private bool showRoutes = true;
        [SerializeField] private int routeEntrance;
        [SerializeField] private int selectedPoint = -1;
        [SerializeField] private Vector2 sideScroll;
        [SerializeField] private bool showBuildProblems = true;

        // 스크립트 다시 불러오기(도메인 리로드) 뒤 편집 중이던 배치를 되살리기 위해 남겨 두는 글. 되돌리기 기록은 되살리지 않는다.
        [SerializeField] private string keptText;
        [SerializeField] private string keptSavedText;
        [SerializeField] private string keptFileText;
        [SerializeField] private string keptAcknowledged;
        [SerializeField] private bool keptHadHistory;

        // 창 위쪽에 남겨 두는 알림: 파일 오류(저장·다시 읽기 실패)와 그 밖의 안내.
        [SerializeField] private string fileError;
        [SerializeField] private string notice;

        // 마지막 "맵 다시 만들기" 결과.
        [SerializeField] private bool hasBuildResult;
        [SerializeField] private MapBuildStatus buildStatus;
        [SerializeField] private string buildMessage;
        [SerializeField] private List<string> buildProblems = new List<string>();

        // 스크립트 다시 불러오기 때 Unity는 private 필드도 옮겨 담는다. 화면 상태가 아닌 것은 옮기지 않는다.
        [NonSerialized] private MapLayoutEditSession session;
        [NonSerialized] private MapLayoutFileStore store;
        [NonSerialized] private string loadError;
        [NonSerialized] private string renameError;
        [NonSerialized] private string lastNotification;

        // 그리기가 끝난 뒤 실행할 일, 그리고 편집 중인 칸이 확정된 뒤 실행할 일.
        [NonSerialized] private List<Action> pending = new List<Action>();
        [NonSerialized] private List<Action> afterCommit = new List<Action>();
        [NonSerialized] private string fieldOwner;
        [NonSerialized] private bool rebuildScheduled;
        [NonSerialized] private bool outsideCheckScheduled;

        /// <summary>물어볼 때 쓰는 대화 상자(메시지, 확인, 취소, 셋째 버튼 또는 null) → 0 확인, 1 취소, 2 셋째. 테스트가 바꿔 끼운다.</summary>
        [NonSerialized] internal Func<string, string, string, string, int> Ask = DefaultAsk;

        // 문제 목록(배치가 바뀔 때 바로 다시 읽지 않는다).
        [NonSerialized] private IReadOnlyList<MapLayoutIssue> problems = Array.Empty<MapLayoutIssue>();
        [NonSerialized] private HashSet<string> problemNames = new HashSet<string>();
        [NonSerialized] private int problemsRevision = -1;
        [NonSerialized] private double lastChangeTime;

        // 캔버스 끌기.
        private enum DragMode
        {
            None,
            Pending,
            Move,
            Resize,
            Rotate,
            PathPoint,
            Pan,
        }

        [NonSerialized] private DragMode drag;
        [NonSerialized] private bool pointerActive;
        [NonSerialized] private int canvasId;
        [NonSerialized] private MapGrip dragGrip;
        [NonSerialized] private Vector2 dragStartMouse;
        [NonSerialized] private Vector2 grabOffset;
        [NonSerialized] private bool cycleOnClick;
        [NonSerialized] private bool dragGroupOpen;
        [NonSerialized] private Vector2 lastClickMouse = new Vector2(float.NaN, float.NaN);
        [NonSerialized] private Rect canvasRect;
        [NonSerialized] private Vector2 mousePlan;
        [NonSerialized] private bool mouseInCanvas;

        [NonSerialized] private GUIStyle labelStyle;
        [NonSerialized] private GUIStyle smallLabelStyle;
        [NonSerialized] private GUIStyle pathPointStyle;

        [MenuItem("Game/Tools/맵 편집")]
        private static void Open()
        {
            GetWindow<MapEditorWindow>(Title).Show();
        }

        /// <summary>지금 세션(읽지 못했으면 null). 확인 스크립트와 테스트가 창과 같은 경로로 편집할 때 쓴다.</summary>
        internal MapLayoutEditSession Session => session;

        /// <summary>고른 물체 이름(없으면 null).</summary>
        internal string Selected => selected;

        /// <summary>고른 입구 번호(없으면 0)와 경로 점(없으면 -1).</summary>
        internal (int Entrance, int Point) SelectedPoint => (routeEntrance, selectedPoint);

        internal IReadOnlyList<MapLayoutIssue> ShownProblems => problems;

        /// <summary>창 위쪽에 보이는 파일 오류(없으면 null).</summary>
        internal string FileError => fileError;

        /// <summary>창 위쪽에 보이는 안내(없으면 null).</summary>
        internal string Notice => notice;

        /// <summary>마지막으로 띄운 알림 글.</summary>
        internal string LastNotification => lastNotification;

        internal bool HasBuildResult => hasBuildResult;
        internal string BuildMessage => buildMessage;

        /// <summary>회전 맞춤 선택(0 끔, 1 5°, 2 15°, 3 45°, 4 90°).</summary>
        internal int RotateSnapChoice
        {
            get => rotateSnapChoice;
            set => rotateSnapChoice = Mathf.Clamp(value, 0, RotateSnapSteps.Length - 1);
        }

        private float Snap => SnapSteps[Mathf.Clamp(snapChoice, 0, SnapSteps.Length - 1)];
        private float RotateSnap => RotateSnapSteps[Mathf.Clamp(rotateSnapChoice, 0, RotateSnapSteps.Length - 1)];
        private float RotateStep => MapCanvasMath.RotateStep(RotateSnap);

        private void OnEnable()
        {
            titleContent = new GUIContent(Title);
            // 툴바의 버튼이 모두 보이는 너비(가장 긴 "되돌릴 일" 글은 잘라 보인다).
            minSize = new Vector2(1120f, 520f);
            wantsMouseMove = true;
            saveChangesMessage = "맵 배치에 저장하지 않은 변경이 있습니다. 저장할까요?";
            store = new MapLayoutFileStore(layoutPath);
            if (!viewReady)
            {
                // 첫 그리기에서 전체 보기로 맞추기 전까지 쓸 값(0으로 나누지 않게).
                view = new MapView(Vector2.zero, 12f);
            }

            if (keptText != null && RestoreKept())
            {
                return;
            }

            OpenFromFile();
        }

        private void OnDisable()
        {
            EndDrag(cancel: false);
            Keep();
        }

        private void OnFocus()
        {
            // 대화 상자는 포커스 이벤트 안에서 띄우지 않고 다음 틈에 띄운다. 대화 상자를 닫으면 다시 포커스가 오므로 한 번만 예약한다.
            if (outsideCheckScheduled)
            {
                return;
            }

            outsideCheckScheduled = true;
            EditorApplication.delayCall += () =>
            {
                outsideCheckScheduled = false;
                if (this != null)
                {
                    CheckOutsideChange();
                }
            };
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

        /// <summary>창을 닫을 때 "저장"을 고르면 불린다. 저장하지 못하면 base를 부르지 않아 저장 안 됨 상태가 남고 창은 닫히지 않는다.</summary>
        public override void SaveChanges()
        {
            if (SaveNow())
            {
                base.SaveChanges();
            }
        }

        // ---- 확인 스크립트·테스트용 진입점(창의 버튼과 같은 일) ----

        /// <summary>배치 파일 경로를 바꾸고 그 파일을 새로 읽는다.</summary>
        internal void UseLayoutFile(string path)
        {
            layoutPath = path;
            store = new MapLayoutFileStore(path);
            SetSession(null);
            OpenFromFile();
        }

        /// <summary>물체를 고른다(없는 이름이면 고르지 않은 상태). 대상이 바뀔 때만 칸의 포커스를 푼다.</summary>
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
            if (name != null)
            {
                selectedPoint = -1;
            }

            renameError = null;
            ReleaseFocus();
            Repaint();
        }

        /// <summary>진입 경로를 고칠 입구와 그 경로 점을 고른다(point가 -1이면 입구만). 없는 입구면 고르지 않은 상태.</summary>
        internal void SelectRoute(int entrance, int point = -1)
        {
            var route = FindRoute(entrance);
            routeEntrance = route != null ? entrance : 0;
            selectedPoint = route != null && point >= 0 && point < route.Entrance.Path.Count ? point : -1;
            if (selectedPoint >= 0)
            {
                // 보이지 않는 점을 Delete로 지우지 않게 한다.
                showRoutes = true;
                Select(null);
            }

            Repaint();
        }

        /// <summary>
        /// 저장 버튼: 파일이 밖에서 바뀌었으면 먼저 묻고(덮어쓰기 / 취소 / 파일에서 다시 읽기), 파일에 쓰고 결과를 알린다.
        /// 저장했으면 true. 쓰지 못하면 창 위쪽에 이유를 남기고 세션은 저장 안 됨 상태 그대로다.
        /// </summary>
        internal bool SaveNow()
        {
            if (session == null)
            {
                return false;
            }

            if (store.ChangedOutside())
            {
                var choice = Ask("배치 파일이 이 창 밖에서 바뀌었습니다(git pull 등). 어떻게 할까요?\n" +
                    "덮어쓰기: 이 창의 배치로 파일을 바꿉니다. 파일에서 다시 읽기: 이 창의 변경을 버립니다.", "덮어쓰기", "취소", "파일에서 다시 읽기");
                if (choice == 1)
                {
                    Notify("저장을 취소했습니다.");
                    return false;
                }

                if (choice == 2)
                {
                    ReloadFromFile();
                    return false;
                }
            }

            MapLayoutSaveText saved;
            try
            {
                saved = store.Save(session);
            }
            catch (InvalidOperationException exception)
            {
                fileError = "저장하지 못했습니다. " + exception.Message;
                Notify("저장하지 못했습니다. 창 위쪽의 안내를 보세요.");
                return false;
            }

            fileError = null;
            hasUnsavedChanges = session.IsDirty;
            RefreshProblems(force: true);
            Notify(saved.Problems.Count == 0
                ? "저장했습니다."
                : $"저장했습니다. 문제 {saved.Problems.Count}개가 남아 있습니다(맵 다시 만들기는 멈춥니다).");
            return true;
        }

        /// <summary>
        /// "맵 다시 만들기": 플레이·컴파일 중이 아닌지 다시 보고, 저장할 것이 있으면 저장한 뒤 빌더를 돌려 결과를 창에 남긴다.
        /// 어느 경우든 결과 상자를 새 결과로 바꾼다.
        /// </summary>
        internal MapBuildResult RebuildNow()
        {
            rebuildScheduled = false;
            MapBuildResult result;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                result = MapBuildResult.Of(MapBuildStatus.Cancelled, "플레이 중이거나 스크립트를 컴파일·가져오는 중이라 맵을 다시 만들지 않았습니다.");
            }
            else if (session == null)
            {
                result = MapBuildResult.Of(MapBuildStatus.Failed, "배치 파일을 열지 못해 맵을 다시 만들지 않았습니다.");
            }
            else if ((session.IsDirty || store.ChangedOutside()) && !SaveNow())
            {
                result = MapBuildResult.Of(MapBuildStatus.Cancelled,
                    "배치를 저장하지 않아 맵을 다시 만들지 않았습니다." + (fileError != null ? "\n" + fileError : ""));
            }
            else
            {
                result = LoadingDockBuilder.BuildForEditor(layoutPath);
            }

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
            view = MapView.Fit(new MapRect(-1f, -1f, layout.Width + layout.EntranceAlcoveDepth + 1f, layout.Depth + 1f), CanvasSize(), 24f);
            viewReady = true;
            Repaint();
        }

        /// <summary>고른 물체를 Q/E 한 번만큼 돌린다(sign은 −1 또는 1).</summary>
        internal void RotateSelected(int sign) => RotateBy(sign * RotateStep);

        /// <summary>스크립트를 다시 불러오기 전에 편집 중인 배치를 남긴다(OnDisable).</summary>
        internal void Keep()
        {
            if (session == null)
            {
                return;
            }

            keptText = session.Text;
            keptSavedText = session.SavedText;
            keptFileText = store.KnownText;
            keptAcknowledged = store.Acknowledged;
            keptHadHistory = session.CanUndo || session.CanRedo;
        }

        /// <summary>Keep으로 남긴 배치를 되살린다(OnEnable). 되돌리기 기록이 있었으면 비워졌다고 알린다.</summary>
        internal bool RestoreKept()
        {
            try
            {
                var restored = new MapLayoutEditSession(MapLayoutJson.Parse(keptText));
                if (keptSavedText != null)
                {
                    restored.MarkSaved(keptSavedText);
                }

                store.Restore(keptFileText, keptAcknowledged);
                SetSession(restored);
                if (keptHadHistory)
                {
                    notice = HistoryClearedNotice;
                }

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
                keptAcknowledged = null;
                keptHadHistory = false;
            }
        }

        // ---- 그리기 ----

        private void OnGUI()
        {
            // 캔버스 ID는 다른 어떤 컨트롤보다 먼저 받는다(옆 칸의 컨트롤 수와 상관없이 같은 값).
            canvasId = GUIUtility.GetControlID(CanvasHint, FocusType.Passive);
            EnsureStyles();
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
            DrawMessages();
            DrawBuildResult();
            using (new EditorGUILayout.HorizontalScope())
            {
                var canvas = GUILayoutUtility.GetRect(100f, 100f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                // Layout 이벤트의 사각형은 아직 정해지지 않은 값이다. 그 밖의 이벤트에서는 늘 지금 자리로 맞춘다(배너가 생기거나 창 크기가 바뀐 직후의 클릭).
                if (Event.current.type != EventType.Layout)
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
                SetCanvasCursor();
            }

            RunPending();
            TrackFieldFocus();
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
                    RunAfterCommit(() => SaveNow());
                }

                if (GUILayout.Button(new GUIContent("파일에서 다시 읽기", "저장하지 않은 변경을 버리고 파일 내용으로 돌아갑니다."),
                        EditorStyles.toolbarButton, GUILayout.Width(110f)))
                {
                    RunAfterCommit(ReloadAsked);
                }

                GUILayout.Space(8f);
                using (new EditorGUI.DisabledScope(!session.CanUndo))
                {
                    var tip = session.UndoLabel == null ? "되돌릴 것이 없습니다." : $"되돌리기: {session.UndoLabel} (Ctrl+Z)";
                    if (GUILayout.Button(new GUIContent("↶ 되돌리기", tip), EditorStyles.toolbarButton, GUILayout.Width(76f)))
                    {
                        RunAfterCommit(UndoCommand);
                    }
                }

                using (new EditorGUI.DisabledScope(!session.CanRedo))
                {
                    var tip = session.RedoLabel == null ? "다시 할 것이 없습니다." : $"다시 하기: {session.RedoLabel} (Ctrl+Y)";
                    if (GUILayout.Button(new GUIContent("↷ 다시 하기", tip), EditorStyles.toolbarButton, GUILayout.Width(76f)))
                    {
                        RunAfterCommit(RedoCommand);
                    }
                }

                var undoText = session.UndoLabel == null ? "" : $"되돌릴 일: {session.UndoLabel}";
                GUILayout.Label(new GUIContent(undoText, undoText), EditorStyles.miniLabel, GUILayout.MinWidth(40f), GUILayout.MaxWidth(200f));
                GUILayout.FlexibleSpace();

                GUILayout.Label("격자", EditorStyles.miniLabel);
                snapChoice = EditorGUILayout.Popup(snapChoice, SnapLabels, EditorStyles.toolbarPopup, GUILayout.Width(56f));
                GUILayout.Label("회전", EditorStyles.miniLabel);
                rotateSnapChoice = EditorGUILayout.Popup(rotateSnapChoice, RotateSnapLabels, EditorStyles.toolbarPopup,
                    GUILayout.Width(48f));
                GUILayout.Space(8f);

                var next = FloorToggle(visible, MapFloorLevels.Floor1, "1F");
                next = FloorToggle(next, MapFloorLevels.Floor15, "1.5F");
                next = FloorToggle(next, MapFloorLevels.Floor2, "2F");
                if (next != visible)
                {
                    Later(() => SetVisible(next));
                }

                GUILayout.Space(8f);
                var routes = GUILayout.Toggle(showRoutes, new GUIContent("적 경로", "입구마다 적이 거점까지 가는 길을 보입니다."),
                    EditorStyles.toolbarButton, GUILayout.Width(50f));
                if (routes != showRoutes)
                {
                    Later(() => SetShowRoutes(routes));
                }

                GUILayout.Space(8f);
                if (GUILayout.Button("전체 보기", EditorStyles.toolbarButton, GUILayout.Width(60f)))
                {
                    Later(FrameAll);
                }

                GUILayout.Space(8f);
                var busy = EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating;
                using (new EditorGUI.DisabledScope(busy || rebuildScheduled))
                {
                    var tip = busy
                        ? "플레이 중이거나 스크립트를 컴파일하는 중에는 맵을 다시 만들 수 없습니다."
                        : "저장한 뒤 맵 프리팹과 개발 씬(LoadingDockDev)을 다시 만듭니다. 열려 있던 씬은 닫히고(바뀐 씬은 먼저 저장할지 묻습니다) " +
                          "끝나면 개발 씬이 열립니다. 적 길(NavMesh)은 플레이를 시작할 때 새 맵으로 굽습니다.";
                    if (GUILayout.Button(new GUIContent("맵 다시 만들기", tip), EditorStyles.toolbarButton, GUILayout.Width(90f)))
                    {
                        RunAfterCommit(ScheduleRebuild);
                    }

                    if (GUILayout.Button(new GUIContent("확인용 씬 열기", "LoadingDockDev 씬을 엽니다(열려 있던 씬은 닫힙니다). 플레이하면 적이 새 배치로 거점까지 오는지 볼 수 있습니다."),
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

        private void DrawMessages()
        {
            if (fileError != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox(fileError, MessageType.Error);
                    if (GUILayout.Button("닫기", GUILayout.Width(44f), GUILayout.Height(38f)))
                    {
                        Later(() => fileError = null);
                    }
                }
            }

            if (notice != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox(notice, MessageType.Info);
                    if (GUILayout.Button("닫기", GUILayout.Width(44f), GUILayout.Height(38f)))
                    {
                        Later(() => notice = null);
                    }
                }
            }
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
                // 펼침 상태는 그리기가 끝난 뒤 바꾼다(이번 그리기의 아래 줄 수가 이벤트마다 같게).
                var open = EditorGUILayout.Foldout(showBuildProblems, $"멈춘 이유 {buildProblems.Count}개", true);
                if (open != showBuildProblems)
                {
                    Later(() => showBuildProblems = open);
                }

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
                DrawRoutePanel();
                EditorGUILayout.Space(6f);
                DrawProblemList();
            }
        }

        private void DrawSelection()
        {
            EditorGUILayout.LabelField("고른 물체", EditorStyles.boldLabel);
            // 칸을 편집하던 물체가 따로 있으면(편집 중 다른 물체를 고름) 확정되는 동안 그 물체의 칸을 그린다.
            var shown = fieldOwner != null && session.TryGetProp(fieldOwner, out _) ? fieldOwner : selected;
            if (shown == null || !session.TryGetProp(shown, out var prop))
            {
                EditorGUILayout.HelpBox("평면도에서 물체를 누르면 고릅니다. 같은 자리를 다시 누르면 겹친 다음 물체를 고릅니다.\n" +
                    $"끌기: 옮기기 · 흰 네모: 크기 · 위 동그라미: 회전 · Q/E: {RotateStep:0.#}도 · Delete: 지우기 · Ctrl+D: 복제", MessageType.None);
                return;
            }

            var owner = prop.Name;
            GUI.SetNextControlName(FieldPrefix + "name");
            var name = EditorGUILayout.DelayedTextField("이름", prop.Name);
            if (name != prop.Name)
            {
                Later(() =>
                {
                    if (session.RenameProp(owner, name, out var error))
                    {
                        if (selected == owner)
                        {
                            selected = name;
                        }

                        if (fieldOwner == owner)
                        {
                            fieldOwner = name;
                        }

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

            EditorGUILayout.LabelField("종류", $"{KindLabel(prop.Kind)} ({prop.Kind}) · {LevelLabel(session.LevelOf(owner))}");
            var x = NumberField("x", "가운데 x (m)", prop.Area.CenterX, out var xChanged);
            var y = NumberField("y", "가운데 y (m)", prop.Area.CenterY, out var yChanged);
            if (xChanged || yChanged)
            {
                // 바꾸지 않은 축은 실행할 때의 값을 쓴다(그 사이 다른 칸이 먼저 확정될 수 있다).
                Later(() => Apply(owner, now => session.MoveProp(owner, xChanged ? x : now.Area.CenterX, yChanged ? y : now.Area.CenterY)));
            }

            var sizeX = NumberField("sizeX", "가로 (m)", prop.Area.SizeX, out var sizeXChanged);
            var sizeY = NumberField("sizeY", "세로 (m)", prop.Area.SizeY, out var sizeYChanged);
            if (sizeXChanged || sizeYChanged)
            {
                var round = prop.Kind == PropKind.IcePillar;
                Later(() => Apply(owner, now =>
                {
                    var newX = sizeXChanged ? sizeX : now.Area.SizeX;
                    var newY = sizeYChanged ? sizeY : now.Area.SizeY;
                    if (round)
                    {
                        // 원기둥은 정사각형을 지킨다: 바꾼 칸의 값을 두 축에 쓴다.
                        newX = newY = sizeXChanged ? sizeX : sizeY;
                    }

                    return session.ResizeProp(owner, newX, newY);
                }));
            }

            var height = NumberField("height", "높이 (m)", prop.Height, out var heightChanged);
            if (heightChanged)
            {
                Later(() => Apply(owner, _ => session.SetPropHeight(owner, height)));
            }

            var canRotate = MapLayoutValidator.CanRotate(prop.Kind);
            using (new EditorGUI.DisabledScope(!canRotate))
            {
                var rotation = NumberField("rotation", "회전 (도)", prop.Rotation, out var rotationChanged);
                if (rotationChanged)
                {
                    Later(() => Apply(owner, _ => session.RotateProp(owner, rotation)));
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(EditorGUIUtility.labelWidth);
                    if (GUILayout.Button($"−{RotateStep:0.#}° (Q)"))
                    {
                        RunAfterCommit(() => RotateSelected(-1));
                    }

                    if (GUILayout.Button($"+{RotateStep:0.#}° (E)"))
                    {
                        RunAfterCommit(() => RotateSelected(1));
                    }
                }
            }

            if (!canRotate)
            {
                EditorGUILayout.HelpBox(NoRotateReason(prop.Kind) + (prop.Rotation != 0f ? " 지금 회전은 0으로 되돌릴 수 있습니다." : ""),
                    MessageType.None);
                if (prop.Rotation != 0f && GUILayout.Button("회전 0으로"))
                {
                    RunAfterCommit(() => Apply(owner, _ => session.RotateProp(owner, 0f)));
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("복제 (Ctrl+D)"))
                {
                    RunAfterCommit(DuplicateSelected);
                }

                if (GUILayout.Button("지우기 (Delete)"))
                {
                    RunAfterCommit(DeleteSelected);
                }
            }

            var own = problems.Where(issue => issue.ObjectNames.Contains(owner)).ToList();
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
                    RunAfterCommit(() => AddAtViewCenter(kind));
                }
            }

            EditorGUILayout.LabelField("크기·높이는 지금 맵의 같은 종류를 따릅니다. 갠트리 기둥은 높이만 그 자리 바닥에서 갠트리 보까지로 맞춥니다. " +
                "보 아래 자리에는 직접 옮겨 놓아야 합니다(어긋나면 문제 목록에 나옵니다).", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawRoutePanel()
        {
            EditorGUILayout.LabelField("적 진입 경로", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (var item in session.Layout.Entrances)
                {
                    var number = item.Number;
                    if (GUILayout.Toggle(routeEntrance == number, $"입구 {number}", EditorStyles.miniButton) != (routeEntrance == number))
                    {
                        Later(() => SelectRoute(routeEntrance == number ? 0 : number));
                    }
                }
            }

            var route = FindRoute(routeEntrance);
            if (route == null)
            {
                EditorGUILayout.LabelField("입구를 고르면 그 입구에서 나온 배불뚝이가 거점까지 가는 길을 고칠 수 있습니다.",
                    EditorStyles.wordWrappedMiniLabel);
                return;
            }

            var entrance = route.Entrance.Number;
            var path = route.Entrance.Path;
            EditorGUILayout.LabelField(!route.IsComplete ? "거점까지 갈 수 없습니다(문제 목록을 보세요)."
                : path.Count == 0 ? $"경로 점 없음 · 가장 짧은 길 · 약 {route.Length:0}m" : $"경로 점 {path.Count}개 · 약 {route.Length:0}m",
                EditorStyles.wordWrappedLabel);
            for (var i = 0; i < path.Count; i++)
            {
                var index = i;
                using (new EditorGUILayout.HorizontalScope())
                {
                    var level = LevelLabel(session.LevelAt(path[i].x, path[i].y));
                    if (GUILayout.Toggle(selectedPoint == i, $"{i + 1}.  x {path[i].x:0.##}, y {path[i].y:0.##} ({level})",
                            EditorStyles.miniButtonLeft) != (selectedPoint == i))
                    {
                        Later(() => SelectRoute(entrance, index));
                    }

                    if (GUILayout.Button("지우기", EditorStyles.miniButtonRight, GUILayout.Width(50f)))
                    {
                        RunAfterCommit(() => RemovePathPoint(entrance, index));
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("경로 점 더하기"))
                {
                    RunAfterCommit(() => AddPathPointInTheMiddle(entrance));
                }

                using (new EditorGUI.DisabledScope(path.Count == 0))
                {
                    if (GUILayout.Button("모두 지우기"))
                    {
                        RunAfterCommit(() => ClearPath(entrance));
                    }
                }
            }

            EditorGUILayout.LabelField("Shift+누르기: 그 자리에 경로 점 더하기 · 번호 동그라미 끌기: 옮기기 · Delete: 지우기. " +
                "적은 번호 차례로 지나고, 점 사이는 가장 짧은 길로 갑니다. 저장하고 맵을 다시 만들면 게임에 반영됩니다.",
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
                    RunAfterCommit(() => FocusIssue(target));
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
                DrawRoutes(layout);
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

                if (prop.Kind == PropKind.Conveyor)
                {
                    // 컨베이어를 켜는 패널. 길을 막으므로 자리를 보인다.
                    Fill(layout.ConveyorPanel(prop).Corners(), new Color(0.2f, 0.8f, 0.3f, color.a));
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

        // 고른 입구의 경로를 맨 위에 진하게, 나머지는 옅게 그린다.
        private void DrawRoutes(MapLayout layout)
        {
            if (!showRoutes)
            {
                return;
            }

            foreach (var route in layout.Routes.OrderBy(route => route.Entrance.Number == routeEntrance))
            {
                var chosen = route.Entrance.Number == routeEntrance;
                var color = RouteColors[Mathf.Abs(route.Entrance.Number - 1) % RouteColors.Length];
                color.a = chosen || routeEntrance == 0 ? 1f : 0.3f;
                for (var leg = 0; leg < route.Legs.Count; leg++)
                {
                    var line = route.IsBroken(leg) ? new Color(ProblemColor.r, ProblemColor.g, ProblemColor.b, color.a) : color;
                    var points = route.Legs[leg];
                    for (var i = 1; i < points.Count; i++)
                    {
                        Line(points[i - 1], points[i], new Color(0f, 0f, 0f, color.a * 0.6f), chosen ? 6f : 4f);
                        Line(points[i - 1], points[i], line, chosen ? 3f : 2f);
                    }
                }

                for (var i = 0; i < route.Entrance.Path.Count; i++)
                {
                    var at = view.ToCanvas(route.Entrance.Path[i]);
                    var fill = route.BlockedPoints.Contains(i) ? new Color(ProblemColor.r, ProblemColor.g, ProblemColor.b, color.a) : color;
                    Handles.color = chosen && i == selectedPoint ? SelectedColor : new Color(0f, 0f, 0f, color.a);
                    Handles.DrawSolidDisc(at, Vector3.forward, PathPointPixels + 2f);
                    Handles.color = fill;
                    Handles.DrawSolidDisc(at, Vector3.forward, PathPointPixels);
                    Handles.color = Color.white;
                    pathPointStyle ??= new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.black },
                    };
                    GUI.Label(new Rect(at.x - 10f, at.y - 8f, 20f, 16f), $"{i + 1}", pathPointStyle);
                }
            }
        }

        private void DrawSelectionHandles()
        {
            // 숨긴 층의 물체는 손잡이를 그리지 않는다(잡을 수도 없다). 층을 숨기면 선택도 풀린다(SetVisible).
            if (selected == null || !session.TryGetProp(selected, out var prop) || !IsShown(prop))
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
            var type = e.GetTypeForControl(canvasId);
            var inCanvas = canvasRect.Contains(e.mousePosition);
            var local = e.mousePosition - canvasRect.position;
            // 버튼을 누른 채로는 MouseMove가 오지 않는다. 끄는 중에 MouseMove가 오면 창 밖에서 놓은 것(MouseUp을 놓침)이라 끌기를 마친다.
            if (pointerActive && type == EventType.MouseMove)
            {
                EndDrag(cancel: false);
            }

            if (type == EventType.MouseMove || type == EventType.MouseDrag || type == EventType.MouseDown)
            {
                var wasInCanvas = mouseInCanvas;
                mouseInCanvas = inCanvas;
                if (inCanvas)
                {
                    mousePlan = view.ToPlan(local);
                }

                // 캔버스 밖(옆 칸, 툴바)에서 움직일 때는 다시 그리지 않는다.
                if (type == EventType.MouseMove && (inCanvas || wasInCanvas))
                {
                    Repaint();
                }
            }

            switch (type)
            {
                // 가로 스크롤(터치패드)은 확대하지 않는다.
                case EventType.ScrollWheel when inCanvas && Mathf.Abs(e.delta.y) > 1e-3f:
                    view = view.ZoomAround(local, e.delta.y > 0f ? 1f / 1.15f : 1.15f);
                    e.Use();
                    break;

                case EventType.MouseDown when inCanvas:
                    // 놓기(MouseUp)를 놓친 채 다시 누르면 하던 끌기를 먼저 마친다.
                    if (pointerActive)
                    {
                        EndDrag(cancel: false);
                    }

                    pointerActive = true;
                    GUIUtility.hotControl = canvasId;
                    GUIUtility.keyboardControl = 0;
                    if (e.button == 2 || (e.button == 0 && e.alt))
                    {
                        drag = DragMode.Pan;
                    }
                    else if (e.button == 0)
                    {
                        BeginPointer(view.ToPlan(local), e.mousePosition, e.shift);
                    }

                    e.Use();
                    break;

                case EventType.MouseDrag when pointerActive:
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

                case EventType.MouseUp when pointerActive:
                    FinishPointer(view.ToPlan(local), e.mousePosition);
                    e.Use();
                    break;
            }
        }

        internal void BeginPointer(Vector2 plan, Vector2 mouse, bool addPathPoint)
        {
            // 열린 묶음이 남아 있으면 먼저 닫는다(묶음이 열린 채 새 끌기가 BeginGroup을 부르면 예외다).
            if (session.IsGroupOpen)
            {
                session.EndGroup();
            }

            dragGroupOpen = false;
            dragStartMouse = mouse;
            if (addPathPoint)
            {
                // 더한 점을 누른 채로 바로 끌 수 있다.
                drag = AddPathPoint(plan) ? DragMode.PathPoint : DragMode.None;
                return;
            }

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

            var (hitEntrance, hitPoint) = PathPointAt(plan);
            if (hitPoint >= 0)
            {
                SelectRoute(hitEntrance, hitPoint);
                drag = DragMode.PathPoint;
                return;
            }

            var candidates = session.PropsAt(plan.x, plan.y, visible);
            if (candidates.Count == 0)
            {
                Select(null);
                selectedPoint = -1;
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

        internal void ContinuePointer(Vector2 plan, Vector2 mouse)
        {
            if (drag == DragMode.PathPoint)
            {
                DragPathPoint(plan, mouse);
                return;
            }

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
                if (session.IsGroupOpen)
                {
                    session.EndGroup();
                }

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

        private void DragPathPoint(Vector2 plan, Vector2 mouse)
        {
            if (!dragGroupOpen)
            {
                if (selectedPoint < 0 || Vector2.Distance(mouse, dragStartMouse) < DragStartPixels)
                {
                    return;
                }

                if (session.IsGroupOpen)
                {
                    session.EndGroup();
                }

                session.BeginGroup($"입구 {routeEntrance} 경로 점 {selectedPoint + 1} 옮기기");
                dragGroupOpen = true;
            }

            session.MovePathPoint(routeEntrance, selectedPoint, plan.x, plan.y, Snap);
            lastChangeTime = EditorApplication.timeSinceStartup;
        }

        internal void FinishPointer(Vector2 plan, Vector2 mouse)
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
            if (dragGroupOpen && session != null && session.IsGroupOpen)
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
            pointerActive = false;
            if (GUIUtility.hotControl == canvasId && canvasId != 0)
            {
                GUIUtility.hotControl = 0;
            }

            lastChangeTime = 0;
        }

        private void SetCanvasCursor()
        {
            if (!mouseInCanvas || selected == null || !session.TryGetProp(selected, out var prop) || !IsShown(prop))
            {
                return;
            }

            // 끌기 전에 옮기기·크기·회전을 구분할 수 있게 손잡이 위에서 커서를 바꾼다.
            var grip = drag == DragMode.Resize || drag == DragMode.Rotate
                ? dragGrip
                : MapCanvasMath.HitGrip(prop.Footprint, mousePlan, view.Zoom, MapLayoutValidator.CanRotate(prop.Kind));
            var cursor = grip.Kind == MapGripKind.Rotate ? MouseCursor.RotateArrow
                : grip.Kind == MapGripKind.Resize ? MouseCursor.ScaleArrow
                : grip.Kind == MapGripKind.Body ? MouseCursor.MoveArrow : MouseCursor.Arrow;
            EditorGUIUtility.AddCursorRect(canvasRect, cursor);
        }

        private void HandleKeys()
        {
            var e = Event.current;
            // 글 입력 중이거나 끄는 중에는 창 명령을 받지 않는다(끄는 중 Esc만 끌기를 취소한다).
            var typing = EditorGUIUtility.editingTextField;
            if ((e.type == EventType.ValidateCommand || e.type == EventType.ExecuteCommand)
                && (e.commandName == "SoftDelete" || e.commandName == "Delete" || e.commandName == "Duplicate")
                && !typing && drag == DragMode.None && (selected != null || (selectedPoint >= 0 && e.commandName != "Duplicate")))
            {
                if (e.type == EventType.ExecuteCommand)
                {
                    Later(e.commandName == "Duplicate" ? (Action)DuplicateSelected : DeleteSelected);
                }

                e.Use();
                return;
            }

            if (e.type != EventType.KeyDown || typing)
            {
                return;
            }

            if (drag != DragMode.None)
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    EndDrag(cancel: true);
                    e.Use();
                }

                return;
            }

            switch (e.keyCode)
            {
                case KeyCode.Escape when selected != null || selectedPoint >= 0 || routeEntrance != 0:
                    // 물체나 점을 고른 상태면 그것부터, 없으면 입구를 푼다.
                    if (selected == null)
                    {
                        SelectRoute(selectedPoint >= 0 ? routeEntrance : 0);
                    }

                    Select(null);
                    e.Use();
                    break;
                case KeyCode.Q when !e.control && !e.command:
                    Later(() => RotateSelected(-1));
                    e.Use();
                    break;
                case KeyCode.E when !e.control && !e.command:
                    Later(() => RotateSelected(1));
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
        // 이 창에 포커스가 있을 때만 불린다. 글 입력 중이거나 끄는 중이면 저장(칸을 확정한 뒤)만 하고 나머지는 무시한다.

        [Shortcut("Game/Map Editor/Undo", typeof(MapEditorWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments arguments) => OnShortcut(arguments, window => window.UndoCommand, false);

        [Shortcut("Game/Map Editor/Redo", typeof(MapEditorWindow), KeyCode.Y, ShortcutModifiers.Action)]
        private static void RedoShortcut(ShortcutArguments arguments) => OnShortcut(arguments, window => window.RedoCommand, false);

        [Shortcut("Game/Map Editor/Redo (Shift+Z)", typeof(MapEditorWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShiftShortcut(ShortcutArguments arguments) => OnShortcut(arguments, window => window.RedoCommand, false);

        [Shortcut("Game/Map Editor/Save", typeof(MapEditorWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments arguments) => OnShortcut(arguments, window => () => window.SaveNow(), true);

        [Shortcut("Game/Map Editor/Duplicate", typeof(MapEditorWindow), KeyCode.D, ShortcutModifiers.Action)]
        private static void DuplicateShortcut(ShortcutArguments arguments) => OnShortcut(arguments, window => window.DuplicateSelected, false);

        private static void OnShortcut(ShortcutArguments arguments, Func<MapEditorWindow, Action> command, bool whileTyping)
        {
            if (!(arguments.context is MapEditorWindow window) || window.session == null || window.drag != DragMode.None)
            {
                return;
            }

            if (!whileTyping && (EditorGUIUtility.editingTextField || window.fieldOwner != null))
            {
                return;
            }

            window.RunAfterCommit(command(window));
        }

        // ---- 명령 ----

        private void UndoCommand()
        {
            EndDrag(cancel: false);
            session?.Undo();
            KeepSelection();
        }

        private void RedoCommand()
        {
            EndDrag(cancel: false);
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
                Notify(NoRotateReason(prop.Kind));
                return;
            }

            session.RotateProp(selected, prop.Rotation + degrees, RotateSnap);
        }

        internal void DeleteSelected()
        {
            if (selectedPoint >= 0)
            {
                RemovePathPoint(routeEntrance, selectedPoint);
                return;
            }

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

        // ---- 진입 경로 ----

        private MapEntranceRoute FindRoute(int entrance)
        {
            return entrance == 0 || session == null
                ? null
                : session.Layout.Routes.FirstOrDefault(route => route.Entrance.Number == entrance);
        }

        /// <summary>그 자리에 그려진 경로 점(고른 입구 먼저). 없으면 Point가 -1.</summary>
        private (int Entrance, int Point) PathPointAt(Vector2 plan)
        {
            if (showRoutes)
            {
                // 그린 차례의 거꾸로: 위에 보이는 점을 먼저 고른다.
                foreach (var entrance in session.Layout.Entrances.Reverse().OrderByDescending(item => item.Number == routeEntrance))
                {
                    for (var i = entrance.Path.Count - 1; i >= 0; i--)
                    {
                        if (Vector2.Distance(entrance.Path[i], plan) * view.Zoom <= PathPointPixels + 2f)
                        {
                            return (entrance.Number, i);
                        }
                    }
                }
            }

            return (0, -1);
        }

        /// <summary>고른 입구의 경로에 점을 끼워 넣고 고른다. 차례는 가장 가까운 구간에 맞춘다.</summary>
        private bool AddPathPoint(Vector2 plan)
        {
            var route = FindRoute(routeEntrance);
            if (route == null)
            {
                Notify("먼저 옆 칸의 '적 진입 경로'에서 입구를 고르세요.");
                return false;
            }

            return InsertPathPoint(routeEntrance, route.InsertIndexAt(plan), plan);
        }

        private void AddPathPointInTheMiddle(int entrance)
        {
            var route = FindRoute(entrance);
            if (route != null)
            {
                var (index, plan) = route.MiddleOfLongestLeg();
                InsertPathPoint(entrance, index, plan);
            }
        }

        private bool InsertPathPoint(int entrance, int index, Vector2 plan)
        {
            if (!session.InsertPathPoint(entrance, index, plan.x, plan.y, Snap))
            {
                return false;
            }

            showRoutes = true;
            SelectRoute(entrance, index);
            return true;
        }

        private void RemovePathPoint(int entrance, int index)
        {
            if (session.RemovePathPoint(entrance, index))
            {
                SelectRoute(entrance);
            }
        }

        private void ClearPath(int entrance)
        {
            if (session.ClearPath(entrance))
            {
                SelectRoute(entrance);
            }
        }

        private void SetShowRoutes(bool show)
        {
            showRoutes = show;
            if (!show)
            {
                // 보이지 않는 점을 Delete로 지우는 일이 없게 한다.
                selectedPoint = -1;
            }
        }

        private void AddAtViewCenter(PropKind kind)
        {
            var center = view.ToPlan(CanvasSize() * 0.5f);
            var layout = session.Layout;
            center.x = Mathf.Clamp(center.x, 1f, layout.Width - 1f);
            center.y = Mathf.Clamp(center.y, 1f, layout.Depth - 1f);
            var (sizeX, sizeY, height) = MapPropDefaults.For(layout, kind, center.x, center.y);
            var name = session.AddProp(kind, center.x, center.y, sizeX, sizeY, height, Snap);
            if (name != null)
            {
                // 숨긴 층에 놓였으면 그 층을 보이게 해 바로 고를 수 있게 한다.
                visible |= session.LevelOf(name);
                Select(name);
            }
        }

        internal void FocusIssue(MapLayoutIssue issue)
        {
            var layout = session.Layout;
            var route = FindRoute(issue.Entrance);
            if (route != null)
            {
                showRoutes = true;
                SelectRoute(issue.Entrance, issue.PathPoint);
                CenterOn(selectedPoint >= 0
                    ? route.Entrance.Path[selectedPoint]
                    : new Vector2(layout.EntranceSpawnX, route.Entrance.CenterY));
                return;
            }

            foreach (var name in issue.ObjectNames)
            {
                if (session.TryGetProp(name, out var prop))
                {
                    visible |= session.LevelOf(name);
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

            Notify("이 문제는 고를 물체가 없습니다(입구·거점 같은 맵 설정 값).");
        }

        private void FrameSelectedOrAll()
        {
            if (selected != null && session.TryGetProp(selected, out var prop))
            {
                CenterOn(new Vector2(prop.Area.CenterX, prop.Area.CenterY));
            }
            else if (selectedPoint >= 0 && FindRoute(routeEntrance) is { } route)
            {
                CenterOn(route.Entrance.Path[selectedPoint]);
            }
            else
            {
                FrameAll();
            }
        }

        private void CenterOn(Vector2 plan)
        {
            view = MapView.CenterOn(plan, CanvasSize(), Mathf.Max(view.Zoom, 18f));
            viewReady = true;
            Repaint();
        }

        private void SetVisible(MapFloorLevels levels)
        {
            visible = levels;
            // 고른 물체의 층을 숨기면 선택을 푼다(손잡이가 보이는데 잡히지 않거나, 보이지 않는 물체를 Delete로 지우는 일이 없게).
            if (selected != null && session != null && session.TryGetProp(selected, out var prop) && !IsShown(prop))
            {
                Select(null);
            }
        }

        private void ScheduleRebuild()
        {
            if (rebuildScheduled)
            {
                return;
            }

            // 빌더는 씬을 바꾸므로 그리기 안이 아니라 다음 틈에 돌린다. 여러 번 눌러도 한 번만 예약한다.
            rebuildScheduled = true;
            EditorApplication.delayCall += () =>
            {
                if (this != null)
                {
                    RebuildNow();
                }
            };
        }

        private void OpenDevScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(LoadingDockBuilder.ScenePath);
            }
        }

        // ---- 파일 ----

        /// <summary>처음 열 때와 오류 화면의 "다시 읽기". 읽지 못하면 오류 화면을 보인다.</summary>
        private void OpenFromFile()
        {
            if (session != null)
            {
                ReloadFromFile();
                return;
            }

            try
            {
                SetSession(store.Open());
                loadError = null;
            }
            catch (InvalidOperationException exception)
            {
                loadError = exception.Message;
            }
        }

        /// <summary>
        /// 파일에서 다시 읽는다. 새 파일을 먼저 읽어 성공했을 때만 세션을 바꾼다. 실패하면(지워짐, 깨진 JSON, merge 충돌 표시, 잠김)
        /// 지금 편집을 그대로 두고 이유를 보이며, 같은 변경으로 다시 묻지 않는다.
        /// </summary>
        internal bool ReloadFromFile()
        {
            MapLayoutEditSession next;
            try
            {
                next = store.Open();
            }
            catch (InvalidOperationException exception)
            {
                store.AcceptOutsideChange();
                fileError = "파일을 다시 읽지 못해 지금 편집을 그대로 둡니다. " + exception.Message;
                Notify("파일을 다시 읽지 못했습니다. 창 위쪽의 안내를 보세요.");
                return false;
            }

            SetSession(next);
            fileError = null;
            loadError = null;
            return true;
        }

        /// <summary>밖에서 바뀐 파일을 두고 지금 화면의 배치를 지킨다. 화면과 파일이 다르므로 저장 안 됨 상태가 된다.</summary>
        internal void KeepMine()
        {
            store.AcceptOutsideChange();
            var current = store.CurrentText();
            if (session != null && current != null)
            {
                session.MarkSaved(current);
                hasUnsavedChanges = session.IsDirty;
            }
        }

        private void ReloadAsked()
        {
            if (session != null && session.IsDirty && Ask("저장하지 않은 변경을 버리고 파일에서 다시 읽을까요?", "버리고 다시 읽기", "취소", null) != 0)
            {
                return;
            }

            ReloadFromFile();
        }

        /// <summary>포커스가 돌아왔을 때: 파일이 밖에서 바뀌었으면 다시 읽을지 묻는다.</summary>
        internal void CheckOutsideChange()
        {
            if (store == null || session == null || !store.ChangedOutside())
            {
                return;
            }

            var dirty = session.IsDirty;
            var message = "배치 파일이 이 창 밖에서 바뀌었습니다(git pull 등). 파일에서 다시 읽을까요?"
                + (dirty ? "\n다시 읽으면 이 창에서 저장하지 않은 변경은 사라집니다." : "")
                + "\n지금 것 유지: 이 창의 배치를 그대로 두고 저장 안 됨으로 표시합니다(저장하면 파일을 덮어씁니다).";
            if (Ask(message, "다시 읽기", "지금 것 유지", null) == 0)
            {
                ReloadFromFile();
            }
            else
            {
                KeepMine();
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
            fieldOwner = null;
            hasUnsavedChanges = session != null && session.IsDirty;
            if (session != null)
            {
                session.Changed += OnSessionChanged;
                session.StateChanged += OnSessionStateChanged;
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

            // 되돌리기로 점이 없어졌을 수 있다.
            var route = FindRoute(routeEntrance);
            routeEntrance = route != null ? routeEntrance : 0;
            selectedPoint = route != null && selectedPoint < route.Entrance.Path.Count ? selectedPoint : -1;
        }

        private bool IsShown(Prop prop)
        {
            return (session.LevelAt(prop.Area.CenterX, prop.Area.CenterY) & visible) != 0;
        }

        private Vector2 CanvasSize()
        {
            // 아직 한 번도 그리지 않았으면(창을 막 열었거나 테스트) 창 크기에서 어림한다.
            return canvasRect.width > 10f && canvasRect.height > 10f
                ? canvasRect.size
                : new Vector2(Mathf.Max(position.width - SidePanelWidth, 200f), Mathf.Max(position.height - 90f, 200f));
        }

        /// <summary>칸이 확정한 값을 실행할 때의 물체에 적용한다. 물체가 받아들이지 않으면(최소 크기 미만 등) 알린다.</summary>
        private void Apply(string owner, Func<Prop, bool> command)
        {
            if (!session.TryGetProp(owner, out var now))
            {
                return;
            }

            if (!command(now))
            {
                Notify($"{owner}: 그 값은 쓸 수 없습니다(최소 크기 {MapLayoutValidator.MinPropSize}m, 좌표 범위, 돌릴 수 없는 종류 등).");
            }
        }

        /// <summary>
        /// 숫자 칸. 파일 값의 float 끝자리(2.700001)가 보이지 않게 소수 넷째 자리로 반올림해 보이고, 사용자가 값을 바꿨을 때만 changed다
        /// (반올림한 값을 그대로 두면 원래 값이 바뀌지 않는다).
        /// </summary>
        private static float NumberField(string key, string label, float value, out bool changed)
        {
            var shown = (float)Math.Round(value, 4);
            GUI.SetNextControlName(FieldPrefix + key);
            var result = EditorGUILayout.DelayedFloatField(label, shown);
            changed = result != shown;
            return changed ? result : value;
        }

        /// <summary>
        /// 편집 중인 칸을 먼저 확정한 뒤 action을 실행한다. 칸을 편집 중이면 포커스를 풀고(확정은 다음 그리기에서 일어난다),
        /// 칸에 포커스가 없어진 뒤의 그리기에서 실행한다. 편집 중이 아니면 그리기가 끝난 뒤 바로 실행한다.
        /// </summary>
        private void RunAfterCommit(Action action)
        {
            if (fieldOwner == null)
            {
                Later(action);
                return;
            }

            afterCommit.Add(action);
            ReleaseFocus();
            Repaint();
        }

        /// <summary>
        /// 그리기 끝에 칸 포커스를 본다. 칸에 포커스가 있으면 그 칸을 그린 물체를 편집 대상으로 기억하고,
        /// 포커스가 없어진 Repaint에서 대상을 잊고 확정을 기다리던 명령을 다음 그리기에 실행한다.
        /// </summary>
        private void TrackFieldFocus()
        {
            var focused = GUI.GetNameOfFocusedControl();
            if (!string.IsNullOrEmpty(focused) && focused.StartsWith(FieldPrefix, StringComparison.Ordinal))
            {
                if (fieldOwner == null)
                {
                    fieldOwner = selected;
                }

                return;
            }

            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            var ownerChanged = fieldOwner != null && fieldOwner != selected;
            fieldOwner = null;
            if (afterCommit.Count > 0)
            {
                pending.AddRange(afterCommit);
                afterCommit.Clear();
                Repaint();
            }
            else if (ownerChanged)
            {
                Repaint();
            }
        }

        private void ReleaseFocus()
        {
            // 포커스만 옮긴다. 편집 중이던 지연 칸(Delayed*Field)은 포커스를 잃을 때 값을 확정한다.
            GUIUtility.keyboardControl = 0;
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
            foreach (var action in actions)
            {
                action();
            }

            KeepSelection();
            Repaint();
        }

        private void Notify(string text)
        {
            lastNotification = text;
            ShowNotification(new GUIContent(text));
        }

        private static int DefaultAsk(string message, string ok, string cancel, string alt)
        {
            if (alt == null)
            {
                return EditorUtility.DisplayDialog(Title, message, ok, cancel) ? 0 : 1;
            }

            return EditorUtility.DisplayDialogComplex(Title, message, ok, cancel, alt);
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
