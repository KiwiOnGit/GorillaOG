using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace GorillaOG
{
    /// <summary>
    /// Idempotent restore passes that run after scene loads and on the refresh loop:
    /// July-2022 movement tuning, lighting/fog/skybox, and removal of modern props.
    /// </summary>
    internal static class LegacyRestore
    {
        private static readonly HashSet<int> disabledObjects = new HashSet<int>();

        /// <summary>
        /// Visual-only hiding: disables renderers, clears particle systems, mutes audio and
        /// freezes animators under <paramref name="target"/> WITHOUT deactivating any
        /// GameObject. SetActive(false) also removes every collider and script in the subtree:
        /// that is how this mod stripped real wall colliders (players phased through the map)
        /// and how deactivating a manager object like FriendshipGroupDetection broke remote
        /// player initialization (whole lobby invisible and inaudible). Colliders and game
        /// scripts must always survive a "hide".
        /// </summary>
        internal static int HideVisualsOnly(GameObject target)
        {
            if (target == null)
                return 0;
            int touched = 0;
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer != null && renderer.enabled)
                {
                    renderer.enabled = false;
                    touched++;
                }
            }
            foreach (ParticleSystem system in target.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system != null)
                {
                    system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    touched++;
                }
            }
            foreach (AudioSource source in target.GetComponentsInChildren<AudioSource>(true))
            {
                if (source != null && source.enabled)
                {
                    source.Stop();
                    source.enabled = false;
                    touched++;
                }
            }
            foreach (Animator animator in target.GetComponentsInChildren<Animator>(true))
            {
                if (animator != null && animator.enabled)
                {
                    animator.enabled = false;
                    touched++;
                }
            }
            foreach (Animation animation in target.GetComponentsInChildren<Animation>(true))
            {
                if (animation != null && animation.enabled)
                {
                    animation.enabled = false;
                    touched++;
                }
            }
            return touched;
        }

        // Serialized values lifted from the archived GorillaTagSJ scene (July 2022 build).
        internal static void ApplyMovement()
        {
            if (!Plugin.RestoreMovement.Value)
                return;
            GorillaLocomotion.GTPlayer player = GorillaLocomotion.GTPlayer.Instance;
            if (player == null)
                return;

            player.maxArmLength = 1.5f;
            player.unStickDistance = 0.5f;
            player.velocityLimit = 0.3f;
            player.slideVelocityLimit = 0.7f;
            player.maxJumpSpeed = 6.5f;
            player.jumpMultiplier = 1.1f;
            player.minimumRaycastDistance = 0.03f;
            player.defaultSlideFactor = 0.03f;
            player.slidingMinimum = 1f;
            player.defaultPrecision = 0.99f;
            player.teleportThresholdNoVel = 1f;
            player.frictionConstant = 30f;
            player.slideControl = 0.00425f;
            player.stickDepth = 0.008f;

            if (player.velocityHistorySize != 6)
            {
                try
                {
                    AccessTools.Field(player.GetType(), "velocityHistory")?.SetValue(player, new Vector3[6]);
                    AccessTools.Field(player.GetType(), "slideAverageHistory")?.SetValue(player, new Vector3[6]);
                    AccessTools.Field(player.GetType(), "velocityIndex")?.SetValue(player, 0);
                    player.velocityHistorySize = 6;
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"velocityHistorySize could not be restored: {ex.Message}");
                }
            }
        }

        // Old scene RenderSettings: fog disabled, flat white ambient, realtime sun disabled,
        // and no post processing existed in the 2022 client.
        internal static void ApplyAtmosphere()
        {
            if (!Plugin.RestoreAtmosphere.Value)
                return;

            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.white;
            RenderSettings.ambientIntensity = 1f;

            foreach (Light light in UnityEngine.Object.FindObjectsOfType<Light>())
            {
                if (light != null && light.enabled && light.type == LightType.Directional)
                    light.enabled = false;
            }

            foreach (Behaviour behaviour in Resources.FindObjectsOfTypeAll<Behaviour>())
            {
                if (behaviour == null || !behaviour.enabled || behaviour.gameObject == null ||
                    !behaviour.gameObject.scene.IsValid())
                    continue;
                string typeName = behaviour.GetType().Name;
                if (typeName == "PostProcessLayer" || typeName == "PostProcessVolume" ||
                    typeName == "PostProcessDebug" || typeName == "Volume")
                    behaviour.enabled = false;
            }
        }

        // Maps whatever sky texture the modern day/night cycle just applied back to the
        // July-2022 sky set (sky / sunrisesky / nightskygood).
        internal static void ApplySkybox()
        {
            if (!Plugin.LegacySkybox.Value || OldAssetRestorer.Instance == null)
                return;
            Material sky = RenderSettings.skybox;
            if (sky == null)
                return;

            foreach (string property in new[] { "_Texture1", "_Texture2", "_Tex", "_MainTex", "_FrontTex" })
            {
                if (!sky.HasProperty(property))
                    continue;
                Texture current;
                try { current = sky.GetTexture(property); }
                catch { continue; }
                if (current == null)
                    continue;
                string oldName = MapSkyTexture(current.name);
                if (oldName != null && current.name != oldName &&
                    OldAssetRestorer.Instance.TryGetTextureEx(oldName, out Texture2D oldTexture))
                {
                    oldTexture.filterMode = FilterMode.Bilinear;
                    oldTexture.wrapMode = TextureWrapMode.Clamp;
                    sky.SetTexture(property, oldTexture);
                }
            }
        }

        private static string MapSkyTexture(string name)
        {
            string lowered = (name ?? string.Empty).ToLowerInvariant();
            if (lowered.Contains("night"))
                return "nightskygood";
            if (lowered.Contains("sunrise") || lowered.Contains("sunset") ||
                lowered.Contains("dawn") || lowered.Contains("dusk") || lowered.Contains("evening"))
                return "sunrisesky";
            return "sky";
        }

        // Removes props that did not exist in July 2022: the elevator, rotating message
        // boards and celebration effects. Ziplines and rope swings are left alone.
        internal static void RemoveModernProps()
        {
            if (!Plugin.RemoveModernProps.Value)
                return;
            int removed = 0;

            string[] fragments = Plugin.ModernPropFragments.Value.ToLowerInvariant().Split(',');
            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t == null || t.gameObject == null || !t.gameObject.scene.IsValid() || !t.gameObject.activeSelf)
                    continue;
                string name = t.name.ToLowerInvariant();
                bool match = false;
                foreach (string fragment in fragments)
                {
                    string trimmed = fragment.Trim();
                    if (trimmed.Length > 0 && name.Contains(trimmed))
                    {
                        match = true;
                        break;
                    }
                }
                if (!match || t.GetComponentInParent<VRRig>() != null)
                    continue;
                if (disabledObjects.Add(t.gameObject.GetInstanceID()))
                {
                    // Never SetActive(false): these props share subtrees with world geometry
                    // (elevator shaft, GorillaCorp structures), and deactivating them stripped
                    // the wall colliders players were phasing through.
                    HideVisualsOnly(t.gameObject);
                    removed++;
                }
            }

            foreach (RotationStepper stepper in Resources.FindObjectsOfTypeAll<RotationStepper>())
            {
                if (stepper != null && stepper.enabled && stepper.GetComponentInParent<VRRig>() == null)
                {
                    stepper.enabled = false;
                    removed++;
                }
            }

            if (removed > 0)
                Plugin.Log.LogInfo($"Removed {removed} modern props (elevator/rotating boards/celebrations).");
        }

        internal static void RemoveAmbientParticles()
        {
            if (!Plugin.RemoveAmbientParticles.Value)
                return;
            string[] fragments = Plugin.AmbientParticleFragments.Value.ToLowerInvariant().Split(',');
            int removed = 0;
            foreach (ParticleSystem system in Resources.FindObjectsOfTypeAll<ParticleSystem>())
            {
                if (system == null || system.gameObject == null || !system.gameObject.scene.IsValid())
                    continue;
                if (!system.gameObject.activeInHierarchy || system.GetComponentInParent<VRRig>() != null)
                    continue;
                string text = (system.name + " " + system.transform.parent?.name).ToLowerInvariant();
                bool match = false;
                foreach (string fragment in fragments)
                {
                    string trimmed = fragment.Trim();
                    if (trimmed.Length > 0 && text.Contains(trimmed))
                    {
                        match = true;
                        break;
                    }
                }
                if (!match)
                    continue;
                if (disabledObjects.Add(system.gameObject.GetInstanceID()))
                {
                    // Visual-only: "ambient" and similar fragments can match container objects
                    // whose subtree is not purely particles; deactivating the GameObject would
                    // take colliders/scripts with it.
                    HideVisualsOnly(system.gameObject);
                    removed++;
                }
            }
            if (removed > 0)
                Plugin.Log.LogInfo($"Disabled {removed} ambient particle systems.");
        }

        internal static void RemoveModernAmbience()
        {
            if (!Plugin.RemoveModernSFX.Value)
                return;
            foreach (Behaviour behaviour in Resources.FindObjectsOfTypeAll<Behaviour>())
            {
                if (behaviour == null || !behaviour.enabled || behaviour.gameObject == null ||
                    !behaviour.gameObject.scene.IsValid())
                    continue;
                if (behaviour.GetType().Name == "AmbientSoundRandomizer")
                    behaviour.enabled = false;
            }
        }

    }
}
