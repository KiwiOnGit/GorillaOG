using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace GorillaOG
{
    /// <summary>
    /// Self-contained legacy textures ported from the LegacyChestFace mod (Dec 2022, by a
    /// third party), embedded directly in GorillaOG so this feature never depends on the
    /// separately-extracted OldAssets/Textures pipeline being present on a given install.
    /// </summary>
    internal static class LegacyChestAssets
    {
        private static Texture2D chestFace;
        private static Texture2D furFallback;
        private static bool chestFaceLoaded;
        private static bool furFallbackLoaded;

        internal static Texture2D ChestFace
        {
            get
            {
                if (!chestFaceLoaded)
                {
                    chestFace = LoadEmbedded("GorillaOG.Legacy.gorillachestface.png");
                    chestFaceLoaded = true;
                }
                return chestFace;
            }
        }

        internal static Texture2D FurFallback
        {
            get
            {
                if (!furFallbackLoaded)
                {
                    furFallback = LoadEmbedded("GorillaOG.Legacy.lightfur.png");
                    furFallbackLoaded = true;
                }
                return furFallback;
            }
        }

        private static Texture2D LoadEmbedded(string resourceName)
        {
            try
            {
                using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
                if (stream == null)
                {
                    Plugin.Log.LogWarning($"Embedded legacy texture not found: {resourceName}");
                    return null;
                }
                byte[] bytes = new byte[stream.Length];
                stream.Read(bytes, 0, bytes.Length);
                // Point filter, no mipmaps, no anisotropic filtering -- matches
                // OldAssetRestorer's own runtime texture loading. These are small, low-res
                // pixel-art textures; bilinear/aniso just blurs them.
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, anisoLevel = 0 };
                tex.LoadImage(bytes);
                return tex;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Failed to load embedded legacy texture {resourceName}: {e}");
                return null;
            }
        }
    }

    internal static class PatchUtil
    {
        internal static Type RequiredType(string name)
        {
            Type type = AccessTools.TypeByName(name);
            if (type == null)
                Plugin.Log.LogWarning($"Patch target type was not found: {name}");
            return type;
        }

        internal static void DisableBehaviour(object instance)
        {
            if (instance is Behaviour behaviour)
                behaviour.enabled = false;
        }

        internal static void SetNameWhite(object rig, bool clearLocalFlag)
        {
            if (!Plugin.DisableGoldNames.Value || rig == null)
                return;

            if (clearLocalFlag)
            {
                FieldInfo flag = AccessTools.Field(rig.GetType(), "showGoldNameTag");
                flag?.SetValue(rig, false);
            }

            object text = AccessTools.Field(rig.GetType(), "playerText1")?.GetValue(rig);
            PropertyInfo color = text == null ? null : AccessTools.Property(text.GetType(), "color");
            color?.SetValue(text, Color.white, null);
        }

        /// <summary>
        /// Restores the 2022 default skin look on the game's own material. The shader is
        /// deliberately never swapped: replacement shaders looked correct in theory but are
        /// stripped/incompatible in the built game and rendered the whole body invisible.
        /// Instead the old "lightfur" texture is written into the modern material and the
        /// player color tints it like the old client did. A 0,0,0 color clears the texture
        /// entirely and leaves a flat Color(0,0,0) material — the classic "000 removes the
        /// fur" behavior — rather than a black-tinted fur texture.
        /// Also restores the old chest badge (ported from the LegacyChestFace mod), which in
        /// the 2022 build was a separate "gorillachest" GameObject but is now baked into a
        /// second material slot on GorillaSkin (rig.defaultSkin.chestMaterial).
        /// </summary>
        private static bool loggedFirstApply;

        internal static void ApplyLegacyGorillaSkin(GorillaBodyRenderer bodyRenderer, Color? overrideColor = null)
        {
            if (!Plugin.RestoreLegacyFur.Value || bodyRenderer == null || bodyRenderer.rig == null ||
                OldAssetRestorer.Instance == null)
                return;

            Color color = overrideColor ?? bodyRenderer.rig.playerColor;

            // Logged once (not per-call -- this runs on every color change/rig activation) so
            // a real LogOutput.log can directly confirm this patch is actually running and
            // whether it found the fur texture, instead of only being inferable indirectly.
            // NOTE: a custom skin from another cosmetics mod (e.g. GorillaCosmetics) applied
            // to the SAME materialsToChangeTo[0] slot afterward will visually override this --
            // that's an expected interaction between two mods sharing one slot, not a bug here.
            if (!loggedFirstApply)
            {
                loggedFirstApply = true;
                bool hasFur = OldAssetRestorer.Instance.TryGetTextureEx("lightfur", out _) || LegacyChestAssets.FurFallback != null;
                bool hasFace = OldAssetRestorer.Instance.TryGetTextureEx("gorillaface", out _);
                Plugin.Log.LogInfo($"ApplyLegacyGorillaSkin: first run -- lightfur available: {hasFur}, gorillaface available: {hasFace}, " +
                    $"chest badge embedded: {LegacyChestAssets.ChestFace != null}. Note: a custom cosmetics-mod skin equipped afterward " +
                    "on the same material slot will visually take over, by design.");
            }

            Material skin = bodyRenderer.myDefaultSkinMaterialInstance;
            if (skin == null && bodyRenderer.rig.materialsToChangeTo != null &&
                bodyRenderer.rig.materialsToChangeTo.Length > 0)
                skin = bodyRenderer.rig.materialsToChangeTo[0];
            if (skin == null)
                return;

            // VRRig.playerColor is a plain field with no initializer -- it reads as the CLR
            // default Color(0,0,0,0) until the real synced color arrives (network sync or
            // local prefs). This method's very first call happens at GorillaBodyRenderer's
            // own Awake/Setup, well before that sync -- confirmed by a real playtest log
            // showing this method DOES run immediately and DOES find every texture, yet the
            // body still visually looked wrong for a moment. Every real color the game ever
            // constructs uses `new Color(r,g,b)`, which Unity defaults to alpha 1 -- only the
            // uninitialized sentinel has alpha 0 too, so checking alpha distinguishes "player
            // genuinely chose black" from "no real color yet." Skip entirely on the sentinel
            // rather than misreading it as chosen black and clearing the texture -- the same
            // method fires again moments later via UpdateColor/InitializeNoobMaterialLocal
            // with the real color and corrects it then.
            if (color.r <= 0.0001f && color.g <= 0.0001f && color.b <= 0.0001f && color.a <= 0.0001f)
                return;

            bool pureBlack = color.r <= 0.0001f && color.g <= 0.0001f && color.b <= 0.0001f;
            if (pureBlack)
            {
                // IMPORTANT, learned the hard way from a live playtest: do NOT
                // CopyPropertiesFromMaterial() from a bare `new Material(shader)` template here.
                // A freshly constructed material only carries the shader's raw declared
                // defaults, not the actual keyword state the game's own shipped skin material
                // was authored with in the Editor -- copying it wholesale onto `skin` silently
                // dropped whatever keyword the real material needs for normal texture sampling.
                // Since a rig's color reads as (0,0,0) before its real synced value ever
                // arrives, EVERY player hit this at least once, and after that every later
                // non-black color rendered as flat solid color (the correct texture was being
                // set, but the shader had stopped sampling it). Mutate the SAME
                // already-correctly-configured instance directly instead, same as the non-black
                // branch does -- this is exactly the "clone a working material, don't build one
                // from a bare shader reference" rule this project has hit before.
                skin.color = Color.black;
                UberShader.BaseColor.SetValue(skin, Color.black);
                UberShader.BaseMap.SetValue<Texture>(skin, null);
                skin.mainTexture = null;
                if (skin.HasProperty("_MainTex")) skin.SetTexture("_MainTex", null);
                if (skin.HasProperty("_BaseMap")) skin.SetTexture("_BaseMap", null);
            }
            else
            {
                skin.color = color;
                if (!OldAssetRestorer.Instance.TryGetTextureEx("lightfur", out Texture2D fur) || fur == null)
                    fur = LegacyChestAssets.FurFallback;
                if (fur != null)
                {
                    // Never override filterMode/anisoLevel here -- both OldAssetRestorer and
                    // LegacyChestAssets already set Point/no-aniso to match the original low-res
                    // texture's own look; bilinear/aniso just blurs a small pixel-art texture.
                    skin.mainTexture = fur;
                    skin.mainTextureScale = Vector2.one;
                    if (skin.HasProperty("_MainTex"))
                    {
                        skin.SetTexture("_MainTex", fur);
                        skin.SetTextureScale("_MainTex", Vector2.one);
                    }
                    if (skin.HasProperty("_BaseMap"))
                    {
                        skin.SetTexture("_BaseMap", fur);
                        skin.SetTextureScale("_BaseMap", Vector2.one);
                    }
                }
            }

            // Old face plate: gorillaface texture, never tinted, so the eyes and mouth stay
            // visible even on a pure black gorilla like they did in 2022.
            MeshRenderer faceRenderer = bodyRenderer.faceRenderer;
            if (faceRenderer != null && faceRenderer.sharedMaterial != null &&
                OldAssetRestorer.Instance.TryGetTextureEx("gorillaface", out Texture2D face))
            {
                Material faceMaterial = faceRenderer.sharedMaterial;
                faceMaterial.mainTexture = face;
                if (faceMaterial.HasProperty("_MainTex")) faceMaterial.SetTexture("_MainTex", face);
                if (faceMaterial.HasProperty("_BaseMap")) faceMaterial.SetTexture("_BaseMap", face);
                if (faceMaterial.HasProperty("_Color")) faceMaterial.color = Color.white;
            }

            // Old chest badge. rig.defaultSkin is the same shared GorillaSkin ScriptableObject
            // for every rig (like the rest of the default-skin asset), so this is idempotent
            // and cheap to re-apply per rig/per color-change.
            Material chestMaterial = bodyRenderer.rig.defaultSkin != null ? bodyRenderer.rig.defaultSkin.chestMaterial : null;
            if (chestMaterial != null)
            {
                Texture2D chestTex = LegacyChestAssets.ChestFace;
                if (chestTex != null)
                {
                    chestMaterial.mainTexture = chestTex;
                    if (chestMaterial.HasProperty("_MainTex")) chestMaterial.SetTexture("_MainTex", chestTex);
                    if (chestMaterial.HasProperty("_BaseMap")) chestMaterial.SetTexture("_BaseMap", chestTex);
                    if (chestMaterial.HasProperty("_Color")) chestMaterial.color = Color.white;
                }
            }

            // Mutating the material asset above is not enough on its own: GorillaBodyRenderer.
            // Setup()'s call chain (Refresh -> SetBodyType) early-outs with
            // "if (_bodyType == type) return;" whenever the body type hasn't actually changed,
            // which is exactly the case on the very first setup -- so the renderer's own
            // sharedMaterial reference is never repointed at our mutated instance at that point,
            // and keeps showing whatever the prefab originally had until something else (a
            // vanilla material-index change, or another cosmetics mod) forces a repoint later.
            // ResetBodyMaterial() is the game's own public method for exactly this: force
            // bodyDefault/bodyNoHead's sharedMaterial to match materialsToChangeTo[0] right now.
            bodyRenderer.ResetBodyMaterial();
        }
    }

    [HarmonyPatch]
    internal static class MouthFlapUpdatePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            Type type = PatchUtil.RequiredType("GorillaMouthFlap");
            if (type == null) yield break;
            MethodInfo slice = AccessTools.Method(type, "SliceUpdate");
            if (slice != null) yield return slice;
        }

        private static bool Prefix() => !Plugin.DisableMouthFlaps.Value;
    }

    [HarmonyPatch]
    internal static class MouthFlapStartPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("GorillaMouthFlap");
            return type == null ? null : AccessTools.Method(type, "Start");
        }

        private static void Postfix(object __instance)
        {
            if (Plugin.DisableMouthFlaps.Value)
                PatchUtil.DisableBehaviour(__instance);
        }
    }

    [HarmonyPatch]
    internal static class EyeExpressionUpdatePatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("GorillaEyeExpressions");
            return type == null ? null : AccessTools.Method(type, "SliceUpdate");
        }

        private static bool Prefix() => !Plugin.DisableEyeExpressions.Value;
    }

    [HarmonyPatch]
    internal static class EyeExpressionAwakePatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("GorillaEyeExpressions");
            return type == null ? null : AccessTools.Method(type, "Awake");
        }

        private static void Postfix(object __instance)
        {
            if (Plugin.DisableEyeExpressions.Value)
                PatchUtil.DisableBehaviour(__instance);
        }
    }

    [HarmonyPatch]
    internal static class GoldNameReadPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("VRRig");
            return type == null ? null : AccessTools.Method(type, "SerializeReadShared");
        }

        private static void Postfix(object __instance) => PatchUtil.SetNameWhite(__instance, false);
    }

    [HarmonyPatch]
    internal static class GoldNameLocalPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("VRRig");
            return type == null ? null : AccessTools.Method(type, "OnSubscriptionData");
        }

        private static void Postfix(object __instance) => PatchUtil.SetNameWhite(__instance, true);
    }

    [HarmonyPatch]
    internal static class StickyCosmeticReleasePatch
    {
        private static MethodBase TargetMethod()
        {
            Type transferable = PatchUtil.RequiredType("TransferrableObject");
            Type dropZone = PatchUtil.RequiredType("DropZone");
            return transferable == null || dropZone == null
                ? null
                : AccessTools.Method(transferable, "OnRelease", new[] { dropZone, typeof(GameObject) });
        }

        private static bool Prefix(object __instance, object __0, ref bool __result)
        {
            if (Plugin.ForceAllowHoldableRelease)
                return true;

            if (!Plugin.StickyHeldCosmetics.Value || __instance == null || __0 != null)
                return true;

            Type type = __instance.GetType();
            MethodInfo isMyItem = AccessTools.Method(type, "IsMyItem");
            if (isMyItem == null || !(bool)isMyItem.Invoke(__instance, null))
                return true;

            FieldInfo sceneObject = AccessTools.Field(type, "isSceneObject");
            if (sceneObject != null && (bool)sceneObject.GetValue(__instance))
                return true;

            object state = AccessTools.Field(type, "currentState")?.GetValue(__instance);
            string stateName = state?.ToString();
            if (stateName != "InLeftHand" && stateName != "InRightHand")
                return true;

            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class TransferrableObjectOnGrabHoldableTogglePatch
    {
        private static MethodBase TargetMethod()
        {
            Type transferable = PatchUtil.RequiredType("TransferrableObject");
            Type interactionPoint = PatchUtil.RequiredType("InteractionPoint");
            return transferable == null || interactionPoint == null
                ? null
                : AccessTools.Method(transferable, "OnGrab", new[] { interactionPoint, typeof(GameObject) });
        }

        private static bool Prefix(object __instance)
        {
            if (Plugin.HoldableAutoHoldEnabled || __instance == null)
                return true;

            FieldInfo sceneObjectField = AccessTools.Field(__instance.GetType(), "isSceneObject");
            bool sceneObject = sceneObjectField != null && (bool)sceneObjectField.GetValue(__instance);
            if (sceneObject)
                return true;

            MethodInfo isMyItem = AccessTools.Method(__instance.GetType(), "IsMyItem");
            if (isMyItem != null && !(bool)isMyItem.Invoke(__instance, null))
                return true;

            return false;
        }

        private static void Postfix(object __instance)
        {
            Plugin.MakeHeldCosmeticVisualOnly(__instance as TransferrableObject);
        }
    }

    [HarmonyPatch]
    internal static class TransferrableObjectAutoGrabTruePatch
    {
        private static MethodBase TargetMethod()
        {
            Type transferable = PatchUtil.RequiredType("TransferrableObject");
            return transferable == null ? null : AccessTools.Method(transferable, "AutoGrabTrue", new[] { typeof(bool) });
        }

        private static bool Prefix(ref bool __result)
        {
            if (Plugin.HoldableAutoHoldEnabled)
                return true;

            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class BuilderRendererBuildSharedMaterialPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("BuilderRenderer");
            return type == null ? null : AccessTools.Method(type, "BuildSharedMaterial");
        }

        private static void Postfix(object __instance)
        {
            if (__instance == null) return;
            object renderData = AccessTools.Field(__instance.GetType(), "renderData")?.GetValue(__instance);
            if (renderData == null) return;
            Texture2DArray array = AccessTools.Field(renderData.GetType(), "sharedTexArray")?.GetValue(renderData) as Texture2DArray;
            if (array != null)
            {
                array.filterMode = FilterMode.Bilinear;
            }
        }
    }

    [HarmonyPatch]
    internal static class GorillaBodyRendererEnsureInstantiatedMaterialPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("GorillaBodyRenderer");
            return type == null ? null : AccessTools.Method(type, "EnsureInstantiatedMaterial");
        }

        private static void Postfix(object __instance)
        {
            PatchUtil.ApplyLegacyGorillaSkin(__instance as GorillaBodyRenderer);
        }
    }

    [HarmonyPatch]
    internal static class GorillaBodyRendererUpdateColorPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("GorillaBodyRenderer");
            return type == null ? null : AccessTools.Method(type, "UpdateColor", new[] { typeof(Color) });
        }

        private static void Postfix(object __instance, Color color)
        {
            PatchUtil.ApplyLegacyGorillaSkin(__instance as GorillaBodyRenderer, color);
        }
    }

    [HarmonyPatch]
    internal static class VRRigInitializeNoobMaterialLocalPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("VRRig");
            return type == null ? null : AccessTools.Method(type, "InitializeNoobMaterialLocal", new[] { typeof(float), typeof(float), typeof(float) });
        }

        private static void Postfix(object __instance, float red, float green, float blue)
        {
            VRRig rig = __instance as VRRig;
            if (rig?.bodyRenderer != null)
                PatchUtil.ApplyLegacyGorillaSkin(rig.bodyRenderer, new Color(red, green, blue));
        }
    }

    [HarmonyPatch]
    internal static class TagEffectsLibraryPlayEffectPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("TagEffects.TagEffectsLibrary");
            return type == null ? null : AccessTools.Method(type, "PlayEffect");
        }

        private static bool Prefix() => !Plugin.DisableTagEffects.Value;
    }

    [HarmonyPatch]
    internal static class TagEffectsLibraryPlaceEffectsPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("TagEffects.TagEffectsLibrary");
            return type == null ? null : AccessTools.Method(type, "placeEffects");
        }

        private static bool Prefix() => !Plugin.DisableTagEffects.Value;
    }

    [HarmonyPatch]
    internal static class BetterDayNightManagerChangeMapsPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("BetterDayNightManager");
            return type == null ? null : AccessTools.Method(type, "ChangeMaps", new[] { typeof(int), typeof(int) });
        }

        private static void Postfix()
        {
            LegacyRestore.ApplySkybox();
        }
    }

    [HarmonyPatch]
    internal static class GorillaHandClimberCanInitiateClimbPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("GorillaLocomotion.Climbing.GorillaHandClimber");
            return type == null ? null : AccessTools.Method(type, "CanInitiateClimb");
        }

        private static bool Prefix(object __instance, ref bool __result)
        {
            if (!Plugin.StickyHeldCosmetics.Value || __instance == null)
                return true;

            try
            {
                Type type = __instance.GetType();
                if ((bool)AccessTools.Field(type, "isClimbing").GetValue(__instance))
                    return true;

                XRNode node = (XRNode)AccessTools.Field(type, "xrNode").GetValue(__instance);
                EquipmentInteractor interactor = AccessTools.Field(type, "equipmentInteractor").GetValue(__instance) as EquipmentInteractor;
                object player = AccessTools.Field(type, "player").GetValue(__instance);
                bool inOverlay = player != null && (bool)AccessTools.Field(player.GetType(), "inOverlay").GetValue(player);
                bool builderHolding = interactor?.builderPieceInteractor != null && interactor.builderPieceInteractor.GetIsHolding(node);
                bool disabled = interactor != null && interactor.IsGrabDisabled(node);
                bool handHolding = GamePlayerLocal.IsHandHolding(node);

                __result = !builderHolding && !disabled && !handHolding && !inOverlay;
                return false;
            }
            catch
            {
                return true;
            }
        }
    }

    [HarmonyPatch]
    internal static class TakeMyHand_HandLinkCanBeGrabbedPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("TakeMyHand_HandLink");
            return type == null ? null : AccessTools.Method(type, "CanBeGrabbed", new Type[0]);
        }

        private static bool Prefix(ref bool __result)
        {
            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class TakeMyHand_HandLinkTryCreateLinkPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("TakeMyHand_HandLink");
            if (type == null) return null;
            return AccessTools.Method(type, "TentacleTryCreateLink", new[] { type });
        }

        private static bool Prefix(ref bool __result)
        {
            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class HandEffectsTriggerOnTriggerEnteredPatch
    {
        private static MethodBase TargetMethod()
        {
            Type classType = PatchUtil.RequiredType("TagEffects.HandEffectsTrigger");
            Type interfaceType = PatchUtil.RequiredType("TagEffects.IHandEffectsTrigger");
            if (classType == null || interfaceType == null) return null;
            return AccessTools.Method(classType, "OnTriggerEntered", new[] { interfaceType });
        }

        private static bool Prefix()
        {
            return false;
        }
    }

    [HarmonyPatch]
    internal static class FriendshipGroupDetectionUpdateProvisionalGroupPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = PatchUtil.RequiredType("FriendshipGroupDetection");
            if (type == null) return null;
            return AccessTools.Method(type, "UpdateProvisionalGroup", new[] { typeof(Vector3).MakeByRefType() });
        }

        private static bool Prefix(out Vector3 midpoint)
        {
            midpoint = Vector3.zero;
            return false;
        }
    }
}
