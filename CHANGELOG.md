# Changelog

## 0.14 · GPU fire and volumetric effects

- Volumetric fire, smoke and explosions with configurable graphics presets. High is the default.
- High and Ultra use a shared Direct3D 11 fluid simulation for wreckage, engine and fuel fires. Flame bases are rounded and attached to live fire sources.
- Larger fireballs, stronger flash lighting, amber fuel fires and darker fuel smoke.
- Includes the 0.13 development series. Removed orbiting satellite flames and switched fuel beds from blue to amber.

## 0.13 · Volumetric fire, cinematic explosions and graphics presets (source candidate)

- Replaced native wreck and tree flame cards with custom volumetric ray-marched fire. New kernels cover wreck/structure fires, aircraft engine fires, burning fuel pools, tree/vegetation crown fires, burning debris, explosion fireballs and long-lived dispersing smoke.
- Reworked flame movement with buoyant 3D turbulence and domain warping instead of scrolling flame patterns. Aircraft engine fires use compact, boiling, sooty shapes rather than a long smooth exhaust jet.
- Added persistent wreckage fires with satellite fire beds, long-lived smoke columns and game-fire linking so they fade after firefighting clears the wreck.
- Added realistic burning fuel pools for lit game spills and ground fires, including wind lean, blue-base/yellow-orange flame sheets, soot and pool lighting.
- Added cinematic explosions: ignition flash core, fast expanding rolling fireball, soot shell, ground dust shock ring, secondary explosions and heavy-core momentum, gravity, buoyancy, drag and wind physics. Air bursts skip the ground ring.
- Added burning debris envelopes and ember fans on the game's own flying chunks, with extended smoke trails.
- Extended smoke trail emission and lifetime substantially while preserving stock smoke puffs and stock `PPuff` shading for particles outside the new volumes. When a scene exceeds the volume budget, native flame cards are kept as a fallback so no fire disappears.
- Added atmospheric dispersion, forward light scattering and short volumetric light-march self-shadowing in smoke; soot self-absorption and self-shadowing in fire.
- Replaced native fire lights with prioritised dynamic fire, explosion, fuel-pool, burning-debris and tree lights that illuminate terrain, objects and smoke in daylight and at night.
- Added screen-space heat distortion in the normal-camera post pass using depth rejection, local-light heat markers and subtle colour separation. News/security/phone camera modes retain stock output.
- Added graphics presets: Off, Performance, Balanced, High (default), Ultra and Custom with configurable ray samples, self-shadow samples, volume budget, heat distortion, light boost, smoke persistence, burning debris, fire detail and smoke detail. Legacy `VolumeQuality` values migrate automatically.
- Added adaptive performance scaling that reduces visual shader tier or volume budget when smoothed frame time stays high, without changing gameplay.
- Kept crash report export, Response Control, Smarter NPC AI, Unlimited Speed, Aircraft Studio and all 0.12.4 source/check flows.
- Earlier development builds were tested on Linux. See the 0.14 notes for Windows checks.

## [0.12.4](https://github.com/bobobebra/HLML-Studio/releases/tag/v0.12.4) · Crash report export and sustained fires

- Added **Copy crash report**, enabled by default for single-player. On the results screen or in the flight file, choose JSON or Text and click **Copy all details**.
- Export available flight recorder samples, cockpit transcripts, spoken lines, events, crash analysis, occupant and rescue details, and news. Review the clipboard contents before sharing.
- Included the 0.12.3 fire overhaul. Wreck fires have a wider base and slower movement. The mod suppresses overlapping flames, restores native tree flame rendering and retains the smoke settings.

Offline checks passed, including a simulated export with 20,000 samples and GPU tests at all three quality levels. In-game button placement and fire appearance still need confirmation.

## [0.12.2](https://github.com/bobobebra/HLML-Studio/releases/tag/v0.12.2) · Cinematic fire and explosions

- Widened sustained fires and slowed flame motion. Direction and height changes are smoothed while the base tracks the wreckage.
- Enlarged the initial fireball and kept its outer flames hot longer.
- Shortened the extra smoke trails and added warm, depth-based light to visible surfaces near fires. This effect does not cast shadows.

High quality remains the default. Offline compatibility checks and DirectX 11 shader tests passed at all three quality levels. In-game appearance and performance still need confirmation.

## [0.12.1](https://github.com/bobobebra/HLML-Studio/releases/tag/v0.12.1) · Sustained fire polish

- Fixed a jitter issue where small wind changes could make the entire flame pattern jump as a flight progressed.
- Broadened the base of sustained flames, varied their height by source and let the tips flicker independently.
- Softened the transition into smoke. The main explosion, overhead smoke and damage model are unchanged.

High volumetric quality remains the default. A 60-frame offscreen DirectX 11 comparison showed a steadier flame base under changing wind. In-game appearance and performance still need confirmation.

## [0.12](https://github.com/bobobebra/HLML-Studio/releases/tag/v0.12) · Fire and smoke rework

- Added continuous flames anchored to burning wreckage and expanding fireballs that cool into smoke.
- Spread smoke emission over time and added adjustable volumetric quality, with High enabled by default.
- Added a separate Smarter NPC AI switch and textured aircraft support. Removed the duplicate airline editor.

## [0.8](https://github.com/bobobebra/HLML-Studio/releases/tag/v0.8) · Dispatch and civilian reactions

- Improved road selection for emergency vehicles and added clear-ground fallback approaches.
- Added delayed pedestrian flight and driver slowdown near explosions.

## [0.7](https://github.com/bobobebra/HLML-Studio/releases/tag/v0.7) · Response Control

- Added configurable ground crews, rescue helicopters, multiple road approaches and occupied-start checks.
