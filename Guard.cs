using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Photon.Pun;
using Steamworks;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace OpenLobbies
{
    public partial class Plugin
    {
        const string KReq = "olb_req", KUnl = "olb_unl", Report = "plv2";

        ConfigEntry<string> _blocked, _required;
        ConfigEntry<bool> _kickNoMod;
        readonly Dictionary<int, float> _seen = new Dictionary<int, float>();
        float _nextCheck;

        void BindGuard()
        {
            _blocked = Config.Bind("Guard", "BlockedMods", "PEAKMX,CubeX,PEAKAIO,cheat", "Comma separated, matched against plugin names");
            _required = Config.Bind("Guard", "RequiredMods", "", "Extra mods joiners need when you host");
            _kickNoMod = Config.Bind("Guard", "KickPlayersWithoutMod", false, "Host: also try to kick players who don't run this mod");
        }

        static string Norm(string s) => new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        static IEnumerable<string> Split(string s) => (s ?? "").Split(',').Select(x => x.Trim()).Where(x => Norm(x).Length > 0);
        static IEnumerable<string> Installed => Chainloader.PluginInfos.Values.Select(p => p.Metadata.Name + " " + p.Metadata.GUID);
        static bool Has_(string mod) => Installed.Any(p => Norm(p).Contains(Norm(mod)));
        static bool Unlimited => Has_("PeakUnlimited");

        string Cheat() => Split(_blocked.Value).FirstOrDefault(Has_);
        static string Missing(string required) => string.Join(", ", Split(required).Where(m => !Has_(m)));

        string MyRequirements()
        {
            var list = Split(_required.Value).ToList();
            if (Unlimited && !list.Any(m => Norm(m) == "peakunlimited")) list.Add("PeakUnlimited");
            return string.Join(",", list);
        }

        // Every client reports its own mods; the host acts on the reports
        void GuardTick()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 2;
            if (!PhotonNetwork.InRoom || !InLobby || SteamMatchmaking.GetLobbyData(_current, KReq + "_on") != "1")
            {
                _seen.Clear();
                return;
            }

            PhotonNetwork.EnableCloseConnection = true; // lets the host's kick work on this client
            string cheat = Cheat(), missing = Missing(SteamMatchmaking.GetLobbyData(_current, KReq));
            string mine = cheat != null ? "cheat: " + cheat : missing.Length > 0 ? "missing: " + missing : "ok";
            if (PhotonNetwork.LocalPlayer.CustomProperties[Report] as string != mine)
                PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { Report, mine } });

            if (!PhotonNetwork.IsMasterClient) return;
            foreach (var player in PhotonNetwork.PlayerListOthers)
            {
                if (!_seen.ContainsKey(player.ActorNumber)) _seen[player.ActorNumber] = Time.unscaledTime;
                var report = player.CustomProperties[Report] as string;
                bool late = Time.unscaledTime - _seen[player.ActorNumber] > 30;
                if (report == "ok" || (report == null && !(late && _kickNoMod.Value))) continue;
                _status = "Removing " + player.NickName + " (" + (report ?? "no mod") + ")";
                Logger.LogWarning(_status);
                PhotonNetwork.CloseConnection(player);
            }
        }
    }
}
