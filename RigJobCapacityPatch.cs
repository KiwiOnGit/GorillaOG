using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace GorillaOG
{
    /// <summary>
    /// Fixes "some players' bodies are frozen in place but their head and arms still move."
    ///
    /// Traced against the current decompile: every remote (non-local) player's body
    /// position/rotation is written to their Transform once a frame by the game's own
    /// VRRigJobManager -- a single shared Unity Job that batches every registered rig's
    /// position write into one TransformAccessArray pass. Head, hands and fingers are NOT
    /// part of this job; they're computed per-rig in VRRig.RemoteRigUpdate/VRMap.MapOther,
    /// which is why they keep animating even when the shared job stops running.
    ///
    /// VRRigJobManager.Awake() allocates its backing NativeArray with a HARDCODED capacity
    /// of 19 ("private const int MaxSize = 19;", inlined into the IL at every use site since
    /// it's a C# const -- confirmed byte-identical between the June 21 and June 26 decompiles,
    /// so this is a longstanding base-game bug, not a recent regression or anything caused by
    /// this mod or GorillaCosmetics). RegisterVRRig/DeregisterVRRig never check that capacity,
    /// so the 20th concurrently-registered remote rig makes VRRigJobManager.CopyInput() index
    /// one past the end of that fixed-size array and throw. Unity swallows the exception at
    /// the MonoBehaviour.Update() boundary (it just logs it), but everything AFTER the throw
    /// in that Update() -- including actually scheduling the job that writes every rig's
    /// Transform -- never runs for that frame. That repeats every frame for as long as the
    /// room holds 20+ registered remote rigs, freezing every remote player's body in place
    /// (head/hands unaffected, since those don't go through this job at all) until the room
    /// drops back under 20.
    ///
    /// The fix: this game's own array is simply too small for a normal public room. Grow it
    /// once at boot, before any room can possibly be big enough to matter. This is a
    /// transpiler (not a prefix/postfix) because the capacity is baked in as IL literals at
    /// allocation time, not read from a runtime field -- there's nothing to reflectively
    /// overwrite after the fact.
    /// </summary>
    [HarmonyPatch(typeof(VRRigJobManager), "Awake")]
    internal static class VRRigJobManagerCapacityPatch
    {
        // The base game's own cap (19) sits well below normal public room sizes. This is
        // generous headroom above any realistic room, at a cost of a few dozen bytes of
        // native memory (NativeArray<VRRigTransformInput>, ~28 bytes/element).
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
