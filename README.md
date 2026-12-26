# HLML Studio 0.12

An unofficial single-player launcher for **Hard Landing** on Windows x64. Requires .NET Framework 4.8 and your own compatible licensed copy of the game. The launcher applies changes in memory for the current session.

**[Download HLML-Studio-0.12.zip](https://github.com/bobobebra/HLML-Studio/releases/download/v0.12/HLML-Studio-0.12.zip)** · [All releases](https://github.com/bobobebra/HLML-Studio/releases)

## Install and play

1. Close Hard Landing. Download **HLML-Studio-0.12.zip** under release **Assets**. GitHub’s automatic source archives contain documentation only.
2. Right-click the ZIP, choose **Extract All**, and select a new writable folder outside the game directory. Keep all extracted files together.
3. Run **HLML.exe**. Select **Game location** and browse to your own **HardLanding.exe**.
4. Choose **Check installation**. If the check fails, open the log and check the game version before continuing.
5. Choose the features you want and select **Launch modded**. For Response Control, enable **Emergency Services** in the game and try a mainland crash in single-player.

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

## Update or remove

Extract each update into a fresh folder. Keep your old folder until you have saved any custom aircraft and settings. To play without the launcher, exit the game and start HardLanding.exe normally. To remove Studio, save your custom files and delete its folder. The saved game path remains in %LOCALAPPDATA%\HLML\GamePath-0.12.txt. In-game saves and imported artwork persist.

For support, include the game version, feature settings and relevant log lines. Remove private paths and license details before sharing. Never upload the game executable or license files.

## Package verification

SHA-256 for HLML-Studio-0.12.zip

    875CA08BD27F0FA01D694E8E27E548972349EC17D1524964DC9A4F924E1CA20F

Includes Harmony and its license in Harmony-LICENSE.txt. No game files are bundled.


