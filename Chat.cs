using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx.Configuration;
using Steamworks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenLobbies
{
    // Text chat over the Steam lobby. Only players in the same lobby with this mod see it.
    public partial class Plugin
    {
        const string ChatPrefix = "PLV2CHAT|";

        class ChatLine { public CanvasGroup Group; public float Born; }

        ConfigEntry<bool> _tts;
        Callback<LobbyChatMsg_t> _onChat;
        readonly List<ChatLine> _chat = new List<ChatLine>();
        readonly Dictionary<ulong, float> _lastChat = new Dictionary<ulong, float>();
        GameObject _chatRoot;
        RectTransform _chatList;
        TMP_InputField _chatInput;

        void BindChat() => _tts = Config.Bind("Chat", "TextToSpeech", true, "Read chat messages aloud (Windows)");

        void BuildChat()
        {
            if (_chatRoot) return;
            if (!_font) _font = FindFont();
            if (!EventSystem.current) new GameObject("OpenLobbiesEvents", typeof(EventSystem), typeof(StandaloneInputModule));

            _chatRoot = new GameObject("PeakLobbysChat", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(_chatRoot);
            var canvas = _chatRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 29999;
            var scaler = _chatRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;

            _chatList = Node("Messages", _chatRoot.transform);
            _chatList.anchorMin = _chatList.anchorMax = _chatList.pivot = new Vector2(1, 1);
            _chatList.anchoredPosition = new Vector2(-20, -20);
            _chatList.sizeDelta = new Vector2(480, 0);
            Stack(_chatList, false);
            _chatList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        void ChatTick()
        {
            if (_ready && _onChat == null) _onChat = Callback<LobbyChatMsg_t>.Create(OnChat);

            for (int i = _chat.Count - 1; i >= 0; i--)
            {
                float age = Time.unscaledTime - _chat[i].Born;
                _chat[i].Group.alpha = Mathf.Clamp01(21f - age); // fades out between 20 and 21 seconds
                if (age < 21f) continue;
                Destroy(_chat[i].Group.gameObject);
                _chat.RemoveAt(i);
            }

            if (_chatInput)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { SendChat(_chatInput.text); CloseChat(); }
                else if (Input.GetKeyDown(KeyCode.Escape)) CloseChat();
                return;
            }

            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (Input.GetKeyDown(KeyCode.Slash) && InLobby && !(selected && selected.GetComponent<TMP_InputField>())) OpenChat();
        }

        void OpenChat()
        {
            BuildChat();
            var holder = Node("ChatInput", _chatRoot.transform);
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(1, 0);
            holder.anchoredPosition = new Vector2(-20, 120);
            holder.sizeDelta = new Vector2(480, 0);
            Stack(holder, false);
            holder.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Field(holder, "Say something, then press Enter", "", 120, v => { });
            _chatInput = holder.GetComponentInChildren<TMP_InputField>();
            _chatInput.onValueChanged.AddListener(v => { if (v.StartsWith("/")) _chatInput.text = v.TrimStart('/'); });
            _chatInput.ActivateInputField();
        }

        void CloseChat()
        {
            var holder = _chatInput.transform.parent.gameObject;
            _chatInput.DeactivateInputField();
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            _chatInput = null;
            Destroy(holder);
        }

        void SendChat(string text)
        {
            text = text.Trim();
            if (text.Length == 0 || !InLobby) return;
            var data = Encoding.UTF8.GetBytes(ChatPrefix + text);
            SteamMatchmaking.SendLobbyChatMsg(_current, data, data.Length);
        }

        void OnChat(LobbyChatMsg_t e)
        {
            if (e.m_ulSteamIDLobby != _current.m_SteamID) return;
            var data = new byte[4096];
            int length = SteamMatchmaking.GetLobbyChatEntry(_current, (int)e.m_iChatID, out CSteamID user, data, data.Length, out EChatEntryType type);
            var message = Encoding.UTF8.GetString(data, 0, length).TrimEnd('\0');
            if (!message.StartsWith(ChatPrefix, StringComparison.Ordinal)) return;
            message = message.Substring(ChatPrefix.Length);
            if (message.Length > 120) message = message.Substring(0, 120);

            // one message per second from each player
            if (_lastChat.TryGetValue(user.m_SteamID, out float last) && Time.unscaledTime - last < 1) return;
            _lastChat[user.m_SteamID] = Time.unscaledTime;

            string name = SteamFriends.GetFriendPersonaName(user);
            BuildChat();
            var label = Label(_chatList, name + ": " + message, 22, -1);
            label.alignment = TextAlignmentOptions.TopRight;
            label.enableWordWrapping = true;
            label.outlineWidth = .2f;
            label.outlineColor = Color.black;
            _chat.Add(new ChatLine { Group = label.gameObject.AddComponent<CanvasGroup>(), Born = Time.unscaledTime });
            if (_chat.Count > 8) { Destroy(_chat[0].Group.gameObject); _chat.RemoveAt(0); }

            if (_tts.Value) Speak(name + " says " + message);
        }

        // Windows' built-in voice (SAPI), called directly so no other program is started
        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr instance);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int SpeakFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string text, uint flags, IntPtr streamNumber);

        IntPtr _voice;
        SpeakFn _speak;

        void Speak(string text)
        {
            try
            {
                if (_speak == null)
                {
                    var clsid = new Guid("96749377-3391-11D2-9EE3-00C04F797396"); // SpVoice
                    var iid = new Guid("6C44DF74-72B9-4992-A1EC-EF996E0422D4");   // ISpVoice
                    if (CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out _voice) < 0) return;
                    var table = Marshal.ReadIntPtr(_voice);
                    _speak = (SpeakFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, 20 * IntPtr.Size), typeof(SpeakFn));
                }
                _speak(_voice, text, 1 | 16, IntPtr.Zero); // async, plain text (no XML tags)
            }
            catch (Exception ex) { Logger.LogWarning("Text to speech failed: " + ex.Message); }
        }
    }
}
