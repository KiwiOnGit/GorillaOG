# GorillaOG

GorillaOG is a BepInEx 5 / Harmony client-side mod for the current PC Gorilla Tag client that
restores the look, feel and behavior of the July 18, 2022 build (GorillaTagSJ scene) using
assets extracted from the archived Unity 2019 depot.

## What it restores

**Avatar (2022 skin system)**
- Default skin converted back to the Unity Standard shader with the old `lightfur` texture,
  tinted by the player color exactly like 2022 (`material.color = playerColor`), for you and
  every other player.
- Color `0,0,0` clears the fur texture entirely and leaves a flat, untextured black material
  — the classic "000 removes the fur" trick — rather than a black-tinted fur texture.
- Old `gorillaface` texture, untinted, so eyes/mouth stay visible on black gorillas.
- Old chest badge restored too (ported from the third-party LegacyChestFace mod, including
  its textures): the 2022 build had this as its own `gorillachest` object, which no longer
  exists in the current build -- it's now a second material slot on the rig's default
  `GorillaSkin` (`rig.defaultSkin.chestMaterial`), which is where this is applied instead.
- Mouth flaps and voice-driven eye expressions disabled; gold VIM nametags render white.

**Stump layout**
- Physical computer, MOTD board, code-of-conduct board and the four wall monitors are
  reparented to their old stump positions; a functional cloned wardrobe is placed at the old
  wardrobe spot. A synthetic `OldStump` mesh/collider is built from the extracted stump model
  and texture.

**Atmosphere (old scene RenderSettings)**
- Fog disabled, flat white ambient, realtime directional sun disabled (the 2022 scene was
  fully baked), post-processing behaviours disabled.
- Day/night skybox textures mapped back to the old `sky`, `sunrisesky` and `nightskygood`
  textures every time the day/night manager swaps maps.

**Modern content removal**
- Fist bump / high five / tag particle effects blocked at `TagEffectsLibrary`.
- Elevator (GorillaCorp), rotating message boards, confetti, streamers, fireworks and
  celebration props disabled by name sweep (configurable). Ziplines and rope swings are left
  alone.
- Ambient particles (butterflies, fireflies, dust, pollen, falling leaves, birds) disabled.
- Modern randomized ambient one-shot sounds disabled; friendship bracelet stations hidden.

**Old assets by name matching**
- Textures, audio clips (tap sounds, button press, bonk, canyon taps, ambience loops) and
  static meshes from the depot replace any current asset that still shares the old Unity
  object name — this also covers hit/tag/menu sounds and the loading logo texture where
  names still match.

**Holdables**
- Equipped wearable holdables stay in the hand after grip release (2022 behavior).
- Pressing a thumbstick releases the wearable held in that hand back to its body dock.

Everything is configurable in `BepInEx/config/com.elywright.gorillaog.cfg` after first
launch, including every name-fragment sweep.

## Build and install

The source defaults to the Steam install at
`C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag`.

```powershell
.\Prepare-Assets.ps1 -AssetRipperExport .\OldAssets, .\OldUnityProject
.\Convert-Meshes.ps1 -AssetRipperUnityProject .\OldUnityProject
.\Install.ps1
```

Installed layout:

```text
BepInEx/plugins/GorillaOG/
  GorillaOG.dll
  OldAssets/
    Textures/      Audio/      Models/
```

## Compatibility and scope

The mod does not patch authentication, anti-cheat, matchmaking, ownership, currency, or
report systems. It only changes local presentation, movement tuning and the held/docked
state of your own equipped cosmetics. Gorilla Tag updates may rename methods or assets;
every Harmony patch class is applied in isolation and logged, so a missing target disables
that one feature instead of the whole plugin.

Keep the archived client and extracted assets for personal use. Do not redistribute
Gorilla Tag's copyrighted asset files.
