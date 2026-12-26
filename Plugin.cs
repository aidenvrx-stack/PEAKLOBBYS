using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using Steamworks;
using UnityEngine;

namespace OpenLobbies
{
    [BepInPlugin("com.user.peaklobbysv2", "PEAK LOBBYS V2", Plugin.Version)]
    public partial class Plugin : BaseUnityPlugin
    {
        public const string Version = "2.1.2";
        const string AppId = "3527290";
        const string KTag = "olb_v", KName = "olb_name", KHost = "olb_host",
                     KLang = "olb_lang", KPack = "olb_pack";
        static readonly string[] Langs = { "Any", "English", "Español", "Français", "Deutsch",
            "Português", "Русский", "日本語", "한국어", "中文" };
        static readonly string[] Visibility = { "Public", "Friends", "Invite only" };

        class Entry { public CSteamID Id; public string Name, Host, Lang, Pack, Req; public bool Unl; public int Players, Max; }

        ConfigEntry<KeyCode> _key;
        ConfigEntry<string> _name, _pack;
        ConfigEntry<int> _lang;

        readonly List<Entry> _list = new List<Entry>();
        Callback<LobbyEnter_t> _onEnter;
        CallResult<LobbyMatchList_t> _onList;
        CSteamID _current;
        readonly List<ulong> _lfg = new List<ulong>();
        string _clip = "";
        bool _open, _ready, _busy, _locked;
        int _tab, _page, _filterLang, _vis;
        string _search = "", _packSearch = "", _status = "";
        CursorLockMode _oldLock;
        bool _oldVisible;

        void Awake()
        {
            _key = Config.Bind("General", "OpenKey", KeyCode.F6, "Opens the browser");
            BindStyle();
            BindGuard();
            BindChat();
            _name = Config.Bind("Lobby", "Name", "", "Lobby name (blank = your name's lobby)");
            _pack = Config.Bind("Lobby", "ModpackId", "", "Modpack code to share");
            _lang = Config.Bind("Lobby", "Language", 1, "Index into the language list");
        }

        bool InitSteam()
        {
            if (_ready) return true;
            try
            {
                _onEnter = Callback<LobbyEnter_t>.Create(e => { _current = new CSteamID(e.m_ulSteamIDLobby); _locked = false; });
                _onList = CallResult<LobbyMatchList_t>.Create(OnList);
                _ready = true;
            }
            catch (InvalidOperationException) { } // Steam not started yet
            return _ready;
        }

        void Update()
        {
            InitSteam();
            GuardTick();
            DevTick();
            ChatTick();
            if (Input.GetKeyDown(_key.Value)) Toggle();
            if (!_open) return;
            if (_tab == 3) CollectLinks();
            UpdateUi();
        }

        void LateUpdate()
        {
            if (!_open) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Toggle()
        {
            _open = !_open;
            if (_open)
            {
                _oldLock = Cursor.lockState;
                _oldVisible = Cursor.visible;
                Refresh();
                _dirty = true;
            }
            else
            {
                Cursor.lockState = _oldLock;
                Cursor.visible = _oldVisible;
                if (_canvas) _canvas.gameObject.SetActive(false);
            }
        }

        bool InLobby => _ready && _current.IsValid() && SteamMatchmaking.GetNumLobbyMembers(_current) > 0;
        static bool InGame => Photon.Pun.PhotonNetwork.InRoom;
        bool IsHost => InGame && Photon.Pun.PhotonNetwork.IsMasterClient && InLobby && SteamMatchmaking.GetLobbyOwner(_current) == SteamUser.GetSteamID();

        void Refresh()
        {
            if (!InitSteam() || _busy) return;
            _busy = true;
            _status = "Searching...";
            SteamMatchmaking.AddRequestLobbyListStringFilter(KTag, "2", ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(50);
            _onList.Set(SteamMatchmaking.RequestLobbyList());
        }

        void OnList(LobbyMatchList_t result, bool failed)
        {
            _busy = false;
            _list.Clear();
            _page = 0;
            if (failed) { _status = "Steam search failed."; return; }
            for (int i = 0; i < result.m_nLobbiesMatching; i++)
            {
                var id = SteamMatchmaking.GetLobbyByIndex(i);
                _list.Add(new Entry
                {
                    Id = id,
                    Name = SteamMatchmaking.GetLobbyData(id, KName),
                    Host = SteamMatchmaking.GetLobbyData(id, KHost),
                    Lang = SteamMatchmaking.GetLobbyData(id, KLang),
                    Pack = SteamMatchmaking.GetLobbyData(id, KPack),
                    Req = SteamMatchmaking.GetLobbyData(id, KReq),
                    Unl = SteamMatchmaking.GetLobbyData(id, KUnl) == "1",
                    Players = SteamMatchmaking.GetNumLobbyMembers(id),
                    Max = SteamMatchmaking.GetLobbyMemberLimit(id)
                });
            }
            _status = _list.Count + " lobbies found.";
            _listDirty = true;
        }

        void Apply()
        {
            if (!IsHost) { _status = "Host a game first."; return; }
            if (Cheat() != null) { _status = "Blocked mod loaded: " + Cheat(); return; }
            var type = _vis == 0 ? ELobbyType.k_ELobbyTypePublic
                     : _vis == 1 ? ELobbyType.k_ELobbyTypeFriendsOnly
                     : ELobbyType.k_ELobbyTypePrivate;
            string me = SteamFriends.GetPersonaName();
            string name = string.IsNullOrWhiteSpace(_name.Value) ? me + "'s lobby" : _name.Value;
            SteamMatchmaking.SetLobbyData(_current, KTag, _vis == 0 ? "2" : "0");
            SteamMatchmaking.SetLobbyData(_current, KReq, MyRequirements());
            SteamMatchmaking.SetLobbyData(_current, KReq + "_on", "1");
            SteamMatchmaking.SetLobbyData(_current, KUnl, Unlimited ? "1" : "0");
            SteamMatchmaking.SetLobbyData(_current, KName, name);
            SteamMatchmaking.SetLobbyData(_current, KHost, me);
            SteamMatchmaking.SetLobbyData(_current, KLang, Langs[Mathf.Clamp(_lang.Value, 1, Langs.Length - 1)]);
            SteamMatchmaking.SetLobbyData(_current, KPack, _pack.Value.Trim());
            SteamMatchmaking.SetLobbyType(_current, type);
            SteamMatchmaking.SetLobbyJoinable(_current, true);
            _locked = false;
            _status = "Applied: " + Visibility[_vis];
        }

        void HardLock()
        {
            if (!IsHost) { _status = "Only the host can lock the lobby."; return; }
            SteamMatchmaking.SetLobbyData(_current, KTag, "0");
            SteamMatchmaking.SetLobbyJoinable(_current, false);
            _locked = true;
            _status = "Locked. Press Apply to reopen.";
        }

        void JoinClipboard()
        {
            string text = (GUIUtility.systemCopyBuffer ?? "").Trim();
            var m = Regex.Match(text, "joinlobby/" + AppId + @"/(\d{15,20})");
            if (!m.Success) m = Regex.Match(text, @"^(\d{15,20})$");
            if (m.Success && ulong.TryParse(m.Groups[1].Value, out ulong id)) Join(new CSteamID(id));
            else _status = "No PEAK lobby link or ID in the clipboard.";
        }

        void Join(CSteamID id)
        {
            if (Cheat() != null) { _status = "Blocked mod loaded: " + Cheat(); return; }
            if (InGame) { _status = "Return to the main menu before joining."; return; }
            Toggle();
            SteamMatchmaking.JoinLobby(id);
        }

        static bool Has(string value, string part) =>
            part.Length == 0 || value.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        // Picks every PEAK join link out of whatever was last copied (one link or a whole chat)
        void CollectLinks()
        {
            string text = GUIUtility.systemCopyBuffer ?? "";
            if (text == _clip) return;
            _clip = text;
            foreach (Match m in Regex.Matches(text, "joinlobby/" + AppId + @"/(\d{15,20})"))
                if (ulong.TryParse(m.Groups[1].Value, out ulong id) && !_lfg.Contains(id)) { _lfg.Insert(0, id); _dirty = true; }
            if (_lfg.Count > 5) _lfg.RemoveRange(5, _lfg.Count - 5);
        }
    }
}
