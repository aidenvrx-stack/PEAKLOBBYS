using System;
using System.Linq;
using BepInEx.Configuration;
using Steamworks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenLobbies
{
    class DragPanel : MonoBehaviour, IDragHandler
    {
        public RectTransform Target;
        public Canvas Canvas;
        public void OnDrag(PointerEventData e) => Target.anchoredPosition += e.delta / Canvas.scaleFactor;
    }

    public partial class Plugin
    {
        static readonly string[] AccentNames = { "Orange", "Green", "Blue", "Pink" };
        static readonly Color[] Accents = {
            new Color(.91f, .50f, .18f), new Color(.30f, .66f, .36f),
            new Color(.22f, .52f, .85f), new Color(.84f, .34f, .58f) };

        ConfigEntry<float> _scale, _opacity;
        ConfigEntry<int> _accent, _rows;
        ConfigEntry<string> _fontName;

        Canvas _canvas;
        RectTransform _panel, _body, _results;
        TextMeshProUGUI _statusLabel;
        TMP_FontAsset _font;
        Vector2 _position;
        bool _dirty, _listDirty, _restyle, _wasInGame;

        void BindStyle()
        {
            _scale = Config.Bind("Style", "Scale", 1f, "Window size, 0.7 to 1.5");
            _opacity = Config.Bind("Style", "Opacity", .95f, "Background, 0.5 to 1");
            _accent = Config.Bind("Style", "Accent", 0, "0 orange, 1 green, 2 blue, 3 pink");
            _rows = Config.Bind("Style", "LobbiesPerPage", 5, "3 to 8");
            _fontName = Config.Bind("Style", "Font", "Daruma", "Part of the font's name");
        }

        // PEAK's font is already loaded by the game, so borrow it
        TMP_FontAsset FindFont()
        {
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            var named = fonts.FirstOrDefault(f => f.name.IndexOf(_fontName.Value, StringComparison.OrdinalIgnoreCase) >= 0);
            if (named) return named;
            var common = Resources.FindObjectsOfTypeAll<TextMeshProUGUI>()
                .Where(t => t.font).GroupBy(t => t.font).OrderByDescending(g => g.Count()).FirstOrDefault();
            return common != null ? common.Key : TMP_Settings.defaultFontAsset;
        }

        void UpdateUi()
        {
            if (_restyle && _canvas) { Destroy(_canvas.gameObject); _canvas = null; }
            _restyle = false;
            if (!_canvas) { Build(); _dirty = true; }
            _canvas.gameObject.SetActive(true);
            if (InGame != _wasInGame) { _wasInGame = InGame; _dirty = true; }
            if (_dirty) { _dirty = _listDirty = false; FillBody(); }
            else if (_listDirty) { _listDirty = false; if (_tab <= 1) FillResults(); }
            _statusLabel.text = _status;
        }

        static RectTransform Node(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stack(RectTransform rt, bool horizontal, int padding = 0)
        {
            var g = horizontal ? rt.gameObject.AddComponent<HorizontalLayoutGroup>()
                               : (HorizontalOrVerticalLayoutGroup)rt.gameObject.AddComponent<VerticalLayoutGroup>();
            g.spacing = 8;
            g.padding = new RectOffset(padding, padding, padding, padding);
            g.childControlWidth = g.childControlHeight = true;
            g.childForceExpandWidth = !horizontal;
            g.childForceExpandHeight = false;
        }

        static void Size(Component c, float height, float width = -1, float flex = 1)
        {
            var le = c.gameObject.AddComponent<LayoutElement>();
            if (height >= 0) le.preferredHeight = height;
            le.preferredWidth = width;
            le.flexibleWidth = width < 0 ? flex : 0;
        }

        void Build()
        {
            _font = FindFont();
            if (!EventSystem.current) new GameObject("OpenLobbiesEvents", typeof(EventSystem), typeof(StandaloneInputModule));

            var root = new GameObject("OpenLobbiesUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(root);
            _canvas = root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 30000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;

            _panel = Node("Panel", root.transform);
            _panel.sizeDelta = new Vector2(820, 0);
            _panel.anchoredPosition = _position;
            _panel.localScale = Vector3.one * Mathf.Clamp(_scale.Value, .7f, 1.5f);
            _panel.gameObject.AddComponent<Image>().color = new Color(.11f, .09f, .08f, Mathf.Clamp(_opacity.Value, .5f, 1f));
            Stack(_panel, false, 16);
            _panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var title = Label(_panel, "PEAK LOBBYS V2", 34, 46);
            title.color = Accents[Mathf.Abs(_accent.Value) % Accents.Length];
            title.raycastTarget = true;
            var drag = title.gameObject.AddComponent<DragPanel>();
            drag.Target = _panel;
            drag.Canvas = _canvas;

            _body = Node("Body", _panel);
            Stack(_body, false);
            _statusLabel = Label(_panel, "", 18, 26);
            Label(_panel, "v" + Version, 14, 18).color = new Color(1, 1, 1, .5f); // bottom left
        }

        TextMeshProUGUI Label(Transform parent, string text, float size = 20, float height = 28)
        {
            var t = Node("Label", parent).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = _font;
            t.fontSize = size;
            t.richText = false; // lobby names come from strangers
            t.text = text;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            Size(t, height);
            return t;
        }

        void Btn(Transform parent, string text, Action action, bool active = false, float width = -1, bool enabled = true)
        {
            var rt = Node("Button", parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = active ? Accents[Mathf.Abs(_accent.Value) % Accents.Length] : new Color(.27f, .23f, .20f);
            var b = rt.gameObject.AddComponent<Button>();
            b.interactable = enabled;
            b.onClick.AddListener(() => { action(); _dirty = true; });
            Size(rt, 38, width);
            var t = Node("Text", rt).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = _font;
            t.fontSize = 19;
            t.richText = false;
            t.text = text;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.rectTransform.anchorMin = Vector2.zero;
            t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.sizeDelta = Vector2.zero;
        }

        RectTransform Row(Transform parent)
        {
            var row = Node("Row", parent);
            Stack(row, true);
            return row;
        }

        void Field(Transform parent, string hint, string value, int limit, Action<string> changed)
        {
            var rt = Node("Field", parent);
            rt.gameObject.SetActive(false); // TMP_InputField needs its parts set before it wakes up
            rt.gameObject.AddComponent<Image>().color = new Color(.2f, .17f, .15f);
            Size(rt, 38);
            var area = Node("Area", rt);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.sizeDelta = new Vector2(-16, 0);
            area.gameObject.AddComponent<RectMask2D>();

            TextMeshProUGUI Part(string text, float alpha)
            {
                var t = Label(area, text);
                t.color = new Color(1, 1, 1, alpha);
                t.overflowMode = TextOverflowModes.Overflow;
                t.rectTransform.anchorMin = Vector2.zero;
                t.rectTransform.anchorMax = Vector2.one;
                t.rectTransform.sizeDelta = Vector2.zero;
                return t;
            }

            var input = rt.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = area;
            input.placeholder = Part(hint, .4f);
            input.textComponent = Part("", 1f);
            input.fontAsset = _font;
            input.characterLimit = limit;
            input.richText = false;
            input.text = value;
            input.onValueChanged.AddListener(v => changed(v));
            rt.gameObject.SetActive(true);
        }

        static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                t.GetChild(i).gameObject.SetActive(false);
                Destroy(t.GetChild(i).gameObject);
            }
        }

        void FillBody()
        {
            Clear(_body);
            var tabs = Row(_body);
            var names = new System.Collections.Generic.List<string> { "Vanilla", "Modded", "My Lobby", "Friends", "Style", "How To" };
            for (int i = 0; i < names.Count; i++)
            {
                int n = i;
                Btn(tabs, names[i], () => _tab = n, _tab == n);
            }
            if (_tab <= 1) Browse();
            else if (_tab == 2) MyLobby();
            else if (_tab == 3) Social();
            else if (_tab == 4) Style();
            else HowTo();
        }

        void Browse()
        {
            var row = Row(_body);
            Field(row, "Name or host", _search, 32, v => { _search = v; _page = 0; _listDirty = true; });
            Field(row, "Modpack ID", _packSearch, 64, v => { _packSearch = v; _page = 0; _listDirty = true; });
            Btn(row, Langs[_filterLang], () => { _filterLang = (_filterLang + 1) % Langs.Length; _page = 0; }, false, 130);
            _results = Node("Results", _body);
            Stack(_results, false);
            FillResults();
            var actions = Row(_body);
            Btn(actions, "Refresh", Refresh);
            Btn(actions, "Join from clipboard", JoinClipboard, false, -1, !InGame);
            if (InGame) Label(_body, "Joining works from the main menu only.");
        }

        void FillResults()
        {
            Clear(_results);
            var shown = _list.FindAll(e =>
                (e.Req.Length > 0 || e.Unl) == (_tab == 1) &&
                (Has(e.Name, _search) || Has(e.Host, _search)) && Has(e.Pack, _packSearch) &&
                (_filterLang == 0 || e.Lang == Langs[_filterLang]));
            int per = Mathf.Clamp(_rows.Value, 3, 8);
            int pages = Mathf.Max(1, (shown.Count + per - 1) / per);
            _page = Mathf.Clamp(_page, 0, pages - 1);

            foreach (var e in shown.Skip(_page * per).Take(per))
            {
                var row = Row(_results);
                string missing = Missing(e.Req);
                string info = $"{e.Name}\n{e.Host}  |  {e.Lang}  |  {e.Players}/{e.Max}" + (e.Unl ? "  |  PEAK Unlimited" : "");
                if (e.Req.Length > 0) info += "\nNeeds: " + e.Req + (missing.Length > 0 ? "  (missing: " + missing + ")" : "  (you have them)");
                Label(row, info, 18, e.Req.Length > 0 ? 70 : 48);
                Btn(row, "Modpack", () => { GUIUtility.systemCopyBuffer = e.Pack; _status = "Modpack ID copied."; }, false, 120, e.Pack.Length > 0);
                Btn(row, "Join", () => Join(e.Id), true, 100, !InGame && e.Players < e.Max && missing.Length == 0);
            }
            if (shown.Count == 0) Label(_results, "No lobbies to show.");

            var nav = Row(_results);
            Btn(nav, "<", () => _page--, false, 60, _page > 0);
            Label(nav, $"Page {_page + 1}/{pages}", 18, 38);
            Btn(nav, ">", () => _page++, false, 60, _page < pages - 1);
        }

        void MyLobby()
        {
            if (!IsHost) { Label(_body, "Host a game to use these settings."); return; }
            Field(_body, "Lobby name", _name.Value, 32, v => _name.Value = v);
            Field(_body, "Modpack ID", _pack.Value, 64, v => _pack.Value = v);
            int l = Mathf.Clamp(_lang.Value, 1, Langs.Length - 1);
            Btn(_body, "Language: " + Langs[l], () => _lang.Value = l % (Langs.Length - 1) + 1);
            var vis = Row(_body);
            for (int i = 0; i < Visibility.Length; i++)
            {
                int n = i;
                Btn(vis, Visibility[i], () => _vis = n, _vis == n);
            }
            Field(_body, "Required mods, comma separated", _required.Value, 200, v => _required.Value = v);
            Label(_body, "PEAK Unlimited: " + (Unlimited ? "detected" : "not installed"));
            Btn(_body, "Create / Apply", Apply, true);
            Btn(_body, _locked ? "Lobby is hard-locked" : "Hard-lock lobby", HardLock);
            Btn(_body, "Copy lobby link", () =>
            {
                if (!InLobby) { _status = "You're not in a lobby."; return; }
                GUIUtility.systemCopyBuffer = $"steam://joinlobby/{AppId}/{_current.m_SteamID}/{SteamUser.GetSteamID().m_SteamID}";
                _status = "Link copied.";
            });
            Btn(_body, "Post on LFG Tool (copy link + open Discord)", () =>
            {
                if (!InLobby) { _status = "You're not in a lobby."; return; }
                GUIUtility.systemCopyBuffer = $"steam://joinlobby/{AppId}/{_current.m_SteamID}/{SteamUser.GetSteamID().m_SteamID}";
                Application.OpenURL("https://discord.gg/peakgame");
                _status = "Link copied. Paste it into your LFG post.";
            });
        }

        void Social()
        {
            Label(_body, "Copy Discord messages with join links and they appear here.");
            Btn(_body, "Open PEAK Discord", () => Application.OpenURL("https://discord.gg/peakgame"));
            foreach (var id in _lfg)
                Btn(_body, "Join lobby " + id, () => Join(new CSteamID(id)), false, -1, !InGame);

            Label(_body, "Steam friends in a PEAK lobby");
            int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate), shown = 0;
            for (int i = 0; i < count && shown < 5; i++)
            {
                var friend = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                if (!SteamFriends.GetFriendGamePlayed(friend, out FriendGameInfo_t game)) continue;
                if (game.m_gameID.AppID().m_AppId.ToString() != AppId || !game.m_steamIDLobby.IsValid()) continue;
                shown++;
                var lobby = game.m_steamIDLobby;
                Btn(_body, "Join " + SteamFriends.GetFriendPersonaName(friend), () => Join(lobby), false, -1, !InGame);
            }
            if (shown == 0) Label(_body, "None right now.");
            Btn(_body, "Refresh friends", () => { });
        }

        void HowTo()
        {
            Label(_body, "TO JOIN (main menu only)\n1. Press " + _key.Value + " and open Vanilla or Modded.\n2. Press Refresh, then Join.\nModded lobbies need the listed mods.", 20, 120);
            Label(_body, "TO HOST\n1. Start a game as host.\n2. Press " + _key.Value + " and open My Lobby.\n3. Choose your settings, then press Create / Apply.", 20, 120);
            Label(_body, "Chat: press / in a lobby, type, then Enter.", 18, 28);
            Label(_body, "Everyone needs this mod to see the lobby list.", 18, 28);
        }

        void Style()
        {
            void Change(Action a) { a(); _position = _panel.anchoredPosition; _restyle = true; }
            void Stepper(string name, string value, Action down, Action up)
            {
                var row = Row(_body);
                Label(row, name + ": " + value, 20, 38);
                Btn(row, "-", () => Change(down), false, 60);
                Btn(row, "+", () => Change(up), false, 60);
            }
            Stepper("Size", $"{_scale.Value:0.0}",
                () => _scale.Value = Mathf.Max(.7f, _scale.Value - .1f),
                () => _scale.Value = Mathf.Min(1.5f, _scale.Value + .1f));
            Stepper("Opacity", $"{_opacity.Value:0.00}",
                () => _opacity.Value = Mathf.Max(.5f, _opacity.Value - .05f),
                () => _opacity.Value = Mathf.Min(1f, _opacity.Value + .05f));
            Stepper("Lobbies per page", _rows.Value.ToString(),
                () => _rows.Value = Mathf.Max(3, _rows.Value - 1),
                () => _rows.Value = Mathf.Min(8, _rows.Value + 1));
            Btn(_body, "Chat text to speech: " + (_tts.Value ? "On" : "Off"), () => _tts.Value = !_tts.Value);
            Btn(_body, "Color: " + AccentNames[Mathf.Abs(_accent.Value) % Accents.Length],
                () => Change(() => _accent.Value = (Mathf.Abs(_accent.Value) + 1) % Accents.Length), true);
        }
    }
}
