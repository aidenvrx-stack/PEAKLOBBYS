using Steamworks;
using TMPro;
using UnityEngine;

namespace OpenLobbies
{
    public partial class Plugin
    {
        const ulong DevSteamId = 76561198718210936UL;
        const string TagText = "PEAK LOBBYS DEV";
        float _nextTag;

        string DevNickname()
        {
            if (!InLobby) return null;
            for (int i = 0; i < SteamMatchmaking.GetNumLobbyMembers(_current); i++)
            {
                var member = SteamMatchmaking.GetLobbyMemberByIndex(_current, i);
                if (member.m_SteamID == DevSteamId) return SteamFriends.GetFriendPersonaName(member);
            }
            return null;
        }

        // Edits only this player's screen, so people without the mod never see it
        void DevTick()
        {
            if (!_ready || Time.unscaledTime < _nextTag) return;
            _nextTag = Time.unscaledTime + 1;
            string dev = DevNickname();
            if (dev == null) return;
            foreach (var label in FindObjectsOfType<TMP_Text>())
            {
                if (label.text.Trim() != dev || (_canvas && label.transform.IsChildOf(_canvas.transform))) continue;
                label.richText = true;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Overflow;
                label.text = "<noparse>" + dev + "</noparse>\n<size=65%><color=#FFB02E>" + TagText + "</color></size>";
            }
        }
    }
}
