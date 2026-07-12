using System;
using HarmonyLib;

namespace GorillaOG
{
    /// <summary>
    /// Relabels the "Guardian" gamemode-selector button as "HUNT" and redirects it to
    /// matchmake into the old Hunt gamemode instead. GorillaHuntManager (GameModeType.HuntDown)
    /// is still a complete, functional class in the current build -- not gutted -- but whether
    /// an instance of it is actually attached to the live "GameMode" prefab (and therefore
    /// registered in GameMode.gameModeKeyByName) couldn't be confirmed without a live game
    /// session. This patch checks that registration at runtime before redirecting anything, so
    /// if Hunt genuinely isn't reachable in this build, Guardian is silently left alone instead
    /// of sending players into an undefined/wrong gamemode.
    ///
    /// Chosen patch point: ModeSelectButton.SetInfo(string Mode, string ModeTitle, ...) --
    /// where every gamemode-selector button's underlying mode KEY and display text are set.
    /// GameModeSelectorButtonLayout.SetupButtons() (which calls it) is `async void`, so a
    /// Postfix there would fire before the actual button-building continuation runs; SetInfo
    /// itself is a plain synchronous method and the one place both the key string ("Guardian",
    /// used for matchmaking/room-property lookups) and the label ("GUARDIAN") are set together,
    /// regardless of which async caller reached it.
    /// </summary>
    [HarmonyPatch]
    internal static class ModeSelectButtonSetInfoPatch
    {
        private static System.Reflection.MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("ModeSelectButton");
            return type == null ? null : AccessTools.Method(type, "SetInfo");
        }

        private static void Prefix(ref string Mode, ref string ModeTitle)
        {
            if (!Plugin.RestoreHuntGamemode.Value) return;
            if (!string.Equals(Mode, "Guardian", StringComparison.OrdinalIgnoreCase)) return;
            if (!HuntGamemodeAvailable()) return;

            Mode = "HuntDown";
            ModeTitle = "HUNT";
        }

        private static bool HuntGamemodeAvailable()
        {
            try
            {
                Type gameModeType = PatchUtil.RequiredType("GorillaGameModes.GameMode");
                if (gameModeType == null) return false;
                var keyByName = AccessTools.Field(gameModeType, "gameModeKeyByName")
                    ?.GetValue(null) as System.Collections.IDictionary;
                return keyByName != null && keyByName.Contains("HuntDown");
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// The active-room/kiosk text path (GorillaGameManager.GameModeName(), read directly off
    /// the live instance once a room is actually running that gamemode) is separate from the
    /// pre-join selector button text above -- both need to say "HUNT" for the rename to be
    /// consistent once you're actually in a Hunt lobby.
    /// </summary>
    [HarmonyPatch]
    internal static class HuntManagerNamePatch
    {
        private static System.Reflection.MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("GorillaHuntManager");
            return type == null ? null : AccessTools.Method(type, "GameModeName");
        }

        private static void Postfix(ref string __result)
        {
            if (Plugin.RestoreHuntGamemode.Value)
                __result = "HUNT";
        }
    }
}
