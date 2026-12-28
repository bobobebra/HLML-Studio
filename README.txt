HLML STUDIO  /  0.14
Standalone Windows x64 launcher for Hard Landing · unofficial single-player preview

0.14 | Volumetric fire and smoke overhaul. Open Enhanced Explosions > Configure to choose a graphics preset. High is the default. Save and return, then restart the game.

QUICK START

1. Extract the complete ZIP into a writable folder of its own. Leave Hard Landing in its original folder. No files need to be installed in the game directory.
2. Open HLML.exe, choose Game location and select your existing licensed HardLanding.exe. The launcher checks compatibility and remembers only the location in %LOCALAPPDATA%\HLML\GamePath-0.13.txt on this PC.
3. Check installation inspects the saved configuration and hook locations without starting the game. Close any running game before launching a new session.
4. Turn on the features you want and choose Launch modded. Response Control, Enhanced Explosions and Smarter NPC AI start on. Each has its own switch. Use the game's own airline editor for stock aircraft. Unlimited Speed and Aircraft Studio start off.
5. Exit the game before changing launcher switches. Play original runs the game normally. Runtime hooks last only for that game session. The game's own saves and imported artwork persist.

ENHANCED EXPLOSIONS AND FIRE

Open Enhanced Explosions > Configure. Pick a graphics preset: Off, Performance, Balanced, High, Ultra or Custom. Choose Save and return, then Launch modded. Restart the game after changing settings. The extra vertex and pixel shaders run on the existing DirectX 11 particle pass and the normal-camera post pass. They compile in memory against your installed game. No replacement game files or downloaded shader packs are needed.

High is the default for fresh installs: 12 ray samples, 3 self-shadow taps and up to 128 custom volumes. Performance uses 5 / 1 / 48. Balanced uses 8 / 2 / 80. Ultra uses 18 / 4 / 176. Custom exposes ray samples 4-24, shadow samples 0-5, volume budget 16-192, heat distortion, fire light, smoke persistence, burning debris, fire detail, smoke detail and self-shadowing. Particle density, smoke volume and ember count are also adjustable. Older Studio.ini files migrate automatically: VolumeQuality 0, 1, 2, 3 become Off, Performance, Balanced, High. Turning Enhanced Explosions off disables all extra effects. Preset Off keeps the original shading and lighting while retaining extra explosion particles.

Volumetric fire replaces the game's wreck and tree flame cards. Wreck and structure fires form wide, turbulent, soot-absorbing flames with multiple tongues. Aircraft engine fires are compact and boiling instead of a smooth exhaust jet. Tree and vegetation fires fill the crown with broken flame tongues and gaps. Burning fuel pools use low, wind-leaning sheet flames with an amber base, orange body and heavy soot. Each fire type is depth-clipped and ray-marched in 3D, not drawn as a flat camera-facing sprite. The game remains the authority on which fires exist, how much fuel burns and when crews extinguish them.

Stationary impacts can leave short ground fires and keep emitting smoke for tens of seconds. The volume fades when overlapping game fires are cleared. Lit fuel spills become burning pools before and after the game converts them into ground fires. Burning chunks thrown by the game carry their own flame envelopes and ember trails.

Explosions use a short white-hot ignition core, a fast-expanding rolling fireball, dark soot shell and cooling smoke. Big blasts schedule delayed secondary pops. Blast centres inherit velocity, then follow momentum, heavy-core gravity, buoyancy, drag and wind. Air bursts rise without a ground shock ring; surface bursts spread a dust ring. This changes appearance only, not blast damage, debris physics, flight or dispatch.

Smoke preserves the game's original smoke particles for existing smoke, spray and dust. Explosion and fire smoke trails last much longer than before and also emit large volumetric smoke columns that move with wind, expand and thin with age. Scattering includes sun forward-scatter, sky ambient, local fire lighting and light-march self-shadowing. Fire volumes absorb light toward the sun/key light and are self-shadowed along the view ray. Finer smoke particles keep the original shader.

Dynamic fire and explosion lighting uses the game's twelve local-light slots. Low-value decorative lights are replaced first, while cockpit and landing lights keep reserved slots. Fire, pool, debris, tree and explosion lights illuminate nearby terrain, aircraft, buildings and smoke in daylight as well as at night. Explosion flashes fade with the fireball. Fire volume heat markers drive screen-space heat distortion in the normal camera, with depth rejection so foreground objects stay sharp; security, phone and TV cameras keep their stock image.

If a scene has more game fire or tree sources than the active volume budget, HLML keeps the original flame cards for those sources and uses the custom budget for explosions, pools, wreck fires, debris and smoke, so no fire disappears. Adaptive performance watches smoothed frame time after the first dozen frames. If it stays above about 20 ms, it lowers the shader tier or volume budget and logs Adaptive quality. Fast frames can restore it. It never changes gameplay. Default High targets an NVIDIA RTX 5060 at 1080p-1440p; use Balanced or Performance for very large forest fires or slower GPUs. Volumetric self-shadowing can be switched off in Custom without disabling the fire.

Check installation compiles every shader variant plus the heat post shader. During play look in Studio.log for "Volume | compiled", "Volume | HLVolumeVS and HLVolumePS bound to particle pass", "Fire volumes | ... custom volumes submitted", "Explosion | seeded" and "FX | blasts=...". If shader creation fails, the game's native particle visuals are retained and the reason is logged. A positive log count confirms emission, not final picture quality. Open log shows Studio.log or BuildCheck.log. Check installation cannot verify in-game appearance, frame rate or NVIDIA driver behaviour.

RESPONSE CONTROL

Choose Configure beside Response Control. Enable Emergency Services in the game and use a single-player mainland crash. The included preset requests 50 fire vehicles, 50 ambulances, 50 police vehicles and at least four rescue helicopters. Routes, valid parking and the emergency type determine the actual response. The original planner handles island, sea, foot-only, standby and online scenarios.

The launcher keeps airport vehicles at their stations. For outside responders it selects up to four widely separated road entry points on the incident map. The game computes routes to its existing parking spots. Fire engines are balanced across reachable approaches, followed by ambulances and police. If no connected road entry is found, the planner searches for separate clear terrain entries. If a route cannot be assigned, the unit keeps its native path. Roads may merge, and a town can have fewer usable entries than requested.

Each approach has its own queue. The first vehicles start at separated road positions along their paths. By default another vehicle on that approach is released every 1.5 seconds at the earliest. If a ground unit is within 16 metres of a starting point, the next reinforcement waits for it to clear. This also applies when two roads overlap or only one entry is available. The gate prevents overlapping starts. Normal vehicle driving and congestion after departure remain under the game's control.

Road approaches accepts 0 through 8. Zero keeps native routes. Rescue helicopters sets a minimum for eligible crashes. Zero leaves the game in control of their number. Helicopter departures are staggered by at least two seconds and the game chooses landing or hovering positions. The wait multiplier and initial wait limit apply before queues. Immediate dispatch clears the base delay and road gap. The occupied-start check still applies.

Use Save and return, then restart the game. Previous settings go to Backups. To reuse an earlier five-field preset, copy its values into the editor or load the old INI under Mods\ResponseControl.ini while the launcher is closed. Earlier presets inherit the new helicopter, road and gap defaults. Extreme vehicle counts can stall the simulation. The game stores vehicle IDs as signed 16-bit values.

Open log after a crash. Road dispatch and Approach show selected entries and how fire engines were split. Plan built counts planned units. Fleet tracks active vehicles and helicopters. Vehicle render shows accepted bodies and available drawing slots. A nearby convoy should report a positive requested count and missing=0. Only an in-game check can confirm the picture and traffic movement.

SMARTER NPC AI

This switch works independently of Response Control and Enhanced Explosions. In single-player, active pedestrians can flee the nearest audible blast with an individual reaction delay. Drivers approaching danger slow or stop. Departing drivers keep normal speed logic. The game decides which civilians to simulate.

Configure controls maximum pedestrian range (620 metres by default), driver range (340 metres) and alert duration (12 seconds). Smaller blasts have shorter ranges. Set a range to zero to disable that extra reaction. The timer controls new reactions and traffic slowdown. The game finishes pedestrian escape animations. Original game behavior remains available with the mod off.

Use Save and return before launching. Share ZIP includes the selected switches and tuning. Restart the game for changes to take effect.

UNLIMITED SPEED

Turn on Unlimited Speed and open Configure. Enter how many percentage points of thrust to add per second above full throttle. With the default 100, holding full throttle for two more seconds requests 300%. Set a smaller number for finer control. Enable the feature only in single-player fixed-wing flights.

Use the game's normal keyboard throttle controls. Hold Page Up or + beyond full power with both throttles together. Release to hold. Hold Page Down or - to reduce the boost, then continue normally. Above 100% the flight HUD throttle label shows a number. For a quick check, watch the label increase, release and then reduce it. The game still models drag, structural damage and engine failures. The mod provides extra forward force using the running engine's peak thrust during the boost. It does not set an airspeed. Numbers are finite and extreme settings can break the aircraft or destabilize physics. Helicopters, automatic thrust, reverse and online modes are excluded. Changing aircraft or leaving full throttle clears the extra thrust.

COPY A CRASH REPORT

Leave Copy crash report checked in Studio and launch modded single-player. On the results screen or in the flight file, click JSON to switch to Text or click Text to switch back. Select Copy all details, wait for the copied confirmation, then paste into a file or editor. JSON uses the hlml.flight.v1 schema. The blackBox array uses 3,000 steps per second and includes elapsed seconds when the first save is available. The game may have no recordings for some sections. Audio is excluded. Review the text before sharing.

GAME BUILDS

Check installation reads game metadata without running the game. It checks compatibility only. The 24-aircraft EXE is unsigned. Launch modded asks you to trust that exact build for the current session. Check the displayed path and source before choosing Yes. This permits .NET to load that file even when Windows has marked it as downloaded. No is the default and cancels launch. The loader keeps the download mark and leaves Windows security settings unchanged. Your earlier game selection is kept separately. Select Game location to switch between compatible releases.

WHAT IS INCLUDED

The launcher requires .NET Framework 4.8 and the supported Windows build of Hard Landing. It uses Harmony 2.3.6. No game executable, game assets, license key, activation installer, graphics injector or ReShade installation is included. Normal game licensing still applies. Select the actual game EXE, not a shortcut. HLML 0.14 recognizes two exact builds. Check installation reports the build fingerprint and the number of aircraft slots in BuildCheck.log. Other builds need a new compatibility pass. The launcher does not update, patch or replace the EXE on disk. HLML's own fire and post shader extensions are compiled in memory against the game's loaded shader source; no game shader files are shipped in the ZIP.

AIRCRAFT

Open aircraft accepts an HLML .hlplane file or a Wavefront OBJ. Keep the referenced MTL beside the OBJ. Without an mtllib entry the importer tries the same filename with an .mtl extension. Use the angle button to switch between three centered mesh views. The preview approximates shading and centers the model, so position offsets and overall scale relative to the donor must be checked in game. The donor mesh is not included in the editor.

The updated game has 24 donor slots, including A319 and A350-900. The earlier game supports the first 22 slots through 787-9. One custom model is active at a time. The slot determines the aircraft systems, cockpit and cabin, animation rig, collisions and crash simulation. A custom model does not add an independent flight or damage model or expand the native slot count. Choose a close match. Other game pages may still use the original name. If the short menu label does not fit, use a short first word.

Replace exterior     Exchange the outer triangle list. The stock interior, gear and separately drawn components can show through. Replacement faces follow nearby donor joints. Moving parts, doors, windows and breakage may not line up exactly.
Attach to original   Keep the exterior and add the supplied mesh. For a small accessory, turn fit off and use metre units.
Reshape original     Change the donor exterior dimensions without importing geometry. The original mesh appears only in game. Use small adjustments to reduce mismatch.

Import coordinates are Y up and nose towards positive Z, with X across the wings. Fit uses the donor body length and centers X and Z. Y=0 should be the body centerline. Without fit, the original origin is used. X/Y/Z offsets are metres. Sweep moves the tips aft and rise bends them upward. Offsets and dimensions affect the visible exterior only.

Supported OBJ records include v, vt, vn, usemtl and f, including negative face references and triangle fans for convex polygons. Export triangles with consistent outward winding. The loader reads MTL diffuse Kd values or RGB vertex colours in the 0 to 1 range. Accent uses the editor colour. Names starting with Metal, Glass or Rubber use alternate finishes. Glass is tinted opaque. Rigs and animations are not imported. Limit 100,000 triangles, 350,000 combined positions and normals, 20 MB OBJ and 1 MB MTL. Avoid very large models.

MESH TEXTURES

Choose Aircraft Studio > Configure > Open aircraft. Use an OBJ with UVs (vt) and an MTL with plain map_Kd entries, for example map_Kd textures/wing.png. Use relative paths inside the model folder. Keep each texture beside its MTL or in a subfolder. Option flags, absolute paths and parent directory links are unsupported. For other model formats export Wavefront OBJ with UVs and materials first.

Apply texture replaces all diffuse maps with one PNG, JPEG or BMP. Faces without UVs get a side projection, which can stretch on wings. Reset texture restores the imported maps or base colors. Use Replace exterior or Attach to original, check Custom aircraft and choose Save and return. The stock Reshape original mode does not support custom images.

Studio samples the diffuse maps into vertex colors and subdivides triangles up to a total of 100,000. Small lettering may blur. Alpha blends over the base color. Normal, metallic and roughness textures are unsupported. Up to eight original images and one override can be stored, each reduced to at most 1024 pixels on its longest side. Input limits are 32 MB and 32 megapixels per image. Keep the final .hlplane below 24 MB.

Save aircraft as and Share ZIP include both the original material maps and any custom override, even if the override is currently hiding the originals. Only share images you have permission to distribute. Textured aircraft require Studio 0.9 or newer.

SHARING

Save aircraft as creates a standalone .hlplane data file for people who already have Studio. It contains geometry, colour definitions and fit settings. Only share aircraft for which you have permission. Save and return activates the edited model locally. Backups of previous active models are kept in Backups. Restore Kestrel brings back the included original design.

Share ZIP creates a new portable loader bundle with your current design, mode switches, response, throttle and graphics settings. The exporter uses an explicit list of files. It does not collect the game, game folder, license, local path, logs or backups. Send only the exported ZIP. The recipient must obtain their own game and select it. No network download or account password is required by Studio. Do not publish a release ZIP without approval; verify its manifest first.

DIAGNOSTICS

Open log shows the most recently written Studio.log or BuildCheck.log. Check installation inspects game metadata and compiles the volume and post shaders without starting gameplay. During play look for Exterior applied, Road dispatch, Unlimited Speed, Volume, Explosion and FX messages. Check installation cannot verify rendering, flight behaviour, frame rate or activation. If something goes wrong, disable the affected feature and restart.

0.13.1 fixes spinning fire, drifting debris flames and floating afterfires. Smoke and blast shaders are unchanged.

0.13.2 increases flame speed, gives fuel pools amber flames and darker smoke, and enlarges the initial fireball and flash.

0.14: GPU flow on High and Ultra. The temperature and velocity field is shared. Lower presets use procedural flames. No aircraft mesh collisions.
