using System.Linq;
using MouseGame.Net;
using UnityEngine;
using UnityEngine.UI;

namespace MouseGame.UI
{
    public class MainMenuUI : MonoBehaviour
    {
        enum Page { Home, Multiplayer, HowTo }

        [Header("Pages")]
        [SerializeField] Canvas canvas;
        [SerializeField] GameObject homePage;
        [SerializeField] GameObject multiplayerPage;
        [SerializeField] GameObject howToPage;
        [SerializeField] GameObject createPopup;
        [SerializeField] Image backgroundDim;
        [SerializeField, Range(0f, 1f)] float homeDim = 0.6f;
        [SerializeField, Range(0f, 1f)] float pageDim = 0.93f;

        [Header("Home")]
        [SerializeField] Button multiplayerButton;
        [SerializeField] Button howToButton;
        [SerializeField] Button quitButton;
        [SerializeField] Text versionLabel;

        [Header("Find a game")]
        [SerializeField] Button[] backButtons;
        [SerializeField] InputField nameField;
        [SerializeField] InputField codeField;
        [SerializeField] Button connectButton;
        [SerializeField] Button refreshButton;
        [SerializeField] Button joinButton;
        [SerializeField] Button createLobbyButton;
        [SerializeField] RectTransform serverList;
        [SerializeField] GameObject serverRowTemplate;
        [SerializeField] Text serverCount;
        [SerializeField] Text status;
        [SerializeField] Color rowColor = new Color(0.26f, 0.21f, 0.18f, 1f);
        [SerializeField] Color selectedRowColor = new Color(0.55f, 0.42f, 0.16f, 1f);

        [Header("Create lobby popup")]
        [SerializeField] InputField lobbyField;
        [SerializeField] Button popupCancel;
        [SerializeField] Button popupCreate;

        sealed class Entry
        {
            public string Key, Name, Map, Code;
            public int Players, Max;
            public System.Action Join;
        }

        static readonly float[] Cols = { 0f, 0.48f, 0.72f, 0.85f, 1f };

        Page page = Page.Home;
        string selectedKey;
        System.Action selectedJoin;
        float lastRowClick;
        float connectTimeout, nextAutoRefresh;
        bool busy;

        void Start()
        {
            if (canvas == null) BuildLayout();
            Wire();
            if (OnlineLobby.Instance != null) OnlineLobby.Instance.ListChanged += RefreshList;

            if (!string.IsNullOrEmpty(ConnectionManager.PendingMenuMessage))
            {
                Open(Page.Multiplayer);
                SetStatus(L10n.T(ConnectionManager.PendingMenuMessage), UIKit.Bad);
                ConnectionManager.PendingMenuMessage = null;
            }
            else Open(Page.Home);
        }

        void OnDestroy()
        {
            if (OnlineLobby.Instance != null) OnlineLobby.Instance.ListChanged -= RefreshList;
        }

        void Wire()
        {
            multiplayerButton.onClick.AddListener(GameAudio.UiClick);
            multiplayerButton.onClick.AddListener(() => Open(Page.Multiplayer));
            howToButton.onClick.AddListener(GameAudio.UiClick);
            howToButton.onClick.AddListener(() => Open(Page.HowTo));
            quitButton.onClick.AddListener(GameAudio.UiClick);
            quitButton.onClick.AddListener(Application.Quit);
            foreach (var b in backButtons)
            {
                b.onClick.AddListener(GameAudio.UiClick);
                b.onClick.AddListener(() => Open(Page.Home));
            }
            versionLabel.text = "v" + Application.version;

            nameField.text = ConnectionManager.PlayerName;
            nameField.onEndEdit.AddListener(v => ConnectionManager.PlayerName = v);
            codeField.text = "";
            codeField.onValueChanged.AddListener(v => { var up = v.ToUpperInvariant(); if (up != v) codeField.text = up; });
            connectButton.onClick.AddListener(GameAudio.UiClick);
            connectButton.onClick.AddListener(() => OnJoin(codeField.text));
            refreshButton.onClick.AddListener(GameAudio.UiClick);
            refreshButton.onClick.AddListener(SearchNow);
            joinButton.onClick.AddListener(GameAudio.UiClick);
            joinButton.onClick.AddListener(() => selectedJoin?.Invoke());
            createLobbyButton.onClick.AddListener(GameAudio.UiClick);
            createLobbyButton.onClick.AddListener(OpenCreatePopup);

            popupCancel.onClick.AddListener(GameAudio.UiClick);

            popupCancel.onClick.AddListener(CloseCreatePopup);
            popupCreate.onClick.AddListener(GameAudio.UiClick);
            popupCreate.onClick.AddListener(OnCreate);

            serverRowTemplate.SetActive(false);
            createPopup.SetActive(false);
            SetStatus("", UIKit.DimText);
        }

        void Open(Page p)
        {
            page = p;
            homePage.SetActive(p == Page.Home);
            multiplayerPage.SetActive(p == Page.Multiplayer);
            howToPage.SetActive(p == Page.HowTo);
            createPopup.SetActive(false);
            if (backgroundDim != null)
            {
                var c = backgroundDim.color;
                c.a = p == Page.Home ? homeDim : pageDim;
                backgroundDim.color = c;
            }
            if (p == Page.Multiplayer)
            {
                RefreshList();
                SearchNow();
            }
        }

        void OpenCreatePopup()
        {
            lobbyField.text = ConnectionManager.LobbyName;
            ((Text)lobbyField.placeholder).text = ConnectionManager.PlayerName + "'s game";
            createPopup.SetActive(true);
        }

        void CloseCreatePopup() => createPopup.SetActive(false);

        void OnCreate()
        {
            if (busy) return;
            ConnectionManager.LobbyName = lobbyField.text;
            CloseCreatePopup();
            OnHost();
        }

        void SearchNow()
        {
            nextAutoRefresh = Time.unscaledTime + 10f;
            OnlineLobby.Instance?.Search();
        }

        void RefreshList()
        {
            if (this == null || serverList == null) return;
            var online = OnlineLobby.Instance;
            bool searching = online != null && online.IsSearching;

            var entries = new System.Collections.Generic.List<Entry>();
            if (online != null)
                foreach (var g in online.Found.Where(g => g.Joinable).OrderBy(g => g.Name))
                {
                    var game = g;
                    entries.Add(new Entry { Key = g.Code, Name = g.Name, Players = g.Players, Max = g.MaxPlayers,
                        Map = string.IsNullOrEmpty(g.MapKey) ? "—" : L10n.T(g.MapKey), Code = g.Code,
                        Join = () => OnJoin(game.Code) });
                }

            serverCount.text = searching ? L10n.T("searching") : L10n.F("servers_n", entries.Count);

            UIKit.Clear(serverList);
            Entry selected = null;
            foreach (var e in entries) if (e.Key == selectedKey) selected = e;
            selectedJoin = selected != null ? selected.Join : null;
            if (selected == null) selectedKey = null;
            UpdateJoinButton();

            if (entries.Count == 0)
            {
                string msg = searching ? L10n.T("searching") : L10n.T("no_servers");
                if (!searching && online != null && !string.IsNullOrEmpty(online.LastError)) msg = ErrorText(online.LastError) + "\n" + msg;
                var t = UIKit.Label(serverList, msg, 30, TextAnchor.MiddleCenter, UIKit.DimText);
                t.Height(160);
                return;
            }
            foreach (var e in entries) AddRow(e);
        }

        void AddRow(Entry e)
        {
            var row = Instantiate(serverRowTemplate, serverList);
            row.name = "Row " + e.Name;
            row.SetActive(true);
            var img = row.GetComponent<Image>();
            img.color = e.Key == selectedKey ? selectedRowColor : rowColor;
            var cells = row.GetComponentsInChildren<Text>(true);
            string[] values = { e.Name, e.Map, e.Players + " / " + e.Max, e.Code };
            for (int c = 0; c < cells.Length && c < values.Length; c++) cells[c].text = values[c];
            var entry = e;
            row.GetComponent<Button>().onClick.AddListener(GameAudio.UiClick);
            row.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (selectedKey == entry.Key && Time.unscaledTime - lastRowClick < 0.6f) { entry.Join(); return; }
                lastRowClick = Time.unscaledTime;
                selectedKey = entry.Key;
                RefreshList();
            });
        }

        void UpdateJoinButton()
        {
            if (joinButton != null) joinButton.interactable = selectedJoin != null && !busy;
        }

        static string ErrorText(string err)
        {
            if (string.IsNullOrEmpty(err)) return L10n.T("conn_failed");
            string t = L10n.T(err);
            return t != err ? t : L10n.F("online_error", err);
        }

        void SaveFields()
        {
            if (nameField != null) ConnectionManager.PlayerName = nameField.text;
        }

        async void OnHost()
        {
            if (busy) return;
            busy = true;
            SaveFields();
            SetStatus(L10n.T("creating"), UIKit.DimText);
            bool ok = await ConnectionManager.Instance.Host();
            busy = false;
            if (this == null) return;
            UpdateJoinButton();
            if (!ok) SetStatus(ErrorText(ConnectionManager.Instance.LastError), UIKit.Bad);
        }

        async void OnJoin(string code)
        {
            if (busy) return;
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { SetStatus(L10n.T("enter_code"), UIKit.Bad); return; }
            busy = true;
            SaveFields();
            SetStatus(L10n.F("joining_room", code), UIKit.DimText);
            bool ok = await ConnectionManager.Instance.Join(code);
            busy = false;
            if (this == null) return;
            UpdateJoinButton();
            if (!ok) { SetStatus(ErrorText(ConnectionManager.Instance.LastError), UIKit.Bad); return; }
            connectTimeout = Time.unscaledTime + 15f;
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (page != Page.Home && kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (createPopup.activeSelf) CloseCreatePopup();
                else Open(Page.Home);
            }
#endif
            if (page == Page.Multiplayer && !busy && !createPopup.activeSelf && Time.unscaledTime > nextAutoRefresh) SearchNow();
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (connectTimeout > 0f && nm != null && !nm.IsListening && !nm.ShutdownInProgress)
            {
                connectTimeout = 0f;
                string reason = string.IsNullOrEmpty(nm.DisconnectReason) ? "conn_failed" : nm.DisconnectReason;
                SetStatus(L10n.T(reason), UIKit.Bad);
            }
            else if (connectTimeout > 0f && Time.unscaledTime > connectTimeout && nm != null && !nm.IsConnectedClient)
            {
                connectTimeout = 0f;
                nm.Shutdown();
                SetStatus(L10n.T("conn_failed"), UIKit.Bad);
            }
        }

        void SetStatus(string text, Color c)
        {
            if (status == null) return;
            status.text = text;
            status.color = c;
        }

        public void BuildLayout()
        {
            canvas = UIKit.SetupCanvas(gameObject, 0);
            var root = transform;
            BuildBackground(root);

            homePage = UIKit.Rect("HomePage", root).Anchor(0, 0, 1, 1).gameObject;
            BuildHome(homePage.transform);
            multiplayerPage = UIKit.Rect("FindGamePage", root).Anchor(0, 0, 1, 1).gameObject;
            BuildMultiplayer(multiplayerPage.transform);
            howToPage = UIKit.Rect("HowToPage", root).Anchor(0, 0, 1, 1).gameObject;
            BuildHowTo(howToPage.transform);
            BuildCreatePopup(root);
            backButtons = new[] { BackButton(multiplayerPage.transform), BackButton(howToPage.transform) };
            multiplayerPage.SetActive(false);
            howToPage.SetActive(false);
        }

        void BuildBackground(Transform root)
        {
            var sprite = Resources.Load<Sprite>("UI/MenuBackground");
            var bg = UIKit.Img(root, "Background", sprite != null ? Color.white : new Color(0.16f, 0.12f, 0.10f, 1f), false, false);
            bg.rectTransform.Anchor(0, 0, 1, 1);
            if (sprite == null) return;
            bg.sprite = sprite;
            bg.type = Image.Type.Simple;
            var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = sprite.rect.width / sprite.rect.height;
            backgroundDim = UIKit.Img(root, "BackgroundDim", new Color(0.10f, 0.06f, 0.03f, homeDim), false, false);
            backgroundDim.rectTransform.Anchor(0, 0, 1, 1);
        }

        void BuildHome(Transform root)
        {
            var title = UIKit.Label(root, L10n.T("title"), 110, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            title.name = "Title";
            TitleOutline(title);
            title.rectTransform.Anchor(0, 0.68f, 1, 0.92f, new Vector2(40, 0), new Vector2(-40, 0));

            var col = UIKit.Rect("Buttons", root);
            col.Place(new Vector2(0.5f, 0.5f), new Vector2(0, -120), new Vector2(620, 400));
            col.pivot = new Vector2(0.5f, 0.5f);
            var vl = col.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 24; vl.childControlHeight = true; vl.childControlWidth = true;
            vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;

            multiplayerButton = UIKit.Btn(col, L10n.T("multiplayer"), null, UIKit.Accent, 52);
            multiplayerButton.name = "MultiplayerButton";
            multiplayerButton.ButtonText().color = new Color(0.2f, 0.12f, 0.05f);
            multiplayerButton.Height(140);
            howToButton = UIKit.Btn(col, L10n.T("how_to_play"), null, null, 42);
            howToButton.name = "HowToPlayButton";
            howToButton.Height(110);
            quitButton = UIKit.Btn(col, L10n.T("quit"), null, UIKit.Bad, 36);
            quitButton.name = "QuitButton";
            quitButton.Height(100);

            versionLabel = UIKit.Label(root, "v0.0.0", 24, TextAnchor.LowerRight, UIKit.DimText);
            versionLabel.name = "Version";
            versionLabel.rectTransform.Anchor(0.5f, 0, 1, 0, new Vector2(0, 16), new Vector2(-24, 56));
        }

        void BuildHowTo(Transform root)
        {
            var title = UIKit.Label(root, L10n.T("how_to_play"), 64, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            title.name = "Title";
            TitleOutline(title);
            title.rectTransform.Anchor(0, 1, 1, 1, new Vector2(300, -130), new Vector2(-300, -24));

            string[] keys = { "goal", "carry", "shove", "trap", "cat", "safe" };
            Color[] colors =
            {
                UIKit.Accent,
                new Color(0.98f, 0.62f, 0.25f),
                new Color(0.40f, 0.65f, 0.95f),
                new Color(0.80f, 0.45f, 0.35f),
                UIKit.Bad,
                UIKit.Good,
            };
            var grid = UIKit.Rect("Cards", root).Anchor(0, 0, 1, 1, new Vector2(40, 36), new Vector2(-40, -150));
            for (int i = 0; i < keys.Length; i++)
            {
                int col = i % 3, row = i / 3;
                float x0 = col / 3f, x1 = (col + 1) / 3f, y1 = 1f - row / 2f, y0 = 1f - (row + 1) / 2f;
                var card = UIKit.PanelBox(grid, "Card " + (i + 1)).rectTransform;
                card.Anchor(x0, y0, x1, y1, new Vector2(12, 12), new Vector2(-12, -12));

                var stripe = UIKit.Img(card, "Stripe", colors[i], false, false).rectTransform;
                stripe.Anchor(0, 1, 1, 1, new Vector2(0, -10), Vector2.zero);

                var badge = UIKit.Img(card, "Badge", colors[i], true, false);
                badge.sprite = UIKit.Round;
                badge.type = Image.Type.Simple;
                badge.rectTransform.Place(new Vector2(0, 1), new Vector2(28, -34), new Vector2(76, 76));
                var num = UIKit.Label(badge.transform, (i + 1).ToString(), 40, TextAnchor.MiddleCenter, new Color(0.18f, 0.11f, 0.05f), FontStyle.Bold);
                num.rectTransform.Anchor(0, 0, 1, 1);

                var head = UIKit.Label(card, L10n.T("help_" + keys[i] + "_t"), 40, TextAnchor.MiddleLeft, colors[i], FontStyle.Bold);
                head.name = "Heading";
                head.rectTransform.Anchor(0, 1, 1, 1, new Vector2(124, -110), new Vector2(-20, -30));

                var body = UIKit.Label(card, L10n.T("help_" + keys[i]), 34, TextAnchor.UpperLeft, UIKit.TextCol);
                body.name = "Body";
                body.lineSpacing = 1.1f;
                body.resizeTextForBestFit = true;
                body.resizeTextMinSize = 20;
                body.resizeTextMaxSize = 34;
                body.rectTransform.Anchor(0, 0, 1, 1, new Vector2(30, 24), new Vector2(-28, -128));
            }
        }

        void BuildMultiplayer(Transform root)
        {
            var title = UIKit.Label(root, L10n.T("find_game"), 60, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            title.name = "Title";
            TitleOutline(title);
            title.rectTransform.Anchor(0, 1, 1, 1, new Vector2(300, -120), new Vector2(-300, -24));

            nameField = UIKit.Field(root, L10n.T("your_name"), "", 34, 16);
            nameField.name = "NameField";
            ((RectTransform)nameField.transform).Place(new Vector2(1, 1), new Vector2(-30, -30), new Vector2(400, 80));
            var nameCap = UIKit.Label(root, L10n.T("your_name") + ":", 28, TextAnchor.MiddleRight, UIKit.DimText);
            nameCap.name = "NameCaption";
            nameCap.rectTransform.Place(new Vector2(1, 1), new Vector2(-445, -30), new Vector2(220, 80));

            var listTitle = UIKit.Label(root, L10n.T("servers"), 36, TextAnchor.MiddleLeft, UIKit.Accent, FontStyle.Bold);
            listTitle.name = "ListTitle";
            listTitle.rectTransform.Place(new Vector2(0, 1), new Vector2(40, -140), new Vector2(600, 76));
            refreshButton = UIKit.Btn(root, L10n.T("refresh"), null, null, 30);
            refreshButton.name = "RefreshButton";
            ((RectTransform)refreshButton.transform).Place(new Vector2(1, 1), new Vector2(-30, -140), new Vector2(230, 76));
            serverCount = UIKit.Label(root, "", 28, TextAnchor.MiddleRight, UIKit.DimText);
            serverCount.name = "ServerCount";
            serverCount.rectTransform.Place(new Vector2(1, 1), new Vector2(-280, -140), new Vector2(520, 76));

            var table = UIKit.PanelBox(root, "Table").rectTransform;
            table.Anchor(0, 0, 1, 1, new Vector2(30, 190), new Vector2(-30, -230));
            var header = UIKit.Rect("Header", table).Anchor(0, 1, 1, 1, new Vector2(16, -64), new Vector2(-16, -8));
            string[] heads = { "col_server", "map", "col_players", "col_code" };
            for (int c = 0; c < heads.Length; c++)
            {
                var h = UIKit.Label(header, L10n.T(heads[c]), 26, c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, UIKit.DimText, FontStyle.Bold);
                h.name = heads[c];
                h.rectTransform.Anchor(Cols[c], 0, Cols[c + 1], 1, new Vector2(c == 0 ? 24 : 0, 0), Vector2.zero);
            }
            UIKit.Img(table, "Line", new Color(1, 1, 1, 0.08f), false, false).rectTransform.Anchor(0, 1, 1, 1, new Vector2(16, -68), new Vector2(-16, -66));
            serverList = UIKit.ScrollList(table, "Servers", out _, 4f);
            ((RectTransform)serverList.parent.parent).Anchor(0, 0, 1, 1, new Vector2(12, 12), new Vector2(-12, -74));
            serverRowTemplate = BuildServerRowTemplate(table);

            codeField = UIKit.Field(root, L10n.T("code_hint"), "", 32, 8);
            codeField.name = "RoomCodeField";
            codeField.contentType = InputField.ContentType.Alphanumeric;
            codeField.characterValidation = InputField.CharacterValidation.Alphanumeric;
            ((RectTransform)codeField.transform).Place(new Vector2(0, 0), new Vector2(30, 40), new Vector2(440, 110));
            connectButton = UIKit.Btn(root, L10n.T("connect"), null, null, 32);
            connectButton.name = "ConnectButton";
            ((RectTransform)connectButton.transform).Place(new Vector2(0, 0), new Vector2(485, 40), new Vector2(220, 110));

            status = UIKit.Label(root, "", 28, TextAnchor.MiddleCenter, UIKit.DimText);
            status.name = "Status";
            status.rectTransform.Anchor(0, 0, 1, 0, new Vector2(720, 40), new Vector2(-760, 150));

            joinButton = UIKit.Btn(root, L10n.T("join"), null, UIKit.Good, 38);
            joinButton.name = "JoinButton";
            ((RectTransform)joinButton.transform).Place(new Vector2(1, 0), new Vector2(-400, 40), new Vector2(330, 110));
            createLobbyButton = UIKit.Btn(root, L10n.T("create_lobby"), null, UIKit.Accent, 38);
            createLobbyButton.name = "CreateLobbyButton";
            createLobbyButton.ButtonText().color = new Color(0.2f, 0.12f, 0.05f);
            ((RectTransform)createLobbyButton.transform).Place(new Vector2(1, 0), new Vector2(-30, 40), new Vector2(350, 110));
        }

        GameObject BuildServerRowTemplate(Transform parent)
        {
            var row = UIKit.Img(parent, "ServerRowTemplate", rowColor, false);
            row.Height(76);
            var btn = row.gameObject.AddComponent<Button>();
            btn.targetGraphic = row;
            var cb = btn.colors; cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f); cb.pressedColor = new Color(0.85f, 0.85f, 0.85f); btn.colors = cb;
            string[] names = { "Name", "Map", "Players", "Code" };
            for (int c = 0; c < names.Length; c++)
            {
                var l = UIKit.Label(row.transform, names[c], c == 0 ? 32 : 28, c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, c == 0 ? UIKit.TextCol : UIKit.DimText, c == 0 ? FontStyle.Bold : FontStyle.Normal);
                l.name = names[c];
                if (c > 0) l.horizontalOverflow = HorizontalWrapMode.Overflow;
                l.rectTransform.Anchor(Cols[c], 0, Cols[c + 1], 1, new Vector2(c == 0 ? 24 : 0, 0), Vector2.zero);
            }
            row.rectTransform.Anchor(0, 1, 1, 1, new Vector2(12, -160), new Vector2(-12, -84));
            row.gameObject.SetActive(false);
            return row.gameObject;
        }

        void BuildCreatePopup(Transform root)
        {
            var shade = UIKit.Img(root, "CreateLobbyPopup", new Color(0, 0, 0, 0.65f), false);
            shade.rectTransform.Anchor(0, 0, 1, 1);
            createPopup = shade.gameObject;
            var box = UIKit.PanelBox(shade.transform, "Box").rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980, 500));
            box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = Vector2.zero;

            var t = UIKit.Label(box, L10n.T("create_lobby"), 52, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            t.name = "Title";
            t.rectTransform.Anchor(0, 1, 1, 1, new Vector2(30, -110), new Vector2(-30, -20));

            var cap = UIKit.Label(box, L10n.T("lobby_name"), 28, TextAnchor.LowerLeft, UIKit.DimText);
            cap.name = "Caption";
            cap.rectTransform.Anchor(0, 1, 1, 1, new Vector2(50, -160), new Vector2(-50, -120));
            lobbyField = UIKit.Field(box, "Mouse's game", "", 36, 30);
            lobbyField.name = "LobbyNameField";
            ((RectTransform)lobbyField.transform).Anchor(0, 1, 1, 1, new Vector2(50, -260), new Vector2(-50, -170));

            var hint = UIKit.Label(box, L10n.T("hint_online"), 26, TextAnchor.MiddleCenter, UIKit.DimText);
            hint.name = "Hint";
            hint.rectTransform.Anchor(0, 1, 1, 1, new Vector2(50, -340), new Vector2(-50, -275));

            popupCancel = UIKit.Btn(box, L10n.T("cancel"), null, null, 34);
            popupCancel.name = "CancelButton";
            ((RectTransform)popupCancel.transform).Anchor(0, 0, 0.5f, 0, new Vector2(50, 40), new Vector2(-8, 130));
            popupCreate = UIKit.Btn(box, L10n.T("create"), null, UIKit.Accent, 38);
            popupCreate.name = "CreateButton";
            popupCreate.ButtonText().color = new Color(0.2f, 0.12f, 0.05f);
            ((RectTransform)popupCreate.transform).Anchor(0.5f, 0, 1, 0, new Vector2(8, 40), new Vector2(-50, 130));
            createPopup.SetActive(false);
        }

        static void TitleOutline(Text t)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.16f, 0.08f, 0.03f, 0.95f);
            o.effectDistance = new Vector2(5, -5);
        }

        static Button BackButton(Transform root)
        {
            var back = UIKit.Btn(root, "< " + L10n.T("back"), null, null, 32);
            back.name = "BackButton";
            ((RectTransform)back.transform).Place(new Vector2(0, 1), new Vector2(30, -30), new Vector2(240, 80));
            return back;
        }
    }
}
