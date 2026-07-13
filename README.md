# GorillaOG

GorillaOG is a BepInEx 5 / Harmony client-side mod for the current PC Gorilla Tag client that
restores the look, feel and behavior of the July 18, 2022 build (GorillaTagSJ scene) using
assets extracted from the archived Unity 2019 depot.

## Added vs. removed, at a glance

**Added back (2022 restoration)**
- Old `lightfur` skin, `gorillaface` plate and chest badge, tinted by player color like 2022.
- Old bark/wood/metal/rock/dirt/canyon/cave textures on the current build's shared atlas
  materials, and old day/night skybox textures.
- The Hunt gamemode, matchmade from the modern Guardian selector entry.
- Sticky held cosmetics (stay in hand after grip release, thumbstick click docks them back).
- 2022 atmosphere: fog off, flat white ambient, no realtime sun, no post-processing.
- Only 2021 launch/early-access vanilla shop cosmetics show on other players.

**Added (new, not a 2022-era feature)**
- Bilinear texture smoothing for modern textures that otherwise render sharp/nearest.
- A live settings menu (desktop GUI, `K`) listing every config value, generated automatically.

**Removed (modern content hidden locally)**
- ITEMS / REDEEM / AUTOMOD computer terminal tabs.
- Elevator, rotating message boards, confetti, streamers, fireworks, celebration props
  (ziplines and rope swings are kept).
- Fist bump / high five / tag particle effects; ambient particles not present in 2022
  (butterflies, fireflies, dust, pollen, falling leaves, birds); modern randomized ambient
  sounds; friendship bracelet stations (visual only -- colliders/scripts untouched).
- Mouth flaps and voice-driven eye animation; gold VIM nametags render white instead.
- Vanilla shop cosmetics released in 2022 or later, on other players only.

**Removed from GorillaOG itself (by explicit request, not restored/kept)**
- The manual weather/time-of-day GUI controls and their F6-F9 hotkeys. The old day/night
  *skybox texture* restoration (automatic, tied to whatever time/weather the game already
  picked) is unrelated and still present -- only the player-facing "change the weather/time
  yourself" controls were removed.
- 2022 movement-value restoration. Movement now always uses the current game's own values,
  untouched.

## What it restores

**Avatar (2022 skin system)**
- Default skin converted back to the Unity Standard shader with the old `lightfur` texture,
  tinted by the player color exactly like 2022 (`material.color = playerColor`), for you and
  every other player. Point-filtered, no anisotropic filtering -- the original is a small
  pixel-art texture, and bilinear/aniso just blurs it.
- Color `0,0,0` swaps in a dedicated, freshly-built material on the game's own live shader
  (`GorillaTag/UberShader`), pure black with no texture bound at all -- the classic "000
  removes the fur" trick -- applied to you and to every other player whose color is detected
  as black, not just locally.
- Old `gorillaface` texture, untinted, so eyes/mouth stay visible on black gorillas.
- Old chest badge restored too (ported from the third-party LegacyChestFace mod, including
  its textures): the 2022 build had this as its own `gorillachest` object, which no longer
  exists in the current build -- it's now a second material slot on the rig's default
  `GorillaSkin` (`rig.defaultSkin.chestMaterial`), which is where this is applied instead.
- Mouth flaps and voice-driven eye expressions disabled; gold VIM nametags render white.
- Note: this restores the *default* skin. If a separate cosmetics mod (e.g. GorillaCosmetics)
  has a custom material equipped, that material occupies the same slot and will visually
  take over -- expected behavior when two mods share one slot, not a bug in either.

**Forest/stump materials**
- Bark, wood, metal, rock, dirt, canyon, cave and pit-ground materials moved from a
  per-material named texture to a shared texture atlas in the current build, which broke
  old-name-based restoration for them (there's no per-material texture name left to match).
  Fixed with an explicit old-material to old-texture mapping (cross-checked against a
  separate community mod's per-atlas-slice index table so entries are confirmed matches, not
  name guesses) that injects the real texture directly and turns off the atlas shader
  keyword. Any atlas material not in that mapping is logged once by name instead of guessed,
  so a future pass can add a confirmed entry. The stump-top texture has no old-side asset
  anywhere in the depot and is deliberately left unmapped.

**Computer terminal**
- The ITEMS, REDEEM and AUTOMOD tabs are hidden from the in-world computer's function list
  (the game's own built-in tab-filtering mechanism, not a patched/removed feature).

**Gamemode**
- The Guardian gamemode-selector entry is relabeled "HUNT" and matchmakes into the old Hunt
  gamemode (`GorillaHuntManager`, `GameModeType.HuntDown`) instead -- that gamemode's code is
  still fully present in the current build, just not exposed in the selector. Guarded at
  runtime: if Hunt somehow isn't registered as a gamemode in a given build, Guardian is left
  untouched instead of matchmaking into something undefined.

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
- Pressing a thumbstick releases the wearable held in that hand back to its body dock. Read
  from every available input source at once (SteamVR_Actions, the game's own resolved
  `ControllerInputPoller` device, and a direct XR node query) rather than picking one and
  hoping it's the one that actually works on a given runtime; a one-time log line reports
  which sources were available on boot.

**Remote cosmetics era filter**
- Other players' vanilla shop cosmetics released in 2022 or later are hidden locally, using
  the game's own built-in "legacy V1" catalog table to tell which items shipped in the 2021
  launch/early-access catalog. Your own cosmetics are never affected regardless of this
  setting.

**Settings menu**
- The desktop GUI (`K`) lists every `ConfigEntry` this plugin defines -- generated from
  BepInEx's own config file, not a hand-maintained list -- so every value above is editable
  live, and any new option added later shows up automatically with no extra UI code.

**Texture smoothing**
- Every loaded texture's filter mode is set to Bilinear once at boot (`F10` to re-run on
  demand), smoothing modern textures that otherwise render sharp/nearest. Runs before old-asset
  restoration, so restored legacy textures still end up point-filtered afterward rather than
  blurred. Built directly into this plugin rather than shipped as a separate mod, so
  initialization order against the rest of this plugin's own texture work is guaranteed.

Everything is configurable in `BepInEx/config/com.elywright.gorillaog.cfg` after first
launch, including every name-fragment sweep, or live from the in-game settings menu above.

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

The mod does not patch authentication, anti-cheat, matchmaking, ownership, currency,
movement values, or report systems. It only changes local presentation and the held/docked
state of your own equipped cosmetics. Gorilla Tag updates may rename methods or assets;
every Harmony patch class is applied in isolation and logged, so a missing target disables
that one feature instead of the whole plugin.

Keep the archived client and extracted assets for personal use. Do not redistribute
Gorilla Tag's copyrighted asset files.

## License

GorillaOG is licensed under the **GNU General Public License v3.0** (see `LICENSE`). The
legacy-texture atlas restoration approach (splicing old textures onto the current build's
shared `Texture2DArray` atlases) is adapted from
[GorillaTextureLoader](https://git.crafterbot.com/Crafterbot/GorillaTextureLoader) by
Crafterbot, itself GPL-3.0, which is why the whole project carries that license forward.

## Disclaimer

This product is not affiliated with Another Axiom Inc. or its videogames Gorilla Tag and
Orion Drift and is not endorsed or otherwise sponsored by Another Axiom. Portions of the
materials contained herein are property of Another Axiom. ©2021 Another Axiom Inc
