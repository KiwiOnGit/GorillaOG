using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using GorillaNetworking;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Valve.VR;

namespace GorillaOG
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.elywright.gorillaog";
        public const string PluginName = "GorillaOG";
        public const string PluginVersion = "1.0.0";

        internal static ConfigEntry<bool> DisableMouthFlaps;
        internal static ConfigEntry<bool> DisableEyeExpressions;
        internal static ConfigEntry<bool> DisableGoldNames;
        internal static ConfigEntry<bool> StickyHeldCosmetics;
        internal static ConfigEntry<bool> RestoreTextures;
        internal static ConfigEntry<bool> RestoreForestMaterials;
        internal static ConfigEntry<bool> RestoreSounds;
        internal static ConfigEntry<bool> RestoreModels;
        internal static ConfigEntry<bool> RestoreSkinnedModels;
        internal static ConfigEntry<bool> EnableDesktopGui;
        internal static ConfigEntry<bool> EnableHoldableThumbstickToggle;
        internal static ConfigEntry<bool> DisableForestFriendMachines;
        internal static ConfigEntry<bool> RestoreLegacyFur;
        internal static ConfigEntry<bool> RestoreMovement;
        internal static ConfigEntry<bool> RestoreAtmosphere;
        internal static ConfigEntry<bool> LegacySkybox;
        internal static ConfigEntry<bool> DisableTagEffects;
        internal static ConfigEntry<bool> RemoveModernProps;
        internal static ConfigEntry<string> ModernPropFragments;
        internal static ConfigEntry<bool> RemoveAmbientParticles;
        internal static ConfigEntry<string> AmbientParticleFragments;
        internal static ConfigEntry<bool> RemoveModernSFX;
        internal static ConfigEntry<bool> RemoveComputerTabs;
        internal static ConfigEntry<bool> RestoreHuntGamemode;
        internal static ConfigEntry<bool> RestrictRemoteCosmeticsToLaunchYear;
        internal static ConfigEntry<bool> SmoothTextures;
        internal static ConfigEntry<KeyCode> ResmoothTexturesKey;
        internal static BepInEx.Logging.ManualLogSource Log;
        internal static bool HoldableAutoHoldEnabled = true;
        internal static bool ForceAllowHoldableRelease;

        private Harmony harmony;
        private OldAssetRestorer restorer;
        private bool showGui;
        private Rect guiRect = new Rect(30f, 30f, 460f, 640f);
        private bool rightStickWasPressed;
        private bool leftStickWasPressed;
        private static bool? isSteamVrCached;
        private Vector2 settingsScroll;
        private int selectedTimeIndex;
        private int selectedWeatherIndex;

        private void Awake()
        {
            Log = Logger;
            DisableMouthFlaps = Config.Bind("Legacy features", "Disable mouth flaps", true,
                "Stops microphone-driven mouth textures.");
            DisableEyeExpressions = Config.Bind("Legacy features", "Disable voice eye expressions", true,
                "Stops the modern microphone-driven eye/scream animation.");
            DisableGoldNames = Config.Bind("Legacy features", "Disable gold VIM names", true,
                "Displays subscription/VIM names in the old white color on this client.");
            StickyHeldCosmetics = Config.Bind("Legacy features", "Sticky held cosmetics", true,
                "Keeps a worn holdable in your hand when grip is released. Move it to a valid body dock to put it away.");

            RestoreTextures = Config.Bind("Old assets", "Restore textures", true,
                "Replaces material textures when an extracted old texture has the same Unity object name.");
            RestoreForestMaterials = Config.Bind("Old assets", "Restore forest/stump materials", true,
                "Bark/wood/metal/rock/dirt materials moved to a shared texture atlas and lost their per-material " +
                "texture name, so the name-based restore above can't reach them; this injects the old texture by " +
                "material name instead and disables the atlas shader keyword so it's actually used.");
            RestoreSounds = Config.Bind("Old assets", "Restore sounds", true,
                "Replaces AudioSource clips and AudioClip fields by matching old Unity object names.");
            RestoreModels = Config.Bind("Old assets", "Restore static models", false,
                "Replaces MeshFilter meshes from matching extracted OBJ files. Off by default: swapping only the visible mesh while colliders keep the modern shape lets players phase through walls and rocks, and parsing the OBJ files causes heavy hitches.");
            RestoreSkinnedModels = Config.Bind("Old assets", "Restore skinned models", false,
                "Experimental: replaces a SkinnedMeshRenderer only when the old OBJ has the same vertex count.");
            EnableDesktopGui = Config.Bind("Controls", "K toggles desktop GUI", true,
                "Press K on the desktop/game window to open weather and time controls.");
            EnableHoldableThumbstickToggle = Config.Bind("Controls", "Right thumbstick toggles holdables", true,
                "Pressing a thumbstick releases the wearable held in that hand back to its body dock (classic behavior).");
            DisableForestFriendMachines = Config.Bind("Legacy features", "Disable forest friend machines", true,
                "Hides current friend/friendship station props in Forest/Kazbo-style forest containers locally.");

            RestoreLegacyFur = Config.Bind("Legacy features", "Restore legacy fur", true,
                "Old lightfur skin, face plate and chest badge for every player. Color 0,0,0 clears the fur texture " +
                "entirely for a flat black material, like 2022 -- not a black-tinted texture.");
            RestoreMovement = Config.Bind("Legacy features", "Restore 2022 movement", true,
                "Applies the exact serialized movement values of the July 2022 build to the player.");
            RestoreAtmosphere = Config.Bind("Legacy features", "Restore atmosphere", true,
                "Fog off, flat white ambient, realtime sun off and post-processing disabled, matching the 2022 scene.");
            LegacySkybox = Config.Bind("Legacy features", "Legacy skybox", true,
                "Maps the day/night skybox textures back to the old sky, sunrisesky and nightskygood textures.");
            DisableTagEffects = Config.Bind("Legacy features", "Disable tag and hand effects", true,
                "Blocks modern fist bump, high five and tag particle effects entirely.");
            RemoveModernProps = Config.Bind("Legacy features", "Remove modern props", true,
                "Disables the elevator, rotating boards and celebration objects. Ziplines and ropes are kept.");
            RemoveComputerTabs = Config.Bind("Legacy features", "Remove computer ITEMS/REDEEM/AUTOMOD tabs", true,
                "Hides the ITEMS, REDEEM and AUTOMOD tabs from the in-world computer's function list.");
            RestoreHuntGamemode = Config.Bind("Legacy features", "Restore Hunt gamemode", true,
                "Relabels the Guardian gamemode-selector entry as HUNT and matchmakes into the still-present GorillaHuntManager instead of Guardian.");
            RestrictRemoteCosmeticsToLaunchYear = Config.Bind("Legacy features", "Restrict remote cosmetics to 2021", true,
                "Hides other players' vanilla shop cosmetics released in 2022 or later (using the game's own built-in 2021 launch/early-access catalog list). Your own cosmetics are never affected.");
            ModernPropFragments = Config.Bind("Legacy features", "Modern prop name fragments",
                "elevator,gorillacorp,rotating sign,rotatingsign,confetti,streamer,firework,celebrat,hoverboard",
                "Comma-separated name fragments of scene objects to disable.");
            RemoveAmbientParticles = Config.Bind("Legacy features", "Remove ambient particles", true,
                "Disables ambient particle systems that were not present in 2022.");
            AmbientParticleFragments = Config.Bind("Legacy features", "Ambient particle fragments",
                "butterfly,butterflies,firefly,firefl,dust,pollen,petal,falling leaves,fallingleaves,leaf fall,ambient,bird,dragonfly",
                "Comma-separated name fragments of particle systems to disable.");
            RemoveModernSFX = Config.Bind("Legacy features", "Remove modern ambience", true,
                "Disables modern randomized ambient sound players; old looped ambience keeps playing.");

            SmoothTextures = Config.Bind("Visuals", "Smooth textures (bilinear filtering)", true,
                "Sets every loaded texture's filter mode to Bilinear, smoothing modern textures that render sharp/nearest. " +
                "Applied once at boot, before old-asset restoration, so restored legacy textures still end up point-filtered afterward.");
            ResmoothTexturesKey = Config.Bind("Controls", "Re-smooth textures key", KeyCode.F10,
                "Re-runs the bilinear smoothing pass on demand (formerly a separate mod, SmoothGorilla, now built in).");

            harmony = new Harmony(PluginGuid);
            int patchedClasses = 0;
            int failedClasses = 0;
            foreach (Type type in typeof(Plugin).Assembly.GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0)
                    continue;
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                    patchedClasses++;
                }
                catch (Exception ex)
                {
                    failedClasses++;
                    Logger.LogWarning($"Harmony patch class {type.Name} failed and was skipped: {ex.Message}");
                }
            }
            Logger.LogInfo($"Applied {patchedClasses} Harmony patch classes; {failedClasses} skipped.");

            string assetRoot = Path.Combine(Paths.PluginPath, "GorillaOG", "OldAssets");
            restorer = new OldAssetRestorer(assetRoot, Logger);
            StartCoroutine(restorer.LoadCompressedAudio());
            SceneManager.sceneLoaded += OnSceneLoaded;

            // Belt-and-suspenders for the fur/face/chest restore: the per-rig
            // GorillaBodyRenderer.UpdateColor Harmony patch already re-applies it on every
            // color change, but a rig that was already fully set up (colors synced) before
            // this mod's patches went live would never fire that hook again on its own. This
            // sweeps every currently-active rig (local and remote) whenever the active-rig
            // list changes, so nobody is stuck on the un-restored default look.
            VRRigCache.OnActiveRigsChanged += ReapplyLegacySkinToAllRigs;

            Logger.LogInfo($"{PluginName} {PluginVersion} loaded. Asset root: {assetRoot}");
        }

        private static void ReapplyLegacySkinToAllRigs()
        {
            try
            {
                foreach (VRRig rig in VRRigCache.ActiveRigs)
                {
                    if (rig != null && rig.bodyRenderer != null)
                        PatchUtil.ApplyLegacyGorillaSkin(rig.bodyRenderer);
                }
                if (GorillaTagger.Instance != null && GorillaTagger.Instance.offlineVRRig != null &&
                    GorillaTagger.Instance.offlineVRRig.bodyRenderer != null)
                {
                    PatchUtil.ApplyLegacyGorillaSkin(GorillaTagger.Instance.offlineVRRig.bodyRenderer);
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning($"ReapplyLegacySkinToAllRigs failed: {ex.Message}");
            }
        }

        private void Update()
        {
            if (EnableDesktopGui.Value && Input.GetKeyDown(KeyCode.K))
                showGui = !showGui;

            if (EnableHoldableThumbstickToggle.Value)
                PollHoldableToggle();
        }

        private void OnGUI()
        {
            HandleGuiKeyboard(Event.current);
            if (!showGui) return;
            guiRect = GUI.Window(491022, guiRect, DrawControlWindow, "GorillaOG");
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            VRRigCache.OnActiveRigsChanged -= ReapplyLegacySkinToAllRigs;
            harmony?.UnpatchSelf();
        }

        // Runs exactly once per game session: every previous version of this mod re-scanned
        // the whole scene on a repeating timer (whole-scene FindObjectsOfTypeAll scans), which
        // caused severe recurring lag. The very first scene load after boot is the only time
        // these passes run; nothing repeats after that, on a timer or otherwise.
        private bool appliedOnce;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (appliedOnce)
                return;
            appliedOnce = true;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            StartCoroutine(ApplyOnceAtBoot());
        }

        private IEnumerator ApplyOnceAtBoot()
        {
            yield return new WaitForSeconds(2f);
            if (SmoothTextures.Value)
                ApplySmoothTextures();
            restorer.Apply();
            LegacyRestore.ApplyMovement();
            LegacyRestore.ApplyAtmosphere();
            LegacyRestore.ApplySkybox();
            LegacyRestore.RemoveModernProps();
            LegacyRestore.RemoveAmbientParticles();
            LegacyRestore.RemoveModernAmbience();
            HideForestFriendMachines();

            // Verified against a fresh AssetRipper rip of the current build (2026-07-10):
            // the July-2022 stump interior objects ("lower level", "PhysicalComputer",
            // "motd", "CodeOfConduct", the wallmonitor<zone> screens) no longer exist
            // anywhere in the live level files -- the stump was redesigned. One lookup for
            // safety, but no retry loop: waiting 30 seconds for an object that is provably
            // absent just delayed boot. The wardrobe reskin below still runs either way.
            RestoreLegacyStump(FindAnyByName("lower level"));
        }

        /// <summary>
        /// Sets every loaded renderer's main texture to Bilinear filtering (formerly a
        /// separate mod, SmoothGorilla -- merged in directly so init order against the rest
        /// of this plugin's own texture work is guaranteed rather than left to BepInEx's
        /// arbitrary cross-plugin load order). Runs BEFORE restorer.Apply() in
        /// ApplyOnceAtBoot for exactly that reason: the legacy textures restorer.Apply()
        /// swaps in are deliberately point-filtered afterward (small pixel-art textures),
        /// so this pass must never run after it or it would blur them back out.
        /// </summary>
        internal static void ApplySmoothTextures()
        {
            foreach (Renderer renderer in Resources.FindObjectsOfTypeAll<Renderer>())
            {
                if (renderer == null || renderer.sharedMaterial == null || renderer.sharedMaterial.mainTexture == null)
                    continue;

                // Save the original names for the material and its texture, then change the
                // filter mode. Resetting the names afterward matters -- some game code paths
                // (e.g. slippery-surface detection) match by texture/material name.
                string textureName = renderer.sharedMaterial.mainTexture.name;
                string materialName = renderer.sharedMaterial.name;
                renderer.sharedMaterial.mainTexture.filterMode = FilterMode.Bilinear;
                renderer.sharedMaterial.mainTexture.name = textureName;
                renderer.sharedMaterial.name = materialName;
            }
        }

        /// <summary>
        /// GameObject.Find only searches active objects and needs an exact live path, which
        /// silently fails if the target is momentarily inactive (e.g. not yet zone-activated).
        /// This also matches inactive objects, by name only, anywhere in a loaded scene.
        /// </summary>
        private static Transform FindAnyByName(string name)
        {
            GameObject direct = GameObject.Find(name);
            if (direct != null)
                return direct.transform;

            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t != null && t.gameObject != null && t.gameObject.scene.IsValid() &&
                    string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase))
                    return t;
            }
            return null;
        }

        private void DrawControlWindow(int id)
        {
            BetterDayNightManager manager = BetterDayNightManager.instance;
            GUI.enabled = manager != null;
            GUILayout.Label(manager == null ? "Day/night manager not ready" : "Local weather and time");

            string[] timeNames = manager != null && manager.dayNightLightmapNames != null && manager.dayNightLightmapNames.Length > 0
                ? manager.dayNightLightmapNames
                : new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
            selectedTimeIndex = Mathf.Clamp(selectedTimeIndex, 0, timeNames.Length - 1);
            GUILayout.Label("Time of day");
            selectedTimeIndex = GUILayout.SelectionGrid(selectedTimeIndex, timeNames, 2);
            if (GUILayout.Button("Apply time"))
                ApplyTimeOverride(selectedTimeIndex);

            GUILayout.Space(8f);
            GUILayout.Label("Weather");
            selectedWeatherIndex = GUILayout.SelectionGrid(selectedWeatherIndex, new[] { "Normal", "Clear", "Rain" }, 3);
            if (GUILayout.Button("Apply weather"))
                ApplyWeatherOverride(selectedWeatherIndex);

            GUILayout.Space(8f);
            if (GUILayout.Button("Reset to network/default"))
                ResetDayNightOverride();

            GUILayout.Space(8f);
            GUILayout.Label(HoldableAutoHoldEnabled ? "Holdables: enabled" : "Holdables: disabled");
            if (GUILayout.Button(HoldableAutoHoldEnabled ? "Disable holdables" : "Enable holdables"))
                SetHoldablesEnabled(!HoldableAutoHoldEnabled);
            GUILayout.Label("Hotkeys: F6/F7 time, F8 weather, F9 reset, F10 re-smooth textures");

            GUI.enabled = true;
            GUILayout.Space(10f);
            GUILayout.Label("All settings (live -- applies immediately, no restart needed)");
            settingsScroll = GUILayout.BeginScrollView(settingsScroll, GUILayout.Height(280f));
            DrawAllConfigEntries();
            GUILayout.EndScrollView();

            GUI.DragWindow();
        }

        /// <summary>
        /// The literal "add a real tab to the physical VR computer" ask needs a third-party
        /// framework (Jerald, referenced by GorillaTextureLoader as a compiled DLL dependency)
        /// that isn't included in that mod's source and isn't installed in this game folder --
        /// there is no source to port for that part. This is the practical equivalent instead:
        /// every ConfigEntry this plugin defines, discovered generically via BepInEx's own
        /// ConfigFile enumeration (not a hardcoded field list), grouped by section and editable
        /// live from the existing desktop GUI. New config entries automatically show up here
        /// with no further code changes.
        /// </summary>
        private void DrawAllConfigEntries()
        {
            string lastSection = null;
            foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> pair in Config)
            {
                ConfigDefinition def = pair.Key;
                ConfigEntryBase entry = pair.Value;

                if (def.Section != lastSection)
                {
                    GUILayout.Space(6f);
                    GUILayout.Label($"<b>[{def.Section}]</b>");
                    lastSection = def.Section;
                }

                GUILayout.BeginHorizontal();
                if (entry is ConfigEntry<bool> boolEntry)
                {
                    bool newValue = GUILayout.Toggle(boolEntry.Value, def.Key);
                    if (newValue != boolEntry.Value)
                        boolEntry.Value = newValue;
                }
                else if (entry is ConfigEntry<string> stringEntry)
                {
                    GUILayout.Label(def.Key, GUILayout.Width(210f));
                    string newValue = GUILayout.TextField(stringEntry.Value ?? string.Empty, GUILayout.Width(200f));
                    if (newValue != stringEntry.Value)
                        stringEntry.Value = newValue;
                }
                else
                {
                    GUILayout.Label($"{def.Key}: {entry.GetSerializedValue()} (unsupported type {entry.SettingType.Name})");
                }
                GUILayout.EndHorizontal();
            }
        }

        private void HandleGuiKeyboard(Event e)
        {
            if (e == null || e.type != EventType.KeyDown)
                return;

            if (EnableDesktopGui.Value && e.keyCode == KeyCode.K)
            {
                showGui = !showGui;
                e.Use();
                return;
            }

            if (e.keyCode == KeyCode.F6)
            {
                CycleTime(-1);
                e.Use();
            }
            else if (e.keyCode == KeyCode.F7)
            {
                CycleTime(1);
                e.Use();
            }
            else if (e.keyCode == KeyCode.F8)
            {
                CycleWeather();
                e.Use();
            }
            else if (e.keyCode == KeyCode.F9)
            {
                ResetDayNightOverride();
                e.Use();
            }
            else if (SmoothTextures.Value && e.keyCode == ResmoothTexturesKey.Value)
            {
                ApplySmoothTextures();
                e.Use();
            }
        }

        private void CycleTime(int direction)
        {
            BetterDayNightManager manager = BetterDayNightManager.instance;
            if (manager == null || manager.dayNightLightmapNames == null || manager.dayNightLightmapNames.Length == 0)
                return;
            selectedTimeIndex = (manager.currentTimeIndex + direction + manager.dayNightLightmapNames.Length) % manager.dayNightLightmapNames.Length;
            ApplyTimeOverride(selectedTimeIndex);
        }

        private void CycleWeather()
        {
            selectedWeatherIndex = (selectedWeatherIndex + 1) % 3;
            ApplyWeatherOverride(selectedWeatherIndex);
        }

        private void ApplyTimeOverride(int index)
        {
            BetterDayNightManager manager = BetterDayNightManager.instance;
            if (manager == null) return;
            index = Mathf.Clamp(index, 0, manager.dayNightLightmapNames.Length - 1);
            manager.SetTimeOfDay(index);
            manager.SetOverrideIndex(index);
            manager.RequestRepopulateLightmaps();
            Log.LogInfo($"Applied local time override: {manager.dayNightLightmapNames[index]} ({index}).");
        }

        private void ApplyWeatherOverride(int index)
        {
            BetterDayNightManager manager = BetterDayNightManager.instance;
            if (manager == null) return;
            if (index == 0)
                manager.ClearFixedWeather();
            else
                manager.SetFixedWeather(index == 1 ? BetterDayNightManager.WeatherType.None : BetterDayNightManager.WeatherType.Raining);
            manager.RequestRepopulateLightmaps();
            Log.LogInfo($"Applied local weather override index {index}.");
        }

        private void ResetDayNightOverride()
        {
            BetterDayNightManager manager = BetterDayNightManager.instance;
            if (manager == null) return;
            manager.ClearFixedWeather();
            manager.UnsetTimeIndexOverrideFunction();
            manager.currentSetting = TimeSettings.Normal;
            manager.overrideIndex = -1;
            manager.RequestRepopulateLightmaps();
            selectedWeatherIndex = 0;
            Log.LogInfo("Reset local weather/time overrides to game defaults.");
        }

        private void PollHoldableToggle()
        {
            bool rightPressed = GetStickPressed(XRNode.RightHand);
            bool leftPressed = GetStickPressed(XRNode.LeftHand);

            if (rightPressed && !rightStickWasPressed)
                ReleaseHeldCosmetic(leftHand: false);
            if (leftPressed && !leftStickWasPressed)
                ReleaseHeldCosmetic(leftHand: true);
            rightStickWasPressed = rightPressed;
            leftStickWasPressed = leftPressed;
        }

        /// <summary>
        /// Cached once PlayFabAuthenticator is up; left unset (false) until then, matching
        /// the known-working OldHoldables reference implementation's IsSteamVR check.
        /// </summary>
        private static bool IsSteamVr()
        {
            if (isSteamVrCached.HasValue)
                return isSteamVrCached.Value;
            try
            {
                if (PlayFabAuthenticator.instance != null)
                {
                    isSteamVrCached = PlayFabAuthenticator.instance.platform.ToString().ToLowerInvariant().Contains("steam");
                    return isSteamVrCached.Value;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Previously read input via a fresh InputDevices.GetDeviceAtXRNode(node) call every
        /// poll, combined unconditionally with a SteamVR_Actions try/catch fallback -- this is
        /// what silently failed to report thumbstick clicks on some runtimes (holdables never
        /// released). Reworked to match the known-working approach: branch cleanly on the
        /// actual platform (SteamVR_Actions only under SteamVR), and otherwise read through the
        /// game's own already-resolved ControllerInputPoller device reference instead of
        /// re-querying the XR node directly, since that's the same device reference every other
        /// piece of input handling in the actual game already trusts.
        /// </summary>
        private static bool GetStickPressed(XRNode node)
        {
            bool pressed = false;
            if (IsSteamVr())
            {
                try
                {
                    pressed = node == XRNode.RightHand
                        ? SteamVR_Actions.gorillaTag_RightJoystickClick.GetState(SteamVR_Input_Sources.RightHand)
                        : SteamVR_Actions.gorillaTag_LeftJoystickClick.GetState(SteamVR_Input_Sources.LeftHand);
                }
                catch { }
                return pressed;
            }

            ControllerInputPoller poller = ControllerInputPoller.instance;
            if (poller != null)
            {
                InputDevice polledDevice = node == XRNode.RightHand ? poller.rightControllerDevice : poller.leftControllerDevice;
                if (polledDevice.isValid)
                {
                    polledDevice.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out pressed);
                    return pressed;
                }
            }

            InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            if (device.isValid)
                device.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out pressed);
            return pressed;
        }

        /// <summary>
        /// Classic release: pressing the thumbstick of a hand that is holding a wearable
        /// puts the wearable back on its body dock.
        /// </summary>
        internal static void ReleaseHeldCosmetic(bool leftHand)
        {
            EquipmentInteractor interactor = EquipmentInteractor.instance;
            if (interactor == null)
                return;
            TransferrableObject item =
                (leftHand ? interactor.leftHandHeldEquipment : interactor.rightHandHeldEquipment) as TransferrableObject;
            if (item == null || item.isSceneObject || !item.IsMyItem())
                return;

            ForceAllowHoldableRelease = true;
            try
            {
                if (leftHand)
                    interactor.ReleaseLeftHand();
                else
                    interactor.ReleaseRightHand();
                interactor.ForceDropEquipment(item);
            }
            finally
            {
                ForceAllowHoldableRelease = false;
            }
            DockItem(item);
            Log.LogInfo($"Released held cosmetic '{item.name}' from the {(leftHand ? "left" : "right")} hand.");
        }

        private void SetHoldablesEnabled(bool enabled)
        {
            HoldableAutoHoldEnabled = enabled;
            EquipmentInteractor interactor = EquipmentInteractor.instance;
            if (interactor != null)
            {
                interactor.autoGrabLeft = enabled;
                interactor.autoGrabRight = enabled;
                if (!enabled)
                {
                    ForceAllowHoldableRelease = true;
                    try
                    {
                        interactor.ReleaseLeftHand();
                        interactor.ReleaseRightHand();
                        interactor.ForceDropAnyEquipment();
                        DockLocalHoldables();
                    }
                    finally
                    {
                        ForceAllowHoldableRelease = false;
                    }
                }
            }
            if (enabled)
                ResetLocalHoldableAutoGrab();
            Log.LogInfo(enabled ? "Holdable grabbing enabled." : "Holdable grabbing disabled.");
        }

        internal static void MakeHeldCosmeticVisualOnly(TransferrableObject item)
        {
            if (item == null || !StickyHeldCosmetics.Value || !HoldableAutoHoldEnabled)
                return;
            if (!item.IsMyItem() || item.isSceneObject)
                return;
            EquipmentInteractor interactor = EquipmentInteractor.instance;
            if (interactor == null)
                return;
            if ((object)interactor.leftHandHeldEquipment == item || (object)interactor.rightHandHeldEquipment == item)
                interactor.ForceDropEquipment(item);
        }

        internal static void DockLocalHoldables()
        {
            foreach (TransferrableObject item in Resources.FindObjectsOfTypeAll<TransferrableObject>())
            {
                if (item == null || item.isSceneObject || !item.IsMyItem())
                    continue;
                if (item.currentState != TransferrableObject.PositionState.InLeftHand &&
                    item.currentState != TransferrableObject.PositionState.InRightHand)
                    continue;
                DockItem(item);
                item.canAutoGrabLeft = false;
                item.canAutoGrabRight = false;
            }
        }

        internal static void DockItem(TransferrableObject item)
        {
            switch (item.storedZone)
            {
                case BodyDockPositions.DropPositions.RightArm:
                    item.currentState = TransferrableObject.PositionState.OnRightArm;
                    break;
                case BodyDockPositions.DropPositions.Chest:
                    item.currentState = TransferrableObject.PositionState.OnChest;
                    break;
                case BodyDockPositions.DropPositions.LeftBack:
                    item.currentState = TransferrableObject.PositionState.OnLeftShoulder;
                    break;
                case BodyDockPositions.DropPositions.RightBack:
                    item.currentState = TransferrableObject.PositionState.OnRightShoulder;
                    break;
                default:
                    item.currentState = TransferrableObject.PositionState.OnLeftArm;
                    break;
            }
            item.startInterpolation = true;
            item.interpState = TransferrableObject.InterpolateState.None;
            item.DropItemCleanup();
        }

        internal static void ResetLocalHoldableAutoGrab()
        {
            foreach (TransferrableObject item in Resources.FindObjectsOfTypeAll<TransferrableObject>())
            {
                if (item == null || item.isSceneObject || !item.IsMyItem())
                    continue;
                item.canAutoGrabLeft = true;
                item.canAutoGrabRight = true;
            }
        }

        private void RestoreLegacyStump(Transform lowerLevel)
        {
            Log.LogInfo("Restoring legacy stump layout...");

            // The modern stump geometry is left fully intact. Earlier versions disabled the
            // "stump"/"treeroom" objects and rebuilt a synthetic replacement, which stripped
            // real wall colliders and let players phase through the map.

            if (lowerLevel == null)
            {
                // Expected on current builds -- the 2022 stump interior was removed from the
                // game. Skip the repositioning but still restore the wardrobe skin and lava.
                Log.LogInfo("2022 stump interior ('lower level') does not exist in this build; skipping layout restoration.");
                RestoreStumpWardrobe(null);
                RestoreLavaTexture();
                return;
            }

            Transform uiParent = lowerLevel.Find("UI");
            if (uiParent == null)
            {
                GameObject uiGo = new GameObject("UI");
                uiParent = uiGo.transform;
                uiParent.parent = lowerLevel;
                uiParent.localPosition = new Vector3(-18.932991f, 12.357571f, -3.518445f);
                uiParent.localRotation = new Quaternion(3.2164216E-08f, -5.8939122E-08f, 0.96251875f, -0.27121535f);
                uiParent.localScale = Vector3.one;
            }

            Transform monitorsParent = lowerLevel.Find("Wall Monitors Screens");
            if (monitorsParent == null)
            {
                GameObject monitorsGo = new GameObject("Wall Monitors Screens");
                monitorsParent = monitorsGo.transform;
                monitorsParent.parent = lowerLevel;
                monitorsParent.localPosition = new Vector3(-18.932991f, 12.357571f, -3.518445f);
                monitorsParent.localRotation = new Quaternion(3.2164216E-08f, -5.8939122E-08f, 0.96251875f, -0.27121535f);
                monitorsParent.localScale = Vector3.one;
            }

            Transform computer = FindAnyByName("PhysicalComputer");
            if (computer != null)
            {
                computer.parent = uiParent;
                computer.localPosition = new Vector3(-13.790003f, 26.242002f, 9.515f);
                computer.localRotation = new Quaternion(0.00013712197f, 0.00010711148f, 0.61250556f, 0.7904663f);
                computer.localScale = Vector3.one;
                Log.LogInfo("Repositioned PhysicalComputer to legacy coordinates.");
            }

            Transform motd = FindAnyByName("motd");
            if (motd != null)
            {
                motd.parent = uiParent;
                motd.localPosition = new Vector3(-13.908953f, 25.070595f, 10.341937f);
                motd.localRotation = new Quaternion(-0.54492235f, 0.45044595f, 0.45066935f, -0.5450277f);
                motd.localScale = new Vector3(0.007941465f, 0.007941467f, 0.007941466f);
                Log.LogInfo("Repositioned MOTD board to legacy coordinates.");
            }

            Transform rules = FindAnyByName("CodeOfConduct");
            if (rules != null)
            {
                rules.parent = uiParent;
                rules.localPosition = new Vector3(-10.128456f, 24.064861f, 9.976578f);
                rules.localRotation = new Quaternion(0.7119657f, 0.23066598f, 0.20508549f, 0.6307441f);
                rules.localScale = new Vector3(0.007941462f, 0.007941465f, 0.007941464f);
                Log.LogInfo("Repositioned Rules board to legacy coordinates.");
            }

            string[] monitorNames = new string[] { "wallmonitorforest", "wallmonitorcanyon", "wallmonitorcosmetics", "wallmonitorcave" };
            Vector3[] monitorPositions = new Vector3[] {
                new Vector3(-12.508968f, 22.952106f, 9.662444f),
                new Vector3(-14.658008f, 29.137993f, 9.4159975f),
                new Vector3(-9.222006f, 31.002998f, 10.425999f),
                new Vector3(-11.710043f, 28.605629f, 9.416f)
            };
            Quaternion[] monitorRotations = new Quaternion[] {
                new Quaternion(2.4365538E-09f, -8.9116E-08f, 0.9929454f, 0.11857273f),
                new Quaternion(-8.73241E-08f, 4.185298E-07f, 0.8488079f, 0.5287014f),
                new Quaternion(-2.3671811E-07f, 2.997924E-07f, 0.6929895f, 0.7209477f),
                new Quaternion(-1.7871174E-07f, -1.4312075E-08f, 0.04164469f, 0.9991325f)
            };

            for (int i = 0; i < monitorNames.Length; i++)
            {
                Transform mon = FindAnyByName(monitorNames[i]);
                if (mon != null)
                {
                    mon.parent = monitorsParent;
                    mon.localPosition = monitorPositions[i];
                    mon.localRotation = monitorRotations[i];
                    mon.localScale = Vector3.one;
                    Log.LogInfo($"Repositioned monitor: {monitorNames[i]}");
                }
            }

            RestoreStumpWardrobe(lowerLevel);
            RestoreLavaTexture();
        }

        private void RestoreLavaTexture()
        {
            foreach (Renderer r in Resources.FindObjectsOfTypeAll<Renderer>())
            {
                if (r != null && r.gameObject.name.ToLower().Contains("lava"))
                {
                    if (OldAssetRestorer.Instance != null && OldAssetRestorer.Instance.TryGetTextureEx("lavasmall", out Texture2D lavaTexture))
                    {
                        ApplyLegacyTextureToMaterial(r.material, lavaTexture, new Vector2(3f, 3f));
                    }
                }
            }
        }

        /// <summary>
        /// The stump already has its own real WardrobeInstance at
        /// "lower level/UI/Wardrobe" -- distinct from the city shop's wardrobe. Earlier
        /// versions of this mod cloned a random WardrobeInstance (often the city one) and
        /// guessed a position for it, which is why the wardrobe visibly "moved" and looked
        /// different: it re-skins the real stump stand instead of spawning an unrelated copy.
        /// Only the texture is swapped (old cosmeticsroomatlas), never the mesh -- mesh swaps
        /// desync colliders and let players clip through the model, which is exactly the bug
        /// a previous fix in this same file already had to undo for the world geometry.
        /// </summary>
        internal static WardrobeInstance StumpWardrobe { get; private set; }

        private void RestoreStumpWardrobe(Transform lowerLevel)
        {
            WardrobeInstance stumpWardrobe = null;
            foreach (WardrobeInstance candidate in Resources.FindObjectsOfTypeAll<WardrobeInstance>())
            {
                if (candidate == null)
                    continue;
                if (IsDescendantOf(candidate.transform, lowerLevel) ||
                    PathContains(candidate.transform, "forest"))
                {
                    stumpWardrobe = candidate;
                    break;
                }
            }

            if (stumpWardrobe == null)
            {
                Log.LogWarning("Could not find the stump's own wardrobe (searched under 'lower level' and any 'forest' ancestor).");
                StumpWardrobe = null;
                return;
            }

            for (Transform t = stumpWardrobe.transform; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf)
                    t.gameObject.SetActive(true);
            }

            int reskinned = 0;
            if (OldAssetRestorer.Instance != null && OldAssetRestorer.Instance.TryGetTextureEx("cosmeticsroomatlas", out Texture2D oldWardrobeTexture))
            {
                foreach (Renderer renderer in stumpWardrobe.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null)
                        continue;
                    ApplyLegacyTextureToMaterial(renderer.material, oldWardrobeTexture, Vector2.one);
                    reskinned++;
                }
            }

            StumpWardrobe = stumpWardrobe;
            Log.LogInfo($"Found and restored the stump's own wardrobe ('{GetPath(stumpWardrobe.transform)}'), re-skinned {reskinned} renderers.");
        }

        private static bool IsDescendantOf(Transform candidate, Transform ancestor)
        {
            if (ancestor == null)
                return false;
            for (Transform t = candidate; t != null; t = t.parent)
            {
                if (t == ancestor)
                    return true;
            }
            return false;
        }

        private static bool PathContains(Transform t, string fragment)
        {
            return GetPath(t).ToLowerInvariant().Contains(fragment.ToLowerInvariant());
        }

        private void HideForestFriendMachines()
        {
            if (!DisableForestFriendMachines.Value) return;
            int hidden = 0;
            HashSet<int> hiddenObjects = new HashSet<int>();

            // Two hard rules, both learned the painful way:
            //  1. NEVER SetActive(false) anything here. Fuzzy name matching over forest paths
            //     inevitably catches objects that share a subtree with world geometry or that
            //     host real game systems. Deactivating FriendshipGroupDetection's object kills
            //     VRRig.NetInitialize for every remote player (whole lobby invisible AND
            //     inaudible: RigContainer aborts before its voice view is assigned), and
            //     deactivating a matched container strips the wall colliders inside it.
            //     LegacyRestore.HideVisualsOnly turns off renderers/particles/audio/animators
            //     and leaves colliders and scripts running.
            //  2. NEVER climb to a "hide root" above the matched object -- that used to
            //     disable whole sections of the map because an ancestor container happened
            //     to have "friend" in its name.
            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t == null || t.gameObject == null || !t.gameObject.scene.IsValid()) continue;
                if (t.GetComponentInParent<VRRig>() != null) continue;
                string name = t.name.ToLowerInvariant();
                if (!LooksLikeFriendMachineText(name) && !LooksLikeModernSignText(name)) continue;
                string path = GetPath(t).ToLowerInvariant();
                if (!IsForestOrStumpPath(path)) continue;

                if (hiddenObjects.Add(t.gameObject.GetInstanceID()))
                {
                    hidden += LegacyRestore.HideVisualsOnly(t.gameObject) > 0 ? 1 : 0;
                }
            }

            foreach (Renderer renderer in Resources.FindObjectsOfTypeAll<Renderer>())
            {
                if (renderer == null || renderer.gameObject == null || !renderer.gameObject.scene.IsValid())
                    continue;
                // Friendship bracelets/beads live on player rigs too -- never touch those.
                if (renderer.GetComponentInParent<VRRig>() != null)
                    continue;

                string rendererText = (GetPath(renderer.transform) + " " + renderer.name + " " + renderer.gameObject.name).ToLowerInvariant();
                MeshFilter meshFilter = renderer.GetComponent<MeshFilter>();
                if (meshFilter != null && meshFilter.sharedMesh != null)
                    rendererText += " " + meshFilter.sharedMesh.name.ToLowerInvariant();
                SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
                if (skinned != null && skinned.sharedMesh != null)
                    rendererText += " " + skinned.sharedMesh.name.ToLowerInvariant();
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null) continue;
                    rendererText += " " + material.name.ToLowerInvariant();
                    Texture mainTexture = material.mainTexture;
                    if (mainTexture != null)
                        rendererText += " " + mainTexture.name.ToLowerInvariant();
                }

                bool shouldHide = LooksLikeModernSignText(rendererText) || LooksLikeFriendMachineText(rendererText);
                if (shouldHide && IsForestOrStumpPath(rendererText) && renderer.enabled &&
                    hiddenObjects.Add(renderer.gameObject.GetInstanceID()))
                {
                    // Only this renderer -- not the GameObject, not the subtree.
                    renderer.enabled = false;
                    hidden++;
                }
            }

            if (hidden > 0)
                Log.LogInfo($"Hid visuals of {hidden} forest friendship machine objects (colliders and scripts left running).");
        }

        private static bool IsForestOrStumpPath(string text)
        {
            return text.Contains("forest") || text.Contains("kazbo") || text.Contains("stump") ||
                text.Contains("treeroom") || text.Contains("lower level");
        }

        private static bool LooksLikeFriendMachineText(string text)
        {
            return text.Contains("friend") || text.Contains("friending") || text.Contains("friendship") ||
                text.Contains("bracelet") || text.Contains("bead") || text.Contains("party") ||
                text.Contains("groupdetection");
        }

        private static bool LooksLikeModernSignText(string text)
        {
            return text.Contains("gorillastoresign") || text.Contains("monke blocks") ||
                text.Contains("monkeblocks") || (text.Contains("store") && text.Contains("sign")) ||
                (text.Contains("blocks") && text.Contains("sign"));
        }

        internal static void ApplyLegacyTextureToMaterial(Material material, Texture texture, Vector2 scale)
        {
            if (material == null || texture == null) return;
            texture.filterMode = FilterMode.Point;
            texture.anisoLevel = 0;
            material.mainTexture = texture;
            material.mainTextureScale = scale;
            if (material.HasProperty("_MainTex"))
            {
                material.SetTexture("_MainTex", texture);
                material.SetTextureScale("_MainTex", scale);
            }
            if (material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTextureScale("_BaseMap", scale);
            }
        }

        private static string GetPath(Transform transform)
        {
            string path = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }
            return path;
        }

    }

}
