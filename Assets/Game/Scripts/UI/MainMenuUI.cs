using System.Linq;
using MouseGame.Net;
using UnityEngine;
using UnityEngine.UI;

namespace MouseGame.UI
{
    public class MainMenuUI : MonoBehaviour
    {
        enum Page { Home, Multiplayer, HowTo }

        Page page = Page.Home;
        Canvas canvas;
        InputField nameField, lobbyField, codeField;
        RectTransform list;
        Text status, browserTitle;
        Button joinButton;
        GameObject createPopup;
        string selectedKey;
        System.Action selectedJoin;
        float lastRowClick;
        float connectTimeout, nextAutoRefresh;
        bool busy;
        string pendingStatus;
        Color pendingStatusColor;

        void Start()
        {
            if (OnlineLobby.Instance != null) OnlineLobby.Instance.ListChanged += RefreshList;

            if (!string.IsNullOrEmpty(ConnectionManager.PendingMenuMessage))
            {
                pendingStatus = L10n.T(ConnectionManager.PendingMenuMessage);
                pendingStatusColor = UIKit.Bad;
                ConnectionManager.PendingMenuMessage = null;
                page = Page.Multiplayer;
            }
            Open(page);
        }

        void OnDestroy()
        {
            if (OnlineLobby.Instance != null) OnlineLobby.Instance.ListChanged -= RefreshList;
        }

        void Open(Page p)
        {
            page = p;
            Rebuild();
            if (page == Page.Multiplayer) SearchNow();
        }

        void Rebuild()
        {
            if (canvas != null) Destroy(canvas.gameObject);
            list = null; status = null; browserTitle = null; joinButton = null; createPopup = null;
            canvas = UIKit.CreateCanvas("MainMenuCanvas", 0);
            var root = canvas.transform;
            UIKit.Img(root, "Bg", new Color(0.16f, 0.12f, 0.10f, 1f), false).rectTransform.Anchor(0, 0, 1, 1);

            switch (page)
            {
                case Page.Home: BuildHome(root); break;
                case Page.Multiplayer: BuildMultiplayer(root); RefreshList(); break;
                case Page.HowTo: BuildHowTo(root); break;
            }
            if (status != null && pendingStatus != null) { SetStatus(pendingStatus, pendingStatusColor); pendingStatus = null; }
        }

        void BuildHome(Transform root)
        {
            var title = UIKit.Label(root, L10n.T("title"), 110, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            title.rectTransform.Anchor(0, 0.68f, 1, 0.92f, new Vector2(40, 0), new Vector2(-40, 0));

            var col = UIKit.Rect("Buttons", root);
            col.Place(new Vector2(0.5f, 0.5f), new Vector2(0, -120), new Vector2(620, 400));
            col.pivot = new Vector2(0.5f, 0.5f);
            var vl = col.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 24; vl.childControlHeight = true; vl.childControlWidth = true;
            vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;

            var mp = UIKit.Btn(col, L10n.T("multiplayer"), () => Open(Page.Multiplayer), UIKit.Accent, 52);
            mp.ButtonText().color = new Color(0.2f, 0.12f, 0.05f);
            mp.Height(140);
            UIKit.Btn(col, L10n.T("how_to_play"), () => Open(Page.HowTo), null, 42).Height(110);
            UIKit.Btn(col, L10n.T("quit"), Application.Quit, UIKit.Bad, 36).Height(100);

            var ver = UIKit.Label(root, "v" + Application.version, 24, TextAnchor.LowerRight, UIKit.DimText);
            ver.rectTransform.Anchor(0.5f, 0, 1, 0, new Vector2(0, 16), new Vector2(-24, 56));
        }

        void BuildHowTo(Transform root)
        {
            BackButton(root);
            var title = UIKit.Label(root, L10n.T("how_to_play"), 64, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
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
                var card = UIKit.PanelBox(grid, "Card").rectTransform;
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
                head.rectTransform.Anchor(0, 1, 1, 1, new Vector2(124, -110), new Vector2(-20, -30));

                var body = UIKit.Label(card, L10n.T("help_" + keys[i]), 34, TextAnchor.UpperLeft, UIKit.TextCol);
                body.lineSpacing = 1.1f;
                body.resizeTextForBestFit = true;
                body.resizeTextMinSize = 20;
                body.resizeTextMaxSize = 34;
                body.rectTransform.Anchor(0, 0, 1, 1, new Vector2(30, 24), new Vector2(-28, -128));
            }
        }

        sealed class Entry
        {
            public string Key, Name, Map, Code;
            public int Players, Max;
            public System.Action Join;
        }

        static readonly float[] Cols = { 0f, 0.48f, 0.72f, 0.85f, 1f };

        void BuildMultiplayer(Transform root)
        {
            BackButton(root);
            var title = UIKit.Label(root, L10n.T("find_game"), 60, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            title.rectTransform.Anchor(0, 1, 1, 1, new Vector2(300, -120), new Vector2(-300, -24));

            nameField = UIKit.Field(root, L10n.T("your_name"), ConnectionManager.PlayerName, 34, 16);
            ((RectTransform)nameField.transform).Place(new Vector2(1, 1), new Vector2(-30, -30), new Vector2(400, 80));
            nameField.onEndEdit.AddListener(v => ConnectionManager.PlayerName = v);
            var nameCap = UIKit.Label(root, L10n.T("your_name") + ":", 28, TextAnchor.MiddleRight, UIKit.DimText);
            nameCap.rectTransform.Place(new Vector2(1, 1), new Vector2(-445, -30), new Vector2(220, 80));

            var listTitle = UIKit.Label(root, L10n.T("servers"), 36, TextAnchor.MiddleLeft, UIKit.Accent, FontStyle.Bold);
            listTitle.rectTransform.Place(new Vector2(0, 1), new Vector2(40, -140), new Vector2(600, 76));
            var refresh = UIKit.Btn(root, L10n.T("refresh"), SearchNow, null, 30);
            ((RectTransform)refresh.transform).Place(new Vector2(1, 1), new Vector2(-30, -140), new Vector2(230, 76));
            browserTitle = UIKit.Label(root, "", 28, TextAnchor.MiddleRight, UIKit.DimText);
            browserTitle.rectTransform.Place(new Vector2(1, 1), new Vector2(-280, -140), new Vector2(520, 76));

            var table = UIKit.PanelBox(root, "Table").rectTransform;
            table.Anchor(0, 0, 1, 1, new Vector2(30, 190), new Vector2(-30, -230));
            var header = UIKit.Rect("Header", table).Anchor(0, 1, 1, 1, new Vector2(16, -64), new Vector2(-16, -8));
            string[] heads = { "col_server", "map", "col_players", "col_code" };
            for (int c = 0; c < heads.Length; c++)
            {
                var h = UIKit.Label(header, L10n.T(heads[c]), 26, c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, UIKit.DimText, FontStyle.Bold);
                h.rectTransform.Anchor(Cols[c], 0, Cols[c + 1], 1, new Vector2(c == 0 ? 24 : 0, 0), Vector2.zero);
            }
            UIKit.Img(table, "Line", new Color(1, 1, 1, 0.08f), false, false).rectTransform.Anchor(0, 1, 1, 1, new Vector2(16, -68), new Vector2(-16, -66));
            list = UIKit.ScrollList(table, "Servers", out _, 4f);
            ((RectTransform)list.parent.parent).Anchor(0, 0, 1, 1, new Vector2(12, 12), new Vector2(-12, -74));

            codeField = UIKit.Field(root, L10n.T("code_hint"), PlayerPrefs.GetString("last_code", ""), 32, 8);
            codeField.contentType = InputField.ContentType.Alphanumeric;
            codeField.characterValidation = InputField.CharacterValidation.Alphanumeric;
            codeField.onValueChanged.AddListener(v => { var up = v.ToUpperInvariant(); if (up != v) codeField.text = up; });
            ((RectTransform)codeField.transform).Place(new Vector2(0, 0), new Vector2(30, 40), new Vector2(440, 110));
            var connect = UIKit.Btn(root, L10n.T("connect"), () => OnJoin(codeField.text), null, 32);
            ((RectTransform)connect.transform).Place(new Vector2(0, 0), new Vector2(485, 40), new Vector2(220, 110));

            status = UIKit.Label(root, "", 28, TextAnchor.MiddleCenter, UIKit.DimText);
            status.rectTransform.Anchor(0, 0, 1, 0, new Vector2(720, 40), new Vector2(-760, 150));

            joinButton = UIKit.Btn(root, L10n.T("join"), () => selectedJoin?.Invoke(), UIKit.Good, 38);
            ((RectTransform)joinButton.transform).Place(new Vector2(1, 0), new Vector2(-400, 40), new Vector2(330, 110));
            var create = UIKit.Btn(root, L10n.T("create_lobby"), OpenCreatePopup, UIKit.Accent, 38);
            create.ButtonText().color = new Color(0.2f, 0.12f, 0.05f);
            ((RectTransform)create.transform).Place(new Vector2(1, 0), new Vector2(-30, 40), new Vector2(350, 110));
            UpdateJoinButton();
        }

        void OpenCreatePopup()
        {
            if (createPopup != null) Destroy(createPopup);
            var shade = UIKit.Img(canvas.transform, "CreatePopup", new Color(0, 0, 0, 0.65f), false);
            shade.rectTransform.Anchor(0, 0, 1, 1);
            createPopup = shade.gameObject;
            var box = UIKit.PanelBox(shade.transform, "Box").rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980, 500));
            box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = Vector2.zero;

            var t = UIKit.Label(box, L10n.T("create_lobby"), 52, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            t.rectTransform.Anchor(0, 1, 1, 1, new Vector2(30, -110), new Vector2(-30, -20));

            var cap = UIKit.Label(box, L10n.T("lobby_name"), 28, TextAnchor.LowerLeft, UIKit.DimText);
            cap.rectTransform.Anchor(0, 1, 1, 1, new Vector2(50, -160), new Vector2(-50, -120));
            lobbyField = UIKit.Field(box, ConnectionManager.PlayerName + "'s game", ConnectionManager.LobbyName, 36, 30);
            ((RectTransform)lobbyField.transform).Anchor(0, 1, 1, 1, new Vector2(50, -260), new Vector2(-50, -170));

            var hint = UIKit.Label(box, L10n.T("hint_online"), 26, TextAnchor.MiddleCenter, UIKit.DimText);
            hint.rectTransform.Anchor(0, 1, 1, 1, new Vector2(50, -340), new Vector2(-50, -275));

            var cancel = UIKit.Btn(box, L10n.T("cancel"), CloseCreatePopup, null, 34);
            ((RectTransform)cancel.transform).Anchor(0, 0, 0.5f, 0, new Vector2(50, 40), new Vector2(-8, 130));
            var ok = UIKit.Btn(box, L10n.T("create"), OnCreate, UIKit.Accent, 38);
            ok.ButtonText().color = new Color(0.2f, 0.12f, 0.05f);
            ((RectTransform)ok.transform).Anchor(0.5f, 0, 1, 0, new Vector2(8, 40), new Vector2(-50, 130));
        }

        void CloseCreatePopup()
        {
            if (createPopup != null) Destroy(createPopup);
            createPopup = null;
            lobbyField = null;
        }

        void OnCreate()
        {
            if (busy) return;
            ConnectionManager.LobbyName = lobbyField != null ? lobbyField.text : ConnectionManager.LobbyName;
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
            if (this == null || list == null) return;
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

            if (browserTitle != null)
                browserTitle.text = searching ? L10n.T("searching") : L10n.F("servers_n", entries.Count);

            UIKit.Clear(list);
            Entry selected = null;
            foreach (var e in entries) if (e.Key == selectedKey) selected = e;
            selectedJoin = selected != null ? selected.Join : null;
            if (selected == null) selectedKey = null;
            UpdateJoinButton();

            if (entries.Count == 0)
            {
                string msg = searching ? L10n.T("searching") : L10n.T("no_servers");
                if (!searching && online != null && !string.IsNullOrEmpty(online.LastError)) msg = ErrorText(online.LastError) + "\n" + msg;
                var t = UIKit.Label(list, msg, 30, TextAnchor.MiddleCenter, UIKit.DimText);
                t.Height(160);
                return;
            }
            foreach (var e in entries) AddRow(e);
        }

        void AddRow(Entry e)
        {
            bool sel = e.Key == selectedKey;
            var row = UIKit.Img(list, "Row", sel ? new Color(0.55f, 0.42f, 0.16f, 1f) : new Color(0.26f, 0.21f, 0.18f, 1f), false);
            row.Height(76);
            var btn = row.gameObject.AddComponent<Button>();
            btn.targetGraphic = row;
            var cb = btn.colors; cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f); cb.pressedColor = new Color(0.85f, 0.85f, 0.85f); btn.colors = cb;
            var entry = e;
            btn.onClick.AddListener(() =>
            {
                if (selectedKey == entry.Key && Time.unscaledTime - lastRowClick < 0.6f) { entry.Join(); return; }
                lastRowClick = Time.unscaledTime;
                selectedKey = entry.Key;
                RefreshList();
            });

            string[] cells = { e.Name, e.Map, e.Players + " / " + e.Max, e.Code };
            for (int c = 0; c < cells.Length; c++)
            {
                var l = UIKit.Label(row.transform, cells[c], c == 0 ? 32 : 28, c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, c == 0 ? UIKit.TextCol : UIKit.DimText, c == 0 ? FontStyle.Bold : FontStyle.Normal);
                if (c > 0) l.horizontalOverflow = HorizontalWrapMode.Overflow;
                l.rectTransform.Anchor(Cols[c], 0, Cols[c + 1], 1, new Vector2(c == 0 ? 24 : 0, 0), Vector2.zero);
            }
        }

        void UpdateJoinButton()
        {
            if (joinButton != null) joinButton.interactable = selectedJoin != null && !busy;
        }

        void BackButton(Transform root)
        {
            var back = UIKit.Btn(root, "< " + L10n.T("back"), () => Open(Page.Home), null, 32);
            ((RectTransform)back.transform).Place(new Vector2(0, 1), new Vector2(30, -30), new Vector2(240, 80));
        }

        static void Caption(RectTransform parent, string text, ref float y)
        {
            var t = UIKit.Label(parent, text, 30, TextAnchor.LowerLeft, UIKit.DimText);
            t.rectTransform.Anchor(0, 1, 1, 1, new Vector2(34, y - 44), new Vector2(-30, y));
            y -= 50;
        }

        static RectTransform Place(Transform t, ref float y, float h)
        {
            var rt = (RectTransform)t;
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(30, y - h); rt.offsetMax = new Vector2(-30, y);
            y -= h + 14;
            return rt;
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
            PlayerPrefs.SetString("last_code", code);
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
                if (createPopup != null) CloseCreatePopup();
                else Open(Page.Home);
            }
#endif
            if (page == Page.Multiplayer && !busy && createPopup == null && Time.unscaledTime > nextAutoRefresh) SearchNow();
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
    }
}
