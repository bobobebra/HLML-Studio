# HLML Studio 0.12.4

An unofficial single-player launcher for **Hard Landing**. Requires Windows x64, .NET Framework 4.8 and your own compatible licensed copy of the game. HLML applies changes in memory for the current session.

**[Download HLML-Studio-0.12.4.zip](https://github.com/bobobebra/HLML-Studio/releases/download/v0.12.4/HLML-Studio-0.12.4.zip)** · [Changelog](CHANGELOG.md) · [All releases](https://github.com/bobobebra/HLML-Studio/releases)

Version 0.12.4 adds clipboard export for crash reports and includes the sustained fire overhaul from 0.12.3.

## Install and play

1. Close Hard Landing and HLML. Download **HLML-Studio-0.12.4.zip** from the release **Assets**. Choose the player ZIP for the ready-to-run launcher.
2. Right-click the ZIP, select **Extract All** and choose a new writable folder outside the game directory. Keep all extracted files together.
3. Open **HLML.exe** from the extracted folder. If the launcher has not already linked your game, choose **Game location** and select your installed **HardLanding.exe**.
4. Choose **Check installation** to check compatibility and compile the shaders without starting gameplay. If the check fails, choose **Open log** and confirm the selected game build is supported.
5. Choose the features you want, then select **Launch modded**. To see the flame changes, keep **Enhanced Explosions** enabled and look at sustained fires after the initial blast. For Response Control, enable **Emergency Services** in the game and try a mainland crash in single-player.

## Upgrade from 0.12.2 or 0.12.3

Extract the new ZIP into a separate folder. Keep your previous folder as a backup. Launch the new **HLML.exe** and confirm the menu displays **0.12.4**. The launcher can reuse your previous game location.

To keep your custom settings, close both launchers and copy **Studio.ini** and **Mods/ResponseControl.ini** from the old folder to the matching locations in the new one. To keep a custom aircraft, open the old **Aircraft/Active.hlplane** in Aircraft Studio and choose **Save and return**. Copying Studio.ini also preserves your previous quality setting. To use High, open **Enhanced Explosions → Configure → Volumetric smoke and fire** and select **High**.

## Copy a crash report

Leave **Copy crash report** checked in Studio and launch modded single-player. On the results screen or in the flight file, click **JSON** to switch to **Text** or click **Text** to switch back. Select **Copy all details**, wait for the copied confirmation, then paste into a file or editor. Choose **Retry copy** if the clipboard is busy.

The export includes available report facts, aircraft and flight information, accident analysis, occupant and rescue details, events, cockpit transcripts, spoken lines, news and recorded black-box samples. JSON uses the `hlml.flight.v1` schema. The `blackBox` array uses 3,000 steps per second and includes elapsed seconds when the first save is available. The game may have no recordings for some sections. Audio is excluded. Review the text before sharing.

## Enhanced Explosions

**High volumetric smoke and fire is enabled by default.** Sustained flames follow the fire source and bend with the wind. Large crashes now have an expanding fireball that cools into smoke. Smoke emission is spread over time to reduce visible pulses. Damage and flight physics are unchanged.

Choose **Enhanced Explosions → Configure → Volumetric smoke and fire**. High uses up to 15 samples per ray, Balanced uses 9 and Fast uses 6. If large crashes reduce your frame rate, try Balanced first. Off keeps the extra explosion particles with original shading. Disable Enhanced Explosions to restore the stock effect. Save and restart the game.

The launcher compiles its shader extension against your installed game in memory. Individual volumes share the particle sorting pass, so overlapping smoke can still show seams. In Studio.log look for Fire volumes and replacements bound to check the rendering path.

## Response Control

Select **Configure** beside Response Control, change the settings, then choose **Save and return**. Restart the game for changes to take effect.

| Default | Requested response |
| --- | --- |
| Ground units | 50 fire vehicles, 50 ambulances, 50 police vehicles |
| Air support | At least 4 rescue helicopters on eligible plans |
| Road approaches | Up to 4, depending on the map |
| Departure spacing | 1.5 seconds per approach, with an occupied-start check |

The launcher holds reinforcements while another vehicle is within 16 metres of the starting point. Large fleets can take several minutes to arrive. Reduce counts if performance drops.

**Checking dispatch** — Choose **Open log** after a crash. The Dispatch search line shows whether crews used roads or clear terrain. Road dispatch shows the number of entries used. Each Approach line reports its fire vehicle count. The planner prioritizes connected road entries and can use separated clear terrain if no suitable road is available. If no path is safe, vehicles retain their original routes. Roads can merge and a town may have only one usable approach.

## Smarter NPC AI

This switch is independent of Response Control. Pedestrians can flee nearby blasts, and approaching drivers can slow down or stop. Configure the detection ranges and alert duration separately. The game controls which civilians are simulated.

## Aircraft Studio and Unlimited Speed

Aircraft Studio accepts .hlplane and Wavefront OBJ files. Keep the referenced MTL and its PNG, JPEG or BMP diffuse maps with the OBJ. Apply texture overrides the material maps. Images are sampled into vertex colors, so fine text can blur. The included Aurora LX sample uses the A320 slot. Use the built-in game editor for stock liveries.

Unlimited Speed lets you adjust throttle beyond 100%. Aircraft Studio and Unlimited Speed start off. Response Control, Smarter NPC AI and Enhanced Explosions start on.

## Play original or remove HLML

To play without the launcher, exit the game and start HardLanding.exe normally. To remove Studio, save your custom files and delete its folder. The saved game path remains in %LOCALAPPDATA%\HLML\GamePath-0.12.4.txt. In-game saves and imported artwork persist.

For support, include the game version, feature settings and relevant log lines. Remove private paths and license details before sharing. Never upload the game executable or license files.

## Build from source

[Download the 0.12.4 source bundle](https://github.com/bobobebra/HLML-Studio/releases/download/v0.12.4/HLML-Studio-0.12.4-Source.zip) or clone this repository. The v0.12.4 tag includes the source and offline checks.

On Windows x64 with .NET Framework 4.8 and PowerShell 7, open PowerShell in the extracted project folder and run the following command.

~~~powershell
& .\Source\Build.ps1
~~~

The build creates HLML.exe in the project folder. [BUILD.txt](BUILD.txt) covers offline tests and packaging. The project includes the Harmony binary and [its license](Harmony-LICENSE.txt). Game files are excluded.

The source defaults to Kestrel. To match the player release, open Aurora-LX.hlplane in Aircraft Studio, leave Custom aircraft unchecked and select Save and return.

## Package verification

SHA-256 for HLML-Studio-0.12.4.zip

    792EA1BD11648DB347E3FE5E98E4C45B857C8AC60D79938CA9B056CC43D4DD2C

Includes Harmony and its license in Harmony-LICENSE.txt. No game files are bundled.
