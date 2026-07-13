using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GorillaOG
{
        [HarmonyPatch]
    internal static class ComputerTabsPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("GorillaNetworking.GorillaComputer");
            return type == null ? null : AccessTools.Method(type, "Start");
        }

        private static void Postfix(object __instance)
        {
            if (!Plugin.RemoveComputerTabs.Value || __instance == null)
                return;

            try
            {
                Type computerType = __instance.GetType();
                Type stateType = computerType.GetNestedType("ComputerState", BindingFlags.Public | BindingFlags.NonPublic);
                if (stateType == null)
                {
                    Plugin.Log.LogWarning("ComputerTabsPatch: ComputerState enum type not found.");
                    return;
                }

                MethodInfo setSafety = AccessTools.Method(computerType, "SetComputerSettingsBySafety");
                if (setSafety == null)
                {
                    Plugin.Log.LogWarning("ComputerTabsPatch: SetComputerSettingsBySafety not found.");
                    return;
                }

                var names = new[] { "Visuals", "AutoMute", "Redemption" };
                var parsed = new System.Collections.Generic.List<object>();
                foreach (string name in names)
                {
                    object value = ParseState(stateType, name);
                    if (value != null) parsed.Add(value);
                }
                Array states = Array.CreateInstance(stateType, parsed.Count);
                for (int i = 0; i < parsed.Count; i++)
                    states.SetValue(parsed[i], i);

                setSafety.Invoke(__instance, new object[] { true, states, true });
                Plugin.Log.LogInfo("GorillaOG: hid ITEMS/AUTOMOD/REDEEM computer tabs.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"ComputerTabsPatch failed: {ex.Message}");
            }
        }

        private static object ParseState(Type stateType, string name)
        {
            try { return Enum.Parse(stateType, name); }
            catch { return null; }
        }
    }
}
