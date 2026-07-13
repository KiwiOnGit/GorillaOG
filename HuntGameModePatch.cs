using System;
using HarmonyLib;

namespace GorillaOG
{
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
