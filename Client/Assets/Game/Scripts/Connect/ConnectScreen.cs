using System.Collections.Generic;
using Game.Lobby;
using Game.Net;
using Game.Runtime;
using Game.Shared.Rooms;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.Connect
{
    /// <summary>
    /// 홈 화면과 대기 화면(#201, #363): 싱글이나 멀티(방 만들기, 방 코드)를 고르고, 방에서 캐릭터를 고르며 기다리다가, 방장이 시작한다.
    /// 서버 주소를 직접 넣는 접속은 개발용으로 남긴다.
    /// 같은 씬의 <see cref="IRoomFinder"/>로 방을 찾고 <see cref="IRoomSession"/>으로 들어간다. 그 값만 보여 주고 요청만 보낸다. 입장하면 게임 씬이 먼저 열리고 거기서 기다리므로,
    /// 이 화면은 RoomNetworkManager 오브젝트의 자식으로 두어 게임 씬 위에 남기고 판이 시작되면 숨긴다.
    /// <para>
    /// 글자를 입력받아야 해서 HUD(OnGUI)와 달리 uGUI를 쓴다. 새 Input System만 쓰는 이 프로젝트의 빌드에서 OnGUI는 입력을 받지 않는다.
    /// 화면이 뜰 때 이미 누르고 있던 마우스(결과 화면의 [메인으로], 사격)는 뗄 때까지 받지 않는다. 받으면 같은 자리의 버튼이 눌린다(#331).
    /// 모양과 배치는 임시이고 1920×1080 기준이다. 화면 부품은 켜질 때 코드로 만들므로 씬에서 이을 참조가 없다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ConnectScreen : MonoBehaviour
    {
        // 기획서의 이름 후보(가칭).
        private const string GameTitle = "작전명: 고요한 밤";

        private const float RowWidth = 640f;

        private static readonly Color Background = new Color(0.08f, 0.1f, 0.14f);
        private static readonly Color ButtonColor = new Color(0.25f, 0.4f, 0.6f);
        private static readonly Color PickedColor = new Color(0.2f, 0.55f, 0.35f);
        private static readonly Color FieldColor = new Color(0.18f, 0.2f, 0.26f);

        // 마지막으로 접속한 주소와 포트. 나갔다 오면 씬과 함께 화면이 새로 만들어지므로 게임이 켜져 있는 동안 여기에 남긴다(#331).
        private static string lastHost = ServerAddressInput.DefaultHost;
        private static string lastPort = ServerAddressInput.DefaultPort;

        private readonly List<Text> seatTexts = new List<Text>();
        private readonly List<HeroButton> heroButtons = new List<HeroButton>();

        private IRoomSession session;
        private IRoomFinder finder;
        private ConnectPage page;

        // 입장 전 화면의 안내(실패 이유). 다른 버튼을 누르면 지운다.
        private string notice = string.Empty;

        // 로비에 보낸 요청이 싱글인지.
        private bool single;
        private RoomSessionState seenState;
        private Font font;
        private GameObject root;
        private GraphicRaycaster raycaster;
        private bool shown;
        private RectTransform column;
        private RectTransform seatList;
        private GameObject homePage;
        private GameObject multiPage;
        private GameObject addressPage;
        private GameObject codeRow;
        private GameObject heroRow;
        private InputField codeField;
        private Text codeText;
        private InputField hostField;
        private InputField portField;
        private Text statusText;
        private Text leaveText;
        private Button startButton;
        private Button leaveButton;

        private void Start()
        {
            session = Find<IRoomSession>();
            finder = Find<IRoomFinder>();
            if (session == null || finder == null)
            {
                Debug.LogError("[Connect] 씬에 IRoomSession(MirrorRoomSession)이나 IRoomFinder(RoomFinder)가 없어 홈 화면을 열지 않는다.");
                enabled = false;
                return;
            }

            Build();
            notice = ConnectReadout.Describe(session.LastEnd);
            seenState = session.State;
            session.Changed += OnSessionChanged;
            finder.RoomFound += OnRoomFound;
            finder.RequestFailed += OnRequestFailed;
            Refresh();
        }

        private void Update()
        {
            // 누르고 있던 버튼은 아무것도 맞히지 못한 채 눌린 것으로 처리됐으므로, 떼는 프레임에 켜도 클릭이 되지 않는다.
            if (shown && !raycaster.enabled && !IsAnyPointerPressed())
            {
                raycaster.enabled = true;
            }
        }

        // 마우스를 누른 채 펜이나 터치가 끼어들면 Pointer.current가 바뀌므로 모두 본다.
        private static bool IsAnyPointerPressed()
        {
            foreach (var device in InputSystem.devices)
            {
                if (device is Pointer pointer && pointer.press.isPressed)
                {
                    return true;
                }
            }

            return false;
        }

        // 보이는 동안 커서를 쥔다. 대기하는 게임 씬에서 PlayerLook이 클릭으로 커서를 잠그지 않게 한다.
        private void LateUpdate()
        {
            if (root.activeSelf && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void OnDestroy()
        {
            CursorClaims.Release(this);
            if (session != null)
            {
                session.Changed -= OnSessionChanged;
            }

            if (finder != null)
            {
                finder.RoomFound -= OnRoomFound;
                finder.RequestFailed -= OnRequestFailed;
            }
        }

        private static T Find<T>() where T : class
        {
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (behaviour is T found)
                {
                    return found;
                }
            }

            return null;
        }

        private void OnSessionChanged()
        {
            if (session.State == RoomSessionState.Offline && seenState != RoomSessionState.Offline)
            {
                notice = ConnectReadout.Describe(session.LastEnd);
            }

            seenState = session.State;
            Refresh();
        }

        private void OnRoomFound(RoomInfo room)
        {
            session.Connect(room.Host, (ushort)room.Port, room.Code, single);
            Refresh();
        }

        private void OnRequestFailed(string message)
        {
            notice = message;
            Refresh();
        }

        private void Open(ConnectPage next)
        {
            page = next;
            notice = string.Empty;
            Refresh();
        }

        private void CreateRoom(bool alone)
        {
            single = alone;
            notice = string.Empty;
            finder.CreateRoom();
            Refresh();
        }

        private void JoinByCode()
        {
            single = false;
            notice = string.Empty;
            finder.JoinByCode(codeField.text);
            Refresh();
        }

        // 한 버튼이 때에 따라 뒤로, 취소, 나가기가 된다.
        private void Back()
        {
            if (session.State != RoomSessionState.Offline)
            {
                session.Leave();
            }
            else if (finder.IsBusy)
            {
                finder.Cancel();
                Refresh();
            }
            else
            {
                Open(ConnectPage.Home);
            }
        }

        private void Connect()
        {
            if (!ServerAddressInput.TryParse(hostField.text, portField.text, out var host, out var port, out var error))
            {
                notice = error;
                Refresh();
                return;
            }

            lastHost = hostField.text;
            lastPort = portField.text;
            session.Connect(host, port);
        }

        private void Refresh()
        {
            var readout = ConnectReadout.From(session, page, finder.IsBusy, notice);
            Show(readout.Visible);
            homePage.SetActive(readout.Page == ConnectPage.Home);
            multiPage.SetActive(readout.Page == ConnectPage.Multi);
            addressPage.SetActive(readout.Page == ConnectPage.Address);
            codeRow.SetActive(readout.RoomCode.Length > 0);
            codeText.text = "방 코드  " + readout.RoomCode;
            heroRow.SetActive(readout.Heroes.Count > 0);
            for (var i = 0; i < readout.Heroes.Count; i++)
            {
                heroButtons[i].Show(readout.Heroes[i]);
            }

            startButton.gameObject.SetActive(readout.ShowStart);
            startButton.interactable = readout.CanStart;
            leaveButton.gameObject.SetActive(readout.ShowLeave);
            leaveText.text = readout.LeaveText;
            statusText.text = readout.Status;

            seatList.gameObject.SetActive(readout.Seats.Count > 0);
            while (seatTexts.Count < readout.Seats.Count)
            {
                seatTexts.Add(AddText(seatList, "Seat", 32, 52f));
            }

            for (var i = 0; i < seatTexts.Count; i++)
            {
                var used = i < readout.Seats.Count;
                seatTexts[i].gameObject.SetActive(used);
                seatTexts[i].text = used ? readout.Seats[i] : string.Empty;
            }
        }

        private void Show(bool visible)
        {
            if (visible)
            {
                CursorClaims.Acquire(this);
                if (!shown)
                {
                    raycaster.enabled = false;
                }
            }
            else if (root.activeSelf)
            {
                // 판이 시작됐다. 한 번 더 클릭하지 않아도 조작되게 커서를 잠근다.
                CursorClaims.Release(this);
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            shown = visible;
            root.SetActive(visible);
        }

        // ---- 화면 부품 만들기 ----

        private void Build()
        {
            // 글꼴에 없는 한글은 운영체제 글꼴로 그려진다.
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            raycaster = root.GetComponent<GraphicRaycaster>();
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(root.transform, false);
            }

            var background = AddPanel(root.transform, "Background", Background);
            background.anchorMin = Vector2.zero;
            background.anchorMax = Vector2.one;
            background.sizeDelta = Vector2.zero;

            column = AddColumn(background, "Column", 24f);
            AddText(column, "Title", 56, 90f).text = GameTitle;

            var homeColumn = AddColumn(column, "Home", 16f);
            homePage = homeColumn.gameObject;
            AddButton(homeColumn, "SingleButton", "싱글", () => CreateRoom(true), out _);
            AddButton(homeColumn, "MultiButton", "멀티", () => Open(ConnectPage.Multi), out _);
            AddButton(homeColumn, "AddressButton", "주소로 접속 (개발용)", () => Open(ConnectPage.Address), out _);
            AddButton(homeColumn, "QuitButton", "종료", Application.Quit, out _);

            var multiColumn = AddColumn(column, "Multi", 16f);
            multiPage = multiColumn.gameObject;
            AddButton(multiColumn, "CreateButton", "방 만들기", () => CreateRoom(false), out _);
            codeField = AddField(multiColumn, "Code", "방 코드 다섯 글자", string.Empty, 16, JoinByCode);
            AddButton(multiColumn, "JoinButton", "방 코드로 입장", JoinByCode, out _);

            var formColumn = AddColumn(column, "Address", 16f);
            addressPage = formColumn.gameObject;
            hostField = AddField(formColumn, "Host", "서버 주소 (IP)", lastHost, 64, Connect);
            portField = AddField(formColumn, "Port", "포트", lastPort, 16, Connect);
            portField.contentType = InputField.ContentType.IntegerNumber;
            AddButton(formColumn, "ConnectButton", "접속", Connect, out _);

            var codeColumn = AddColumn(column, "RoomCode", 8f);
            codeRow = codeColumn.gameObject;
            codeText = AddText(codeColumn, "CodeText", 44, 64f);
            AddButton(codeColumn, "CopyButton", "코드 복사", () => GUIUtility.systemCopyBuffer = session.RoomCode, out _);

            seatList = AddColumn(column, "Seats", 8f);
            AddHeroRow();
            statusText = AddText(column, "Status", 28, 48f);
            startButton = AddButton(column, "StartButton", "시작", () => session.RequestStart(), out _);
            leaveButton = AddButton(column, "LeaveButton", string.Empty, Back, out leaveText);
        }

        private void AddHeroRow()
        {
            var row = new GameObject("Heroes", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(column, false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 20f;
            layout.childForceExpandWidth = false;
            heroRow = row;
            foreach (var hero in HeroText.All)
            {
                var button = AddButton(row.transform, hero + "Button", string.Empty, () => session.PickHero(hero), out var label);
                var size = button.GetComponent<LayoutElement>();
                size.preferredWidth = 300f;
                size.preferredHeight = 170f;
                label.fontSize = 24;
                heroButtons.Add(new HeroButton(button, label));
            }
        }

        private readonly struct HeroButton
        {
            private readonly Button button;
            private readonly Text label;

            public HeroButton(Button button, Text label)
            {
                this.button = button;
                this.label = label;
            }

            public void Show(HeroChoice choice)
            {
                button.interactable = choice.CanPick;
                button.targetGraphic.color = choice.Mine ? PickedColor : ButtonColor;
                label.text = HeroText.Name(choice.Hero) + "\n" + HeroText.Summary(choice.Hero) + "\n"
                             + (choice.Mine ? "내 캐릭터" : choice.Owner);
            }
        }

        private static RectTransform AddPanel(Transform parent, string name, Color color)
        {
            var panel = new GameObject(name, typeof(Image));
            panel.transform.SetParent(parent, false);
            panel.GetComponent<Image>().color = color;
            return (RectTransform)panel.transform;
        }

        private static RectTransform AddColumn(Transform parent, string name, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            go.transform.SetParent(parent, false);
            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = false;
            var fitter = go.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return (RectTransform)go.transform;
        }

        private static void SetRowSize(Component target, float height)
        {
            var element = target.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = RowWidth;
            element.preferredHeight = height;
        }

        private Text AddText(Transform parent, string name, int size, float height)
        {
            var text = NewText(parent, name, size, TextAnchor.MiddleCenter);
            SetRowSize(text, height);
            return text;
        }

        private Text NewText(Transform parent, string name, int size, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = Color.white;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }

        private Button AddButton(Transform parent, string name, string label, UnityEngine.Events.UnityAction onClick,
            out Text labelText)
        {
            var rect = AddPanel(parent, name, ButtonColor);
            SetRowSize(rect, 72f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            button.onClick.AddListener(onClick);
            labelText = NewText(rect, "Label", 32, TextAnchor.MiddleCenter);
            Stretch(labelText.rectTransform, 0f);
            labelText.text = label;
            return button;
        }

        private InputField AddField(Transform parent, string name, string hint, string value, int maxLength,
            UnityEngine.Events.UnityAction submit)
        {
            var rect = AddPanel(parent, name, FieldColor);
            SetRowSize(rect, 68f);
            rect.gameObject.AddComponent<RectMask2D>();
            var field = rect.gameObject.AddComponent<InputField>();
            var text = NewText(rect, "Text", 32, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform, 20f);
            var placeholder = NewText(rect, "Hint", 32, TextAnchor.MiddleLeft);
            Stretch(placeholder.rectTransform, 20f);
            placeholder.text = hint;
            placeholder.color = new Color(1f, 1f, 1f, 0.4f);
            field.targetGraphic = rect.GetComponent<Image>();
            field.textComponent = text;
            field.placeholder = placeholder;
            field.characterLimit = maxLength;
            field.text = value;
            field.onSubmit.AddListener(_ => submit());
            return field;
        }

        private static void Stretch(RectTransform rect, float sideMargin)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(sideMargin, 0f);
            rect.offsetMax = new Vector2(-sideMargin, 0f);
        }
    }
}
