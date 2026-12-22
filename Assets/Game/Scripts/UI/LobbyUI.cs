using MouseGame.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace MouseGame.UI
{
    public class LobbyUI : MonoBehaviour
    {
        [SerializeField] Canvas canvas;
        [SerializeField] Text header;
        [SerializeField] Button leaveButton;
        [SerializeField] RectTransform playerList;
        [SerializeField] GameObject playerRowTemplate;
        [SerializeField] Text mapLabel;
        [SerializeField] Button mapPrev;
        [SerializeField] Button mapNext;
        [SerializeField] ChatPanel chat;
        [SerializeField] Button readyButton;
        [SerializeField] Button startButton;
        [SerializeField] Text hint;

        void Start()
        {
            if (canvas == null) BuildLayout();
            Wire();
            SessionManager.Changed += Refresh;
            Refresh();
        }

        void OnDestroy()
        {
            SessionManager.Changed -= Refresh;
        }

        static SessionManager S => SessionManager.Instance;
        static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        void Wire()
        {
            playerRowTemplate.SetActive(false);
            leaveButton.onClick.AddListener(GameAudio.UiClick);
            leaveButton.onClick.AddListener(() => ConnectionManager.Instance.Leave());
            mapPrev.onClick.AddListener(GameAudio.UiClick);
            mapPrev.onClick.AddListener(() => S?.ChangeMap(-1));
            mapNext.onClick.AddListener(GameAudio.UiClick);
            mapNext.onClick.AddListener(() => S?.ChangeMap(1));
            readyButton.onClick.AddListener(GameAudio.UiClick);
            readyButton.onClick.AddListener(() =>
            {
                if (S != null && S.TryGet(NetworkManager.Singleton.LocalClientId, out var me)) S.SetReady(!me.Ready);
            });
            startButton.onClick.AddListener(GameAudio.UiClick);
            startButton.onClick.AddListener(() => S?.StartMatch());
        }

        void Refresh()
        {
            var s = S;
            if (s == null || !s.IsSpawned) return;
            ulong me = NetworkManager.Singleton.LocalClientId;

            header.text = L10n.T("lobby") + ":  " + s.LobbyName.Value + (s.RoomCode.Value.Length > 0 ? "   <size=40><color=#e8dcc8>" + L10n.F("room_code", s.RoomCode.Value) + "</color></size>" : "");
            mapLabel.text = L10n.T(s.CurrentMap.NameKey);
            mapPrev.gameObject.SetActive(IsHost);
            mapNext.gameObject.SetActive(IsHost);

            UIKit.Clear(playerList);
            bool myReady = false;
            for (int i = 0; i < s.Players.Count; i++)
            {
                var p = s.Players[i];
                if (p.ClientId == me) myReady = p.Ready;
                var row = Instantiate(playerRowTemplate, playerList);
                row.name = "Player " + p.Name;
                row.SetActive(true);
                row.transform.Find("Colour").GetComponent<Image>().color = GameConfig.SlotColor(p.Slot);
                string tags = "";
                if (p.ClientId == NetworkManager.ServerClientId) tags += "  <size=24><color=#f9c840>[" + L10n.T("host_tag") + "]</color></size>";
                if (p.ClientId == me) tags += "  <size=24><color=#bfb39e>(" + L10n.T("you_tag") + ")</color></size>";
                row.transform.Find("Name").GetComponent<Text>().text = p.Name + tags;
                var st = row.transform.Find("Status").GetComponent<Text>();
                st.text = p.Ready ? "✔ " + L10n.T("ready") : L10n.T("not_ready");
                st.color = p.Ready ? UIKit.Good : UIKit.DimText;
            }

            readyButton.ButtonText().text = myReady ? L10n.T("cancel_ready") : L10n.T("set_ready");
            readyButton.image.color = myReady ? UIKit.ButtonCol : UIKit.Good;
            startButton.gameObject.SetActive(IsHost);
            startButton.interactable = s.AllReady && s.Phase == SessionPhase.Lobby;
            hint.text = s.AllReady ? (IsHost ? "" : L10n.T("wait_host")) : L10n.T("wait_ready");
        }

        public void BuildLayout()
        {
            canvas = UIKit.SetupCanvas(gameObject, 0);
            var root = transform;
            UIKit.Img(root, "Background", new Color(0.16f, 0.12f, 0.10f, 1f), false).rectTransform.Anchor(0, 0, 1, 1);

            header = UIKit.Label(root, "Lobby: Mouse's game", 60, TextAnchor.MiddleLeft, UIKit.Accent, FontStyle.Bold);
            header.name = "Header";
            header.supportRichText = true;
            header.rectTransform.Anchor(0, 1, 1, 1, new Vector2(50, -130), new Vector2(-400, -20));
            leaveButton = UIKit.Btn(root, L10n.T("leave"), null, UIKit.Bad, 32);
            leaveButton.name = "LeaveButton";
            ((RectTransform)leaveButton.transform).Place(new Vector2(1, 1), new Vector2(-40, -35), new Vector2(240, 80));

            var left = UIKit.PanelBox(root, "Players").rectTransform.Anchor(0.03f, 0.22f, 0.50f, 0.85f);
            var pt = UIKit.Label(left, L10n.T("players"), 36, TextAnchor.MiddleLeft, UIKit.Accent, FontStyle.Bold);
            pt.name = "Title";
            pt.rectTransform.Anchor(0, 1, 1, 1, new Vector2(30, -80), new Vector2(-30, -16));
            playerList = UIKit.ScrollList(left, "List", out _, 12f);
            ((RectTransform)playerList.parent.parent).Anchor(0, 0, 1, 1, new Vector2(24, 24), new Vector2(-24, -90));
            playerRowTemplate = BuildPlayerRow(left);

            var mapBox = UIKit.PanelBox(root, "Map").rectTransform.Anchor(0.52f, 0.66f, 0.97f, 0.85f);
            var mt = UIKit.Label(mapBox, L10n.T("map"), 30, TextAnchor.MiddleLeft, UIKit.DimText);
            mt.name = "Caption";
            mt.rectTransform.Anchor(0, 1, 1, 1, new Vector2(30, -60), new Vector2(-30, -10));
            mapPrev = UIKit.Btn(mapBox, "<", null, null, 50);
            mapPrev.name = "PrevMap";
            ((RectTransform)mapPrev.transform).Place(new Vector2(0, 0), new Vector2(20, 20), new Vector2(110, 90));
            mapNext = UIKit.Btn(mapBox, ">", null, null, 50);
            mapNext.name = "NextMap";
            ((RectTransform)mapNext.transform).Place(new Vector2(1, 0), new Vector2(-20, 20), new Vector2(110, 90));
            mapLabel = UIKit.Label(mapBox, L10n.T(GameConfig.Maps[0].NameKey), 38, TextAnchor.MiddleCenter, UIKit.TextCol, FontStyle.Bold);
            mapLabel.name = "MapName";
            mapLabel.rectTransform.Anchor(0, 0, 1, 0, new Vector2(140, 20), new Vector2(-140, 110));

            chat = ChatPanel.CreateLayout(root);
            ((RectTransform)chat.transform).Anchor(0.52f, 0.22f, 0.97f, 0.64f);

            readyButton = UIKit.Btn(root, L10n.T("set_ready"), null, UIKit.Good, 44);
            readyButton.name = "ReadyButton";
            ((RectTransform)readyButton.transform).Anchor(0.03f, 0.04f, 0.33f, 0.18f);

            startButton = UIKit.Btn(root, L10n.T("start"), null, UIKit.Accent, 44);
            startButton.name = "StartButton";
            startButton.ButtonText().color = new Color(0.2f, 0.12f, 0.05f);
            ((RectTransform)startButton.transform).Anchor(0.67f, 0.04f, 0.97f, 0.18f);

            hint = UIKit.Label(root, "", 30, TextAnchor.MiddleCenter, UIKit.DimText);
            hint.name = "Hint";
            hint.rectTransform.Anchor(0.34f, 0.04f, 0.66f, 0.18f);
        }

        static GameObject BuildPlayerRow(Transform parent)
        {
            var row = UIKit.PanelBox(parent, "PlayerRowTemplate", new Color(0.28f, 0.23f, 0.19f, 1f));
            row.Height(96);
            row.rectTransform.Anchor(0, 1, 1, 1, new Vector2(24, -200), new Vector2(-24, -104));
            var dot = UIKit.Img(row.transform, "Colour", GameConfig.SlotColor(1));
            ((RectTransform)dot.transform).Place(new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(56, 56));
            var name = UIKit.Label(row.transform, "Player", 36);
            name.name = "Name";
            name.supportRichText = true;
            name.rectTransform.Anchor(0, 0, 1, 1, new Vector2(100, 0), new Vector2(-260, 0));
            var st = UIKit.Label(row.transform, L10n.T("not_ready"), 32, TextAnchor.MiddleRight, UIKit.DimText, FontStyle.Bold);
            st.name = "Status";
            st.rectTransform.Anchor(0, 0, 1, 1, new Vector2(100, 0), new Vector2(-24, 0));
            row.gameObject.SetActive(false);
            return row.gameObject;
        }
    }
}
