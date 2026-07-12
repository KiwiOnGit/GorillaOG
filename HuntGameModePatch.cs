using System;
using HarmonyLib;

namespace GorillaOG
{
    /// <summary>
    /// Relabels the "Guardian" gamemode-selector button as "HUNT" and redirects it to
    /// matchmake into the old Hunt gamemode instead. GorillaHuntManager (GameModeType.HuntDown)
    /// is still a complete, functional class in the current build -- not gutted -- and IS
    /// registered (confirmed live: the relabel below only ever takes effect when
    /// GameMode.gameModeKeyByName actually contains "HuntDown").
    ///
    /// Two separate patch points, deliberately NOT combined into one:
    ///  1. ModeSelectButtonSetInfoPatch only ever touches the DISPLAY text ("HUNT" instead of
    ///     "GUARDIAN"). The underlying `Mode` key string is left as "Guardian" untouched.
    ///     Live playtest found redirecting `Mode` itself here breaks matchmaking: the async
    ///     GameModeSelectorButtonLayout.SetupButtons() loop separately compares
    ///     GorillaComputer.instance.currentGameMode.Value against the RAW enum name
    ///     (`item3.ToString()`, still literally "Guardian") to decide whether the current
    ///     selection is still valid; if the button's key had already been rewritten to
    ///     "HuntDown", that comparison always fails, and the "invalid selection" fallback
    ///     (`SetGameModeWithoutButton(currentButtons[0].gameMode)`) silently resets the
    ///     selection back to the zone's first button (Casual) the next time the button list
    ///     refreshes -- which is exactly the "shows HUNT but queues into Casual" bug.
    ///  2. GameModeStringRedirectPatch instead redirects at the actual matchmaking entry
    ///     points (GameMode.LoadGameMode(string)/ChangeGameMode(string)) -- the last-mile
    ///     "spawn/join a room for this gamemode key" calls -- so the whole selector UI's
    ///     internal state stays consistently "Guardian" (no more spurious resets) and only the
    ///     actual room-creation/matchmaking step ends up using Hunt.
    /// </summary>
    [HarmonyPatch]
    internal static class ModeSelectButtonSetInfoPatch
    {
        private static System.Reflection.MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("ModeSelectButton");
            return type == null ? null : AccessTools.Method(type, "SetInfo");
        }

        private static void Prefix(string Mode, ref string ModeTitle)
        {
            if (!Plugin.RestoreHuntGamemode.Value) return;
            if (!string.Equals(Mode, "Guardian", StringComparison.OrdinalIgnoreCase)) return;
            if (!HuntGamemodeHelper.Available()) return;

            ModeTitle = "HUNT";
        }
    }

    /// <summary>
    /// The actual "spawn/join a room for gamemode X" entry points. Both are plain synchronous
    /// methods (unlike SetupButtons' async void), so a Prefix reliably runs before the lookup.
    /// </summary>
    [HarmonyPatch]
    internal static class GameModeStringRedirectPatch
    {
        private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            Type type = PatchUtil.RequiredType("GorillaGameModes.GameMode");
            if (type == null) yield break;
            foreach (string name in new[] { "LoadGameMode", "ChangeGameMode" })
            {
                var method = AccessTools.Method(type, name, new[] { typeof(string) });
                if (method != null) yield return method;
            }
        }

        private static void Prefix(ref string gameMode)
        {
            if (!Plugin.RestoreHuntGamemode.Value) return;
            if (!string.Equals(gameMode, "Guardian", StringComparison.OrdinalIgnoreCase)) return;
            if (!HuntGamemodeHelper.Available()) return;

            gameMode = "HuntDown";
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

    internal static class HuntGamemodeHelper
    {
        internal static bool Available()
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
}
