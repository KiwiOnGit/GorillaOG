using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace GorillaOG
{
        [HarmonyPatch(typeof(VRRig), nameof(VRRig.IsItemAllowed))]
    internal static class LegacyCosmeticFilterPatch
    {
        private static HashSet<string> legacyPlayFabIds;
        private static bool loadFailed;

        private static void Postfix(VRRig __instance, string itemName, ref bool __result)
        {
            
            if (!__result || __instance == null)
                return;
            if (!Plugin.RestrictRemoteCosmeticsToLaunchYear.Value)
                return;
            if (__instance.isLocal || __instance.isOfflineVRRig)
                return;

            HashSet<string> legacy = GetLegacyIds();
            
            if (legacy == null)
                return;

            if (!string.IsNullOrEmpty(itemName) && !legacy.Contains(itemName))
                __result = false;
        }

        private static HashSet<string> GetLegacyIds()
        {
            if (legacyPlayFabIds != null || loadFailed)
                return legacyPlayFabIds;

            try
            {
                Type type = typeof(CosmeticsLegacyV1Info);
                HashSet<string> result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string[] legacyFieldNames =
                {
                    "k_v1DisplayNames_to_playFabIds",
                    "k_oldPacks",
                    "k_special",
                    "k_unused",
                };

                foreach (string fieldName in legacyFieldNames)
                {
                    FieldInfo field = AccessTools.Field(type, fieldName);
                    if (field?.GetValue(null) is IDictionary dict)
                    {
                        foreach (object value in dict.Values)
                        {
                            if (value is string id)
                                result.Add(id);
                        }
                    }
                    else
                    {
                        Plugin.Log.LogWarning($"LegacyCosmeticFilterPatch: field '{fieldName}' not found on CosmeticsLegacyV1Info.");
                    }
                }

                legacyPlayFabIds = result;
                Plugin.Log.LogInfo($"LegacyCosmeticFilterPatch: loaded {result.Count} legacy (2021 launch + early access) cosmetic ids.");
            }
            catch (Exception ex)
            {
                loadFailed = true;
                Plugin.Log.LogWarning($"LegacyCosmeticFilterPatch: failed to read CosmeticsLegacyV1Info, disabling filter: {ex.Message}");
            }

            return legacyPlayFabIds;
        }
    }
}
