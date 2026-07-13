using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace GorillaOG
{
        [HarmonyPatch(typeof(VRRigJobManager), "Awake")]
    internal static class VRRigJobManagerCapacityPatch
    {
        
        private const int ReplacementCapacity = 96;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldc_I4_S && instruction.operand is sbyte sb && sb == 19)
                {
                    yield return new CodeInstruction(OpCodes.Ldc_I4, ReplacementCapacity);
                }
                else if (instruction.opcode == OpCodes.Ldc_I4 && instruction.operand is int i && i == 19)
                {
                    yield return new CodeInstruction(OpCodes.Ldc_I4, ReplacementCapacity);
                }
                else
                {
                    yield return instruction;
                }
            }
        }
    }
}
