using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace Primal.EditorTools
{
    public static class PrimalSteamTools
    {
        const string Menu = "PRIMAL/Use Local Test Lobby";

        [MenuItem(Menu)]
        static void Toggle() => PlayerPrefs.SetInt(SteamLobbyService.LocalTestKey, PlayerPrefs.GetInt(SteamLobbyService.LocalTestKey) == 0 ? 1 : 0);

        [MenuItem(Menu, true)]
        static bool Checked() { UnityEditor.Menu.SetChecked(Menu, PlayerPrefs.GetInt(SteamLobbyService.LocalTestKey) != 0); return !Application.isPlaying; }

        // ponytail: Spacewar testing only; a build released under its own app id must not ship this file.
        [PostProcessBuild]
        static void CopyAppId(BuildTarget target, string player)
        {
            if (File.Exists("steam_appid.txt")) File.Copy("steam_appid.txt", Path.Combine(Path.GetDirectoryName(player), "steam_appid.txt"), true);
        }
    }
}
