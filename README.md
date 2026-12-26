# HLML Studio 0.8

An unofficial single-player launcher for **Hard Landing** on Windows x64. Requires .NET Framework 4.8 and your own compatible licensed copy of the game. The launcher applies changes in memory for the current session.

**[Download HLML-Studio-0.8.zip](https://github.com/bobobebra/HLML-Studio/releases/download/v0.8/HLML-Studio-0.8.zip)** · [All releases](https://github.com/bobobebra/HLML-Studio/releases)

## Install and play

1. Close Hard Landing. Download **HLML-Studio-0.8.zip** under release **Assets**. GitHub’s automatic source archives contain documentation only.
2. Right-click the ZIP, choose **Extract All**, and select a new writable folder outside the game directory. Keep all extracted files together.
3. Run **HLML.exe**. Select **Game location** and browse to your own **HardLanding.exe**.
4. Choose **Check installation**. If the check fails, open the log and check the game version before continuing.
5. Choose the features you want and select **Launch modded**. For Response Control, enable **Emergency Services** in the game and try a mainland crash in single-player.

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

## Pedestrians and traffic

Response Control also enables explosion awareness. Active pedestrians can flee from a blast after a short delay that varies by distance and person. The strongest blasts can reach witnesses up to 620 metres away. Approaching civilian drivers slow down or stop for up to 12 simulation seconds. Traffic heading away retains its normal speed logic. The game controls which civilians are simulated. Switch Response Control off and restart to restore normal behavior.

The changes passed isolated tests with both supported game builds on synthetic terrain. In-game behavior still needs confirmation.

## Other features

- **Your Airline** adds sticker and full-sheet imports to the airline editor.
- **Unlimited Speed** adds adjustable throttle beyond 100%.
- **Aircraft Studio** lets you change a donor aircraft’s exterior and import OBJ geometry.

Response Control and Your Airline start enabled. The other features are optional. See the included README.txt for image dimensions, aircraft formats and advanced settings.

## Update or remove

Extract each update into a fresh folder. Keep your old folder until you have saved any custom aircraft and settings. To play without the launcher, exit the game and start HardLanding.exe normally. To remove Studio, save your custom files and delete its folder. The saved game path remains in %LOCALAPPDATA%\HLML\GamePath-0.8.txt. In-game saves and imported artwork persist.

For support, include the game version, feature settings and relevant log lines. Remove private paths and license details before sharing. Never upload the game executable or license files.

## Package verification

SHA-256 for HLML-Studio-0.8.zip

    3500AF237BA3D00C83D680C8BD000A01A2EC03466B8F2492399F3E4491B4F0C1

Includes Harmony and its license in Harmony-LICENSE.txt. No game files are bundled.

