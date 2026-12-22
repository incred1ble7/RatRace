using System.Collections.Generic;
using System.Linq;
using MouseGame.Net;
using MouseGame.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MouseGame
{
    public class GameHUD : MonoBehaviour
    {
        public static GameHUD Instance { get; private set; }

        [Header("Top bar")]
        [SerializeField] Canvas canvas;
        [SerializeField] Text timer;
        [SerializeField] Text scores;
        [SerializeField] Button chatButton;
        [SerializeField] Button menuButton;
        [SerializeField] ChatPanel chatBox;

        [Header("Controls")]
        [SerializeField] GameObject joystickZone;
        [SerializeField] VirtualJoystick joystick;
        [SerializeField] Button dashButton;
        [SerializeField] Button trapButton;
        [SerializeField] Button jumpButton;
        [SerializeField] Image dashFill;
        [SerializeField] Image trapFill;

        [Header("Messages")]
        [SerializeField] Text carry;
        [SerializeField] Text toast;
        [SerializeField] Text bigText;
        [SerializeField] Text hint;

        [Header("World markers")]
        [SerializeField] RectTransform tagsRoot;
        [SerializeField] Text nameTagTemplate;
        [SerializeField] RectTransform holeMarker;
        [SerializeField] RectTransform holeArrow;
        [SerializeField] Image holeArrowImg;
        [SerializeField] Text holeLabel;

        [Header("Pause menu")]
        [SerializeField] GameObject menuBox;
        [SerializeField] Button resumeButton;
        [SerializeField] Button menuLeaveButton;

        [Header("Results")]
        [SerializeField] GameObject resultsBox;
        [SerializeField] Text winnerLabel;
        [SerializeField] RectTransform resultRows;
        [SerializeField] GameObject resultRowTemplate;
        [SerializeField] GameObject hostButtons;
        [SerializeField] GameObject clientButtons;
        [SerializeField] Button restartButton;
        [SerializeField] Button nextLevelButton;
        [SerializeField] Button toLobbyButton;
        [SerializeField] Button resultsLeaveButton;

        static readonly float[] ResultWidths = { 0.24f, 0.12f, 0.12f, 0.12f, 0.12f, 0.12f, 0.12f };
        static readonly string[] ResultColumns = { "col_player", "col_score", "col_delivered", "col_hits", "col_lost", "col_traps", "col_shoves" };

        readonly Dictionary<NetMouse, Text> tags = new Dictionary<NetMouse, Text>();
        float toastUntil;
        bool resultsShown;
        int lastScoresHash;

        void Awake() => Instance = this;

        void Start()
        {
            if (canvas == null) BuildLayout();
            Wire();
            SessionManager.Changed += OnSessionChanged;
        }

        void OnDestroy()
        {
            SessionManager.Changed -= OnSessionChanged;
            if (Instance == this) Instance = null;
            GameInput.Joystick = null;
        }

        static SessionManager S => SessionManager.Instance;
        static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        void Wire()
        {
            chatButton.onClick.AddListener(GameAudio.UiClick);
            chatButton.onClick.AddListener(ToggleChat);
            menuButton.onClick.AddListener(GameAudio.UiClick);
            menuButton.onClick.AddListener(() => menuBox.SetActive(!menuBox.activeSelf));
            resumeButton.onClick.AddListener(GameAudio.UiClick);
            resumeButton.onClick.AddListener(() => menuBox.SetActive(false));
            menuLeaveButton.onClick.AddListener(GameAudio.UiClick);
            menuLeaveButton.onClick.AddListener(() => ConnectionManager.Instance.Leave());
            restartButton.onClick.AddListener(GameAudio.UiClick);
            restartButton.onClick.AddListener(() => S?.RestartMatch());
            nextLevelButton.onClick.AddListener(GameAudio.UiClick);
            nextLevelButton.onClick.AddListener(() => S?.NextLevel());
            toLobbyButton.onClick.AddListener(GameAudio.UiClick);
            toLobbyButton.onClick.AddListener(() => S?.BackToLobby());
            resultsLeaveButton.onClick.AddListener(GameAudio.UiClick);
            resultsLeaveButton.onClick.AddListener(() => ConnectionManager.Instance.Leave());
            AddPress(dashButton, GameInput.PressDash);
            AddPress(trapButton, GameInput.PressTrap);
            if (jumpButton != null) AddPress(jumpButton, GameInput.PressJump);

            bool touch = GameInput.IsTouchDevice;
            joystickZone.SetActive(touch);
            GameInput.Joystick = joystick;
            hint.text = touch ? "" : L10n.T("hint_pc");

            chatBox.gameObject.SetActive(false);
            menuBox.SetActive(false);
            resultsBox.SetActive(false);
            holeMarker.gameObject.SetActive(false);
            nameTagTemplate.gameObject.SetActive(false);
            resultRowTemplate.SetActive(false);
            toast.text = "";
            bigText.text = "";
            carry.text = "";
        }

        static void AddPress(Button b, System.Action action)
        {
            var trig = b.GetComponent<EventTrigger>();
            if (trig == null) trig = b.gameObject.AddComponent<EventTrigger>();
            var e = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            e.callback.AddListener(_ => { if (b.interactable) { GameAudio.UiClick(); action(); } });
            trig.triggers.Add(e);
        }

        void ToggleChat()
        {
            var go = chatBox.gameObject;
            go.SetActive(!go.activeSelf);
            if (go.activeSelf) chatBox.Focus();
        }

        public void Toast(string text, bool good)
        {
            if (toast == null) return;
            toast.text = text;
            toast.color = good ? UIKit.Good : UIKit.Bad;
            toastUntil = Time.time + 2f;
        }

        void OnSessionChanged() => lastScoresHash = 0;

        void Update()
        {
            var mm = MatchManager.Instance;
            var me = NetMouse.Local;

#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.enterKey.wasPressedThisFrame && !GameInput.Blocked && !chatBox.gameObject.activeSelf) ToggleChat();
            if (kb != null && kb.escapeKey.wasPressedThisFrame) menuBox.SetActive(!menuBox.activeSelf);
#endif
            toast.enabled = Time.time < toastUntil;

            if (mm != null && mm.IsSpawned)
            {
                float left = mm.TimeLeft;
                if (mm.State.Value == MatchState.Countdown)
                {
                    bigText.text = Mathf.CeilToInt(left).ToString();
                    timer.text = Clock(mm.Info.MatchSeconds);
                }
                else
                {
                    float sincePlay = (float)(mm.Now - mm.StartTime.Value);
                    bool frozen = me != null && me.IsStunned && mm.IsPlaying;
                    bigText.text = frozen ? L10n.F("frozen", me.FreezeLeft) : mm.State.Value == MatchState.Playing && sincePlay < 1f ? L10n.T("go") : "";
                    bigText.color = frozen ? new Color(0.6f, 0.85f, 1f) : UIKit.Accent;
                    bigText.fontSize = frozen ? 90 : 150;
                    timer.text = Clock(left);
                    timer.color = left < 15f && mm.IsPlaying ? UIKit.Bad : UIKit.TextCol;
                }
                if (mm.State.Value == MatchState.Ended && !resultsShown) ShowResults();
                if (mm.State.Value != MatchState.Ended && resultsShown) HideResults();
            }

            UpdateScores();

            if (me != null)
            {
                int n = me.CarriedCount.Value;
                carry.text = n > 0 ? (n >= GameConfig.MaxCarry ? L10n.T("full_paws") : L10n.F("carry", n, me.CarriedValue.Value)) : "";
                dashFill.fillAmount = me.DashCooldown01;
                trapFill.fillAmount = me.TrapCooldown01;
            }

            UpdateNameTags();
            UpdateHoleMarker(me, mm);
        }

        void UpdateScores()
        {
            var s = S;
            if (s == null) return;
            int hash = 17;
            for (int i = 0; i < s.Players.Count; i++) hash = hash * 31 + s.Players[i].Score + (int)s.Players[i].ClientId * 7;
            if (hash == lastScoresHash) return;
            lastScoresHash = hash;
            var sb = new System.Text.StringBuilder();
            foreach (var p in Sorted(s))
                sb.Append("<color=#").Append(UIKit.Hex(GameConfig.SlotColor(p.Slot))).Append(">■</color> ")
                  .Append(p.Name.ToString()).Append("  <b>").Append(p.Score).Append("</b>\n");
            scores.text = sb.ToString();
        }

        static List<PlayerInfo> Sorted(SessionManager s)
        {
            var list = new List<PlayerInfo>();
            for (int i = 0; i < s.Players.Count; i++) list.Add(s.Players[i]);
            return list.OrderByDescending(p => p.Score).ThenBy(p => p.Slot).ToList();
        }

        void UpdateHoleMarker(NetMouse me, MatchManager mm)
        {
            var cam = Camera.main;
            var hole = me != null && mm != null && mm.IsSpawned && mm.Map != null && mm.State.Value != MatchState.Ended ? mm.Map.GetHole(me.Slot.Value) : null;
            if (cam == null || hole == null) { holeMarker.gameObject.SetActive(false); return; }

            Vector3 target = hole.transform.position + hole.transform.forward * 0.3f;
            Vector3 flat = target - me.transform.position;
            flat.y = 0f;
            float dist = flat.magnitude;
            bool carrying = me.CarriedCount.Value > 0;
            if (dist < 1.1f && !carrying) { holeMarker.gameObject.SetActive(false); return; }
            holeMarker.gameObject.SetActive(true);

            Color col = GameConfig.SlotColor(me.Slot.Value);
            float pulse = carrying ? 1f + 0.18f * Mathf.Sin(Time.time * 9f) : 1f;
            holeArrowImg.color = col;
            holeLabel.color = col;

            float scale = canvas.scaleFactor;
            Vector2 screen = new Vector2(Screen.width, Screen.height) / scale;
            Vector3 sp = cam.WorldToScreenPoint(target + Vector3.up * 0.25f);
            Vector2 p = new Vector2(sp.x, sp.y) / scale;
            const float margin = 90f;
            bool onScreen = sp.z > 0f && p.x > 60f && p.x < screen.x - 60f && p.y > 60f && p.y < screen.y - 60f;

            if (onScreen)
            {
                float bob = Mathf.Abs(Mathf.Sin(Time.time * 4f)) * 20f;
                bool above = p.y + 170f < screen.y - 250f;
                holeMarker.anchoredPosition = p + new Vector2(0, above ? 70f + bob : -70f - bob);
                holeArrow.localRotation = Quaternion.Euler(0, 0, above ? 180f : 0f);
                holeArrow.anchoredPosition = Vector2.zero;
                holeArrow.localScale = Vector3.one * 0.9f * pulse;
                holeLabel.rectTransform.anchoredPosition = new Vector2(0, above ? 72f : -72f);
                holeLabel.text = L10n.T("your_hole");
                return;
            }

            Vector2 c = screen * 0.5f;
            Vector2 d = p - c;
            if (sp.z < 0f) d = -d;
            if (d.sqrMagnitude < 1f) d = Vector2.down;
            float sx = (c.x - margin) / Mathf.Max(0.001f, Mathf.Abs(d.x));
            float sy = (c.y - margin) / Mathf.Max(0.001f, Mathf.Abs(d.y));
            Vector2 edge = c + d * Mathf.Min(sx, sy);
            edge.y = Mathf.Min(edge.y, screen.y - 290f);
            holeMarker.anchoredPosition = edge;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f;
            holeArrow.localRotation = Quaternion.Euler(0, 0, ang);
            holeArrow.anchoredPosition = Vector2.zero;
            holeArrow.localScale = Vector3.one * pulse;
            Vector2 dn = d.normalized;
            Vector2 inward = -dn * (80f + Mathf.Abs(dn.x) * 140f);
            holeLabel.rectTransform.anchoredPosition = inward;
            holeLabel.text = L10n.F("hole_dist", Mathf.RoundToInt(dist));
        }

        void UpdateNameTags()
        {
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var m in NetMouse.All)
            {
                if (!tags.TryGetValue(m, out var t) || t == null)
                {
                    t = Instantiate(nameTagTemplate, tagsRoot);
                    t.gameObject.SetActive(true);
                    tags[m] = t;
                }
                Vector3 sp = cam.WorldToScreenPoint(m.transform.position + Vector3.up * 0.55f);
                bool visible = sp.z > 0f;
                t.enabled = visible;
                if (!visible) continue;
                float scale = canvas.scaleFactor;
                t.rectTransform.anchoredPosition = new Vector2(sp.x / scale, sp.y / scale);
                string extra = m.CarriedCount.Value > 0 ? "  (" + m.CarriedCount.Value + ")" : "";
                t.text = m.PlayerName + extra;
                t.color = GameConfig.SlotColor(m.Slot.Value);
            }
            var dead = tags.Keys.Where(k => k == null || !NetMouse.All.Contains(k)).ToList();
            foreach (var d in dead) { if (tags[d] != null) Destroy(tags[d].gameObject); tags.Remove(d); }
        }

        static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        void ShowResults()
        {
            resultsShown = true;
            GameAudio.Play(GameAudio.MatchEnd);
            menuBox.SetActive(false);
            var s = S;
            var sorted = s != null ? Sorted(s) : new List<PlayerInfo>();
            winnerLabel.text = sorted.Count == 0 ? "" :
                (sorted.Count > 1 && sorted[0].Score == sorted[1].Score ? L10n.T("draw") : L10n.F("winner", sorted[0].Name.ToString()));

            UIKit.Clear(resultRows);
            for (int i = 0; i < sorted.Count; i++)
            {
                var p = sorted[i];
                var vals = new[] { (i + 1) + ". " + p.Name, p.Score.ToString(), p.Delivered.ToString(), p.CatHits.ToString(), p.Lost.ToString(), p.TrapsHit.ToString(), p.Shoves.ToString() };
                var row = Instantiate(resultRowTemplate, resultRows);
                row.SetActive(true);
                var cells = row.GetComponentsInChildren<Text>(true);
                for (int c = 0; c < cells.Length && c < vals.Length; c++)
                {
                    cells[c].text = vals[c];
                    cells[c].color = GameConfig.SlotColor(p.Slot);
                }
            }

            hostButtons.SetActive(IsHost);
            clientButtons.SetActive(!IsHost);
            nextLevelButton.interactable = s != null && s.HasNextLevel;
            resultsBox.SetActive(true);
        }

        void HideResults()
        {
            resultsShown = false;
            resultsBox.SetActive(false);
        }

        public void BuildLayout()
        {
            canvas = UIKit.SetupCanvas(gameObject, 10);
            var root = transform;

            tagsRoot = UIKit.Rect("NameTags", root).Anchor(0, 0, 1, 1);
            nameTagTemplate = UIKit.Label(tagsRoot, "Player", 28, TextAnchor.MiddleCenter, GameConfig.SlotColor(1), FontStyle.Bold);
            nameTagTemplate.name = "NameTagTemplate";
            nameTagTemplate.rectTransform.sizeDelta = new Vector2(320, 44);
            nameTagTemplate.rectTransform.anchorMin = nameTagTemplate.rectTransform.anchorMax = Vector2.zero;
            nameTagTemplate.rectTransform.anchoredPosition = new Vector2(960, 600);
            var nto = nameTagTemplate.gameObject.AddComponent<Outline>(); nto.effectColor = new Color(0, 0, 0, 0.8f); nto.effectDistance = new Vector2(2, -2);
            nameTagTemplate.gameObject.SetActive(false);
            BuildHoleMarker(root);

            var tb = UIKit.PanelBox(root, "TimerBox", UIKit.Bg);
            ((RectTransform)tb.transform).Place(new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(300, 100));
            timer = UIKit.Label(tb.transform, "2:30", 60, TextAnchor.MiddleCenter, UIKit.TextCol, FontStyle.Bold);
            timer.name = "Timer";
            timer.rectTransform.Anchor(0, 0, 1, 1);

            var sb = UIKit.PanelBox(root, "Scores", UIKit.Bg);
            ((RectTransform)sb.transform).Place(new Vector2(0, 1), new Vector2(20, -20), new Vector2(430, 230));
            scores = UIKit.Label(sb.transform, "■ Player  0", 34);
            scores.name = "ScoreList";
            scores.supportRichText = true;
            scores.alignment = TextAnchor.UpperLeft;
            scores.rectTransform.Anchor(0, 0, 1, 1, new Vector2(22, 14), new Vector2(-18, -14));

            chatButton = UIKit.Btn(root, L10n.T("chat"), null, null, 30);
            chatButton.name = "ChatButton";
            ((RectTransform)chatButton.transform).Place(new Vector2(1, 1), new Vector2(-200, -20), new Vector2(180, 90));
            menuButton = UIKit.Btn(root, "II", null, null, 40);
            menuButton.name = "PauseButton";
            ((RectTransform)menuButton.transform).Place(new Vector2(1, 1), new Vector2(-20, -20), new Vector2(160, 90));

            chatBox = ChatPanel.CreateLayout(root);
            ((RectTransform)chatBox.transform).Place(new Vector2(1, 1), new Vector2(-20, -125), new Vector2(720, 520));
            chatBox.gameObject.SetActive(false);

            carry = UIKit.Label(root, "", 36, TextAnchor.MiddleRight, UIKit.Accent, FontStyle.Bold);
            carry.name = "CarryLabel";
            carry.rectTransform.Place(new Vector2(1, 0), new Vector2(-40, 520), new Vector2(700, 60));

            var zone = UIKit.Img(root, "JoystickZone", new Color(1, 1, 1, 0), false);
            zone.rectTransform.Anchor(0, 0, 0.45f, 0.75f);
            var jbg = UIKit.Img(zone.transform, "Background", new Color(1, 1, 1, 0.18f), true, false);
            jbg.rectTransform.anchorMin = jbg.rectTransform.anchorMax = Vector2.zero;
            jbg.rectTransform.sizeDelta = new Vector2(300, 300);
            jbg.rectTransform.anchoredPosition = new Vector2(280, 260);
            jbg.type = Image.Type.Simple;
            var handle = UIKit.Img(jbg.transform, "Handle", new Color(1, 1, 1, 0.75f), true, false);
            handle.type = Image.Type.Simple;
            handle.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130, 130));
            handle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            joystick = zone.gameObject.AddComponent<VirtualJoystick>();
            joystick.Setup(jbg.rectTransform, handle.rectTransform, 125f);
            joystickZone = zone.gameObject;

            jumpButton = RoundButton(root, "JumpButton", L10n.T("jump"), new Vector2(-60, 60), 260, new Color(0.45f, 0.80f, 0.45f), out _);
            dashButton = RoundButton(root, "DashButton", L10n.T("dash"), new Vector2(-350, 40), 210, new Color(0.40f, 0.65f, 0.95f), out dashFill);
            trapButton = RoundButton(root, "TrapButton", L10n.T("trap"), new Vector2(-100, 335), 170, new Color(0.80f, 0.45f, 0.35f), out trapFill);

            hint = UIKit.Label(root, L10n.T("hint_pc"), 26, TextAnchor.LowerCenter, UIKit.DimText);
            hint.name = "KeyboardHint";
            hint.rectTransform.Anchor(0.2f, 0, 0.8f, 0, new Vector2(0, 10), new Vector2(0, 60));

            bigText = UIKit.Label(root, "", 150, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            bigText.name = "BigText";
            bigText.rectTransform.Anchor(0, 0.4f, 1, 0.75f);
            var sh = bigText.gameObject.AddComponent<Outline>(); sh.effectColor = new Color(0, 0, 0, 0.6f); sh.effectDistance = new Vector2(4, -4);
            toast = UIKit.Label(root, "", 52, TextAnchor.MiddleCenter, UIKit.TextCol, FontStyle.Bold);
            toast.name = "Toast";
            toast.rectTransform.Anchor(0.15f, 0.62f, 0.85f, 0.72f);
            var ts = toast.gameObject.AddComponent<Outline>(); ts.effectColor = new Color(0, 0, 0, 0.7f); ts.effectDistance = new Vector2(3, -3);

            BuildMenu(root);
            BuildResults(root);
        }

        static Button RoundButton(Transform root, string name, string label, Vector2 pos, float size, Color c, out Image fill)
        {
            var b = UIKit.Btn(root, label, null, c, (int)(size * 0.16f));
            b.name = name;
            var rt = (RectTransform)b.transform;
            rt.Place(new Vector2(1, 0), pos, new Vector2(size, size));
            ((Image)b.targetGraphic).type = Image.Type.Simple;
            fill = UIKit.Img(b.transform, "Cooldown", new Color(0, 0, 0, 0.55f), false, false);
            fill.sprite = UIKit.Round;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = (int)Image.Origin360.Top;
            fill.fillClockwise = false;
            fill.fillAmount = 0f;
            fill.rectTransform.Anchor(0, 0, 1, 1);
            b.ButtonText().transform.SetAsLastSibling();
            return b;
        }

        void BuildHoleMarker(Transform root)
        {
            holeMarker = UIKit.Rect("HoleMarker", root);
            holeMarker.anchorMin = holeMarker.anchorMax = Vector2.zero;
            holeMarker.sizeDelta = new Vector2(10, 10);
            holeMarker.anchoredPosition = new Vector2(400, 500);
            holeArrow = UIKit.Rect("Arrow", holeMarker);
            holeArrow.sizeDelta = new Vector2(96, 96);
            var shadow = UIKit.Rect("Shadow", holeArrow);
            shadow.Anchor(0, 0, 1, 1, new Vector2(-7, -10), new Vector2(7, 4));
            var shadowImg = shadow.gameObject.AddComponent<Image>();
            shadowImg.sprite = UIKit.Arrow;
            shadowImg.color = new Color(0, 0, 0, 0.55f);
            shadowImg.raycastTarget = false;
            var fill = UIKit.Rect("Fill", holeArrow).Anchor(0, 0, 1, 1);
            holeArrowImg = fill.gameObject.AddComponent<Image>();
            holeArrowImg.sprite = UIKit.Arrow;
            holeArrowImg.color = GameConfig.SlotColor(1);
            holeArrowImg.raycastTarget = false;
            holeLabel = UIKit.Label(holeMarker, L10n.T("your_hole"), 30, TextAnchor.MiddleCenter, GameConfig.SlotColor(1), FontStyle.Bold);
            holeLabel.name = "Label";
            holeLabel.rectTransform.sizeDelta = new Vector2(360, 44);
            holeLabel.rectTransform.anchoredPosition = new Vector2(0, -72);
            var o = holeLabel.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, 0.85f); o.effectDistance = new Vector2(2, -2);
            holeMarker.gameObject.SetActive(false);
        }

        void BuildMenu(Transform root)
        {
            var box = UIKit.Img(root, "PauseMenu", new Color(0, 0, 0, 0.6f), false);
            box.rectTransform.Anchor(0, 0, 1, 1);
            var panel = UIKit.PanelBox(box.transform, "Panel");
            ((RectTransform)panel.transform).Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 420));
            var t = UIKit.Label(panel.transform, L10n.T("menu"), 50, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            t.name = "Title";
            t.rectTransform.Anchor(0, 1, 1, 1, new Vector2(0, -110), new Vector2(0, -20));
            resumeButton = UIKit.Btn(panel.transform, L10n.T("resume"), null, UIKit.Good, 40);
            resumeButton.name = "ResumeButton";
            ((RectTransform)resumeButton.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(460, 100));
            menuLeaveButton = UIKit.Btn(panel.transform, L10n.T("leave"), null, UIKit.Bad, 40);
            menuLeaveButton.name = "LeaveButton";
            ((RectTransform)menuLeaveButton.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0, -120), new Vector2(460, 100));
            menuBox = box.gameObject;
            menuBox.SetActive(false);
        }

        void BuildResults(Transform root)
        {
            var dim = UIKit.Img(root, "Results", new Color(0, 0, 0, 0.7f), false);
            dim.rectTransform.Anchor(0, 0, 1, 1);
            resultsBox = dim.gameObject;
            var panel = UIKit.PanelBox(dim.transform, "Panel");
            ((RectTransform)panel.transform).Anchor(0.08f, 0.08f, 0.92f, 0.92f);

            var title = UIKit.Label(panel.transform, L10n.T("results"), 64, TextAnchor.MiddleCenter, UIKit.Accent, FontStyle.Bold);
            title.name = "Title";
            title.rectTransform.Anchor(0, 1, 1, 1, new Vector2(0, -110), new Vector2(0, -20));
            winnerLabel = UIKit.Label(panel.transform, L10n.F("winner", "Player"), 46, TextAnchor.MiddleCenter, UIKit.TextCol, FontStyle.Bold);
            winnerLabel.name = "Winner";
            winnerLabel.rectTransform.Anchor(0, 1, 1, 1, new Vector2(0, -180), new Vector2(0, -110));

            var header = ResultRow(panel.transform, "Header", 30, UIKit.DimText, FontStyle.Normal);
            header.Anchor(0, 1, 1, 1, new Vector2(0, -264), new Vector2(0, -200));
            var hc = header.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < hc.Length; i++) hc[i].text = L10n.T(ResultColumns[i]);

            resultRows = UIKit.Rect("Rows", panel.transform).Anchor(0, 1, 1, 1, new Vector2(0, -600), new Vector2(0, -270));
            var vl = resultRows.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 6; vl.childControlHeight = true; vl.childControlWidth = true;
            vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;
            vl.childAlignment = TextAnchor.UpperCenter;
            var tmpl = ResultRow(panel.transform, "ResultRowTemplate", 38, GameConfig.SlotColor(1), FontStyle.Normal);
            tmpl.gameObject.AddComponent<LayoutElement>().preferredHeight = 64;
            tmpl.Anchor(0, 1, 1, 1, new Vector2(0, -334), new Vector2(0, -270));
            var tc = tmpl.GetComponentsInChildren<Text>(true);
            string[] sample = { "1. Player", "0", "0", "0", "0", "0", "0" };
            for (int i = 0; i < tc.Length; i++) tc[i].text = sample[i];
            resultRowTemplate = tmpl.gameObject;
            resultRowTemplate.SetActive(false);

            var bar = UIKit.Rect("Buttons", panel.transform).Anchor(0, 0, 1, 0, new Vector2(40, 30), new Vector2(-40, 150));
            hostButtons = UIKit.Rect("HostButtons", bar).Anchor(0, 0, 1, 1).gameObject;
            restartButton = UIKit.Btn(hostButtons.transform, L10n.T("restart"), null, UIKit.Good, 38);
            restartButton.name = "RestartButton";
            ((RectTransform)restartButton.transform).Anchor(0f, 0, 0.32f, 1);
            nextLevelButton = UIKit.Btn(hostButtons.transform, L10n.T("next_level"), null, UIKit.Accent, 38);
            nextLevelButton.name = "NextLevelButton";
            nextLevelButton.ButtonText().color = new Color(0.2f, 0.12f, 0.05f);
            ((RectTransform)nextLevelButton.transform).Anchor(0.34f, 0, 0.66f, 1);
            toLobbyButton = UIKit.Btn(hostButtons.transform, L10n.T("to_lobby"), null, null, 38);
            toLobbyButton.name = "BackToLobbyButton";
            ((RectTransform)toLobbyButton.transform).Anchor(0.68f, 0, 1f, 1);

            clientButtons = UIKit.Rect("ClientButtons", bar).Anchor(0, 0, 1, 1).gameObject;
            var wait = UIKit.Label(clientButtons.transform, L10n.T("wait_host_choice"), 36, TextAnchor.MiddleLeft, UIKit.DimText);
            wait.name = "WaitLabel";
            wait.rectTransform.Anchor(0, 0, 0.65f, 1);
            resultsLeaveButton = UIKit.Btn(clientButtons.transform, L10n.T("leave"), null, UIKit.Bad, 38);
            resultsLeaveButton.name = "LeaveButton";
            ((RectTransform)resultsLeaveButton.transform).Anchor(0.68f, 0, 1f, 1);
            clientButtons.SetActive(false);
            resultsBox.SetActive(false);
        }

        static RectTransform ResultRow(Transform parent, string name, int size, Color c, FontStyle style)
        {
            var row = UIKit.Rect(name, parent);
            float x = 0.04f;
            for (int i = 0; i < ResultWidths.Length; i++)
            {
                var t = UIKit.Label(row, "", size, i == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, c, i == 0 ? FontStyle.Bold : style);
                t.name = ResultColumns[i];
                t.rectTransform.anchorMin = new Vector2(x, 0);
                t.rectTransform.anchorMax = new Vector2(x + ResultWidths[i] * 0.92f, 1);
                t.rectTransform.offsetMin = Vector2.zero;
                t.rectTransform.offsetMax = Vector2.zero;
                x += ResultWidths[i] * 0.92f;
            }
            return row;
        }
    }
}
