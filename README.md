# Immersive Lighting for MineMogul

Immersive Lighting brings real-time colored lighting and shadows to MineMogul. Lamps light the machinery around them, red and green indicators cast their own light, and molten metal lights up the furnace as it pours. In the caves, cyan berries, glowing mushrooms and diamond deposits illuminate nearby rock. Skylights cast shadows from cave geometry, machinery, and the animated miner.

## Download and install

[Download Immersive Lighting 0.8.28 from Nexus Mods](https://www.nexusmods.com/minemogul/mods/153?tab=files). The [mod page](https://www.nexusmods.com/minemogul/mods/153) includes screenshot comparisons.

1. Install [BepInEx 5 for Mono x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) in your Windows MineMogul installation.
2. Extract the version 0.8.28 ZIP into the MineMogul folder beside `MineMogul.exe`. It installs `BepInEx/plugins/MineScreenLighting.dll`.
3. Launch MineMogul. Press **F8** to switch Immersive Lighting on or off. A brief on-screen message shows which mode is active.

## Features

- Shadow-casting world lamps, handheld lanterns and a softer mining helmet beam.
- Colored machine indicators and furnace glow timed to each pour. The casting furnace’s three pools and shared trough each light the nearby machinery and cast their own shadows.
- Shadow-casting glow from berry vines, mushrooms and diamond deposits.
- Real-time cave skylights and a walking miner silhouette.
- Subtle bounced light, contact shadows and smoother ambient lighting across adjacent conveyor sections.

The first run creates `BepInEx/config/local.minemogul.screenlighting.cfg`. Use it to adjust light strengths, shadow settings, or the toggle key.

## Build from source

The Windows build script compiles against the assemblies in your MineMogul installation with BepInEx 5 for Mono.

```powershell
./build.ps1 -GamePath 'C:\Program Files (x86)\Steam\steamapps\common\MineMogul'
```

The compiled plugin is `build/MineScreenLighting.dll`.
