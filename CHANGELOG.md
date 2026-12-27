# Changelog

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
