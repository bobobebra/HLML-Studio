# HLML Studio 0.14

An unofficial single-player launcher for **Hard Landing**. Requires Windows x64, .NET Framework 4.8 and your own compatible licensed copy of the game. HLML applies changes in memory for the current session.

[Download the player ZIP](https://github.com/bobobebra/HLML-Studio/releases/download/v0.14/HLML-Studio-0.14.zip) · [Release notes](https://github.com/bobobebra/HLML-Studio/releases/tag/v0.14)

High and Ultra use a shared GPU fluid grid. Aircraft mesh collisions are not simulated.

 Build with `Source\Build.ps1` or see [BUILD.txt](BUILD.txt). Changelog: [CHANGELOG.md](CHANGELOG.md).

Version 0.14 is a volumetric fire and smoke overhaul: persistent wreckage fires, spreading fuel pools, physically moving explosions, secondary blasts, burning debris, long dispersing smoke trails, dynamic fire lighting, heat distortion, and configurable graphics presets. Existing 0.12.4 features (crash report export, Response Control, Smarter NPC AI, Unlimited Speed, Aircraft Studio and offline checks) remain included.

## Install and play

1. Close Hard Landing and HLML. Extract a fresh 0.14 build into a new writable folder outside the game directory. Keep all files together.
2. Open **HLML.exe** from the extracted folder. If the launcher has not already linked your game, choose **Game location** and select your installed **HardLanding.exe**.
3. Choose **Check installation** to check compatibility and compile the fire and post-processing shaders without starting gameplay. If the check fails, choose **Open log** and confirm the selected game build is supported.
4. Choose the features you want, then select **Launch modded**. Keep **Enhanced Explosions** enabled to see volumetric fire, fire lighting, heat haze and long-lived smoke.

## Upgrade from 0.12.4

Extract the new ZIP into a separate folder and keep your previous folder as a backup. Launch the new **HLML.exe** and confirm the menu displays **0.14**. The launcher looks for the previous saved game path (`GamePath-0.12.4.txt` is migrated to `GamePath-0.13.txt`).

To keep custom settings, close both launchers and copy **Studio.ini** and **Mods/ResponseControl.ini** to the matching locations in the new folder. A 0.12.x `VolumeQuality` value migrates automatically: `0` → Off, `1` → Performance, `2` → Balanced, `3` → High. New keys stored by 0.14 are `QualityPreset`, `RaySteps`, `ShadowSteps`, `Distortion`, `LightBoost`, `SmokeLife`, `Debris`, `VolumetricShadows`, `AdaptiveQuality`, `MaxVolumes`, `FireDetail` and `SmokeDetail`.

## Enhanced Explosions and Fire

**High is the default.** Open **Enhanced Explosions → Configure** to choose a preset and tune individual settings. Changes take effect after **Save and return** and restarting the game.

| Preset | Ray samples | Self-shadow taps | Volume budget | Intended use |
| --- | --- | --- | --- | --- |
| Off / Original shading | — | — | — | Volumetric volumes, custom lighting and heat post off; extra explosion particles remain |
| Performance | 5 | 1 | 48 | Integrated GPUs and high frame-rate play |
| Balanced | 8 | 2 | 80 | Laptop GPUs; limited self-shadowing |
| **High** (default) | 12 | 3 | 128 | Cinematic fire, smoke, lighting and heat haze; tuned for RTX 5060-class GPUs |
| Ultra | 18 | 4 | 176 | High-end GPUs and screenshots |
| Custom | 4–24 | 0–5 | 16–192 | Override ray, shadow, haze, light, smoke, debris and volume budgets |

What 0.14 renders:

- **Genuine volumetric fire and smoke** — custom vertex/pixel stages ray-march 3D density and emission fields instead of camera-facing flame cards. Existing stock smoke and small particles keep the original `PPuff` shading.
- **Natural fire behaviour** — buoyant, domain-warped 3D turbulence replaces scrolling flame patterns. Wreck, structure, aircraft engine, fuel-pool and tree/vegetation fires use separate kernels; aircraft engines no longer stretch into a smooth exhaust jet.
- **Massive persistent wreckage fires** — attached flames follow live sources and produce long-lived smoke columns. The flames fade when firefighting clears the wreck.
- **Burning fuel pools** — lit game fuel spills render as flat, wind-leaning amber and orange pool fires with soot, smoke and light before and after the game turns them into ground fires.
- **Cinematic explosions** — ignition flash core, fast-expanding rolling fireball, soot shell, cooling smoke, ground dust/shock wave. Large blasts schedule chain secondary pops.
- **Explosion physics** — blast centres inherit platform momentum and are integrated with drag, heavy-core gravity, buoyancy and wind. Air bursts do not receive ground shock rings.
- **Independently burning debris** — burning chunks thrown by the game carry volumetric flame envelopes, ember fans and extended smoke trails as they fly, bounce, tumble and smoulder briefly after landing.
- **Long smoke trails** — explosion and fire smoke persists far longer, disperses with wind, thins with expansion and drifts as volumetric columns. Stock smoke-puff shading is preserved; new explosion and fire smoke puffs use much longer lifetimes.
- **Atmospheric scattering and self-shadowing** — smoke volumes use density-dependent extinction, sun forward-scattering, sky ambient, local fire lighting and short light-march taps. Fire volumes use soot absorption and self-shadowing toward the light.
- **Dynamic lighting** — the twelve local-light slots are reprioritised for fire, explosion, pool, debris and tree lights. Fire and explosion light now illuminates terrain, objects and smoke in daylight as well as at night, and flashes fade with the blast.
- **Heat distortion** — the normal-camera post pass refracts scene pixels in rising air over fire and explosions using the local-light heat markers and depth rejection, with subtle chromatic separation. Security/phone/news cameras keep their stock look.
- **Glowing embers** — sparks, embers and glowing fragments are emitted with gravity, drag, wind and long lifetimes, budgeted by the Embers setting.

The shaders compile in memory against your installed game (`shaders.hlsl` is read from the game assembly bytes already loaded by HLML; no game files are bundled or replaced). `Check installation` compiles every preset variant and the heat post shader. In `Studio.log` look for `Volume | compiled ...`, `Volume | HLVolumeVS and HLVolumePS bound to particle pass`, `Fire volumes | ... custom volumes submitted`, `Explosion | seeded ...` and `FX | blasts=...`. If shader creation fails, HLML retains native particle visuals and logs the reason.

### Settings and performance

- **Particle density / Smoke volume / Ember count** scale explosion dust, native smoke puffs and embers.
- **Smoke persistence** scales lifetimes and smoke-column duration (50–250%).
- **Burning debris** scales ember bursts and burning/smouldering chunk trails.
- **Heat distortion**, **Fire light**, **Fire detail**, **Smoke detail**, **Self-shadow samples**, **Fire volume budget** and **Ray samples** are available for Custom tuning.
- **Volumetric self-shadowing** disables the light-march taps while keeping depth-clipped volumes.
- **Native flame fallback** — if a scene has more game fire/tree sources than the active volume budget (for example a large forest fire at Performance), HLML keeps the game's native flame cards for those sources and spends the custom volume budget on blasts, pools, wrecks, debris and smoke instead of letting any fire disappear.
- **Adaptive performance** watches smoothed frame time. If it stays above about 20 ms, it drops one shader tier (for example High → Balanced → Performance) or trims the volume budget; it recovers only after sustained fast frames. It never changes gameplay, blast damage or flight physics.
- Preset shaders are compiled as separate variants so performance tiers use cheaper loop bounds. The fire simulation runs on the main frame update with preallocated state and no per-frame managed collections; reflection bindings are cached. The RTX 5060 default is High at 12 ray samples, 3 shadow taps and 128 volumes; try Balanced or Performance if a very large forest fire drops frames. Actual GPU timing on a Windows/NVIDIA machine is still required and is listed in the verification notes.

## Response Control

Select **Configure** beside Response Control, change the settings, then choose **Save and return**. Restart the game for changes to take effect.

| Default | Requested response |
| --- | --- |
| Ground units | 50 fire vehicles, 50 ambulances, 50 police vehicles |
| Air support | At least 4 rescue helicopters on eligible plans |
| Road approaches | Up to 4, depending on the map |
| Departure spacing | 1.5 seconds per approach, with an occupied-start check |

The launcher holds reinforcements while another vehicle is within 16 metres of the starting point. Large fleets can take several minutes to arrive. Reduce counts if performance drops. **Checking dispatch** — choose **Open log** after a crash; the Dispatch and Approach lines show selected road entries and fire vehicle counts. If no safe road path exists, vehicles retain their original routes.

## Smarter NPC AI

This switch is independent of Response Control. Pedestrians can flee nearby blasts, and approaching drivers can slow down or stop. Configure the detection ranges and alert duration separately. The game controls which civilians are simulated.

## Unlimited Speed

Unlimited Speed lets you adjust throttle beyond 100% by a configurable percentage per second. Enable it only in single-player fixed-wing flights; helicopters, automatic thrust, reverse and online modes are excluded. Normal throttle, drag, structural damage and failures remain under the game's control.

## Aircraft Studio

Aircraft Studio accepts `.hlplane` and Wavefront OBJ files. Keep the referenced MTL and its PNG, JPEG or BMP diffuse maps with the OBJ. Apply texture overrides the material maps. Images are sampled into vertex colors, so fine text can blur. The included Aurora LX sample uses the A320 slot. Use the built-in game editor for stock liveries. Aircraft Studio and Unlimited Speed start off. Response Control, Smarter NPC AI and Enhanced Explosions start on.

## Copy a crash report

Leave **Copy crash report** checked in Studio and launch modded single-player. On the results screen or in the flight file, click **JSON** to switch to **Text** or click **Text** to switch back. Select **Copy all details**, wait for the copied confirmation, then paste into a file or editor. JSON uses the `hlml.flight.v1` schema and the black box array uses 3,000 steps per second. Audio is excluded. Review the text before sharing.

## Play original or remove HLML

To play without the launcher, exit the game and start HardLanding.exe normally. To remove Studio, save your custom files and delete its folder. The saved game path remains in `%LOCALAPPDATA%\HLML\GamePath-0.13.txt`. In-game saves and imported artwork persist.

For support, include the game version, feature settings and relevant log lines. Remove private paths and license details before sharing. Never upload the game executable or license files.

## Build and verify from source

On Windows x64 with .NET Framework 4.8 and PowerShell 7:

```powershell
& .\Source\Build.ps1
& .\Test-HLML.ps1 -SourceRoot $PWD.Path -Stage (Join-Path (Split-Path $PWD.Path) ([guid]::NewGuid().ToString('N')))
```

The build creates `HLML.exe` in the project folder. `Test-HLML.ps1` builds and runs the synthetic checks, preview/export checks, and optional game compatibility check (`-GameExe`). See [BUILD.txt](BUILD.txt). Windows checks covered shader compilation, GPU readback and moving fire sources.

## Package integrity and licensing

- Hard Landing and its assets remain the property of their respective rights holders. No game executable, `shaders.hlsl`, `shaders.bin`, `land.bin` or recovered game source is bundled. `Source/Volume.hlsl` and `Source/Post.hlsl` are HLML's own shader extensions compiled against the loaded game shader at runtime.
- `0Harmony.dll` is Harmony (MIT); keep `Harmony-LICENSE.txt` with it.
- Never publish a release ZIP without approval; verify the final archive manifest before sharing.
