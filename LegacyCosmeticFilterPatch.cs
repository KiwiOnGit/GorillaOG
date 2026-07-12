using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace GorillaOG
{
    /// <summary>
    /// Hides vanilla shop cosmetics released in 2022+ on REMOTE players only, using the
    /// game's own compiled-in "legacy V1 catalog" classification table
    /// (CosmeticsLegacyV1Info -- built for the original 2021 PlayFab-catalog migration and
    /// still present, apparently unused elsewhere, in the current build) instead of hand
    /// maintaining a separate item list here. "Legacy" = anything in its
    /// k_v1DisplayNames_to_playFabIds/k_oldPacks/k_special/k_unused tables (the 2021
    /// launch catalog plus the early-access bundle); k_packs (2022+ named sets like
    /// "SANTA SET 22") is deliberately excluded. Local and offline rigs are never touched --
    /// the wearer always sees their own full cosmetic loadout regardless of this setting.
    /// </summary>
    [HarmonyPatch(typeof(VRRig), nameof(VRRig.IsItemAllowed))]
    internal static class LegacyCosmeticFilterPatch
    {
        private static HashSet<string> legacyPlayFabIds;
        private static bool loadFailed;

        private static void Postfix(VRRig __instance, string itemName, ref bool __result)
        {
            // Only ever tighten an existing "allowed" result -- ownership/other denial
            // reasons that already produced false are left completely alone.
            if (!__result || __instance == null)
                return;
            if (!Plugin.RestrictRemoteCosmeticsToLaunchYear.Value)
                return;
            if (__instance.isLocal || __instance.isOfflineVRRig)
                return;

            HashSet<string> legacy = GetLegacyIds();
            // If the classification table couldn't be read, fail open (show everything)
            // rather than risk hiding every remote player's cosmetics on a lookup bug.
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
