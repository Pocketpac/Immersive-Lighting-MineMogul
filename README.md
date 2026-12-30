# Immersive Lighting for MineMogul

Immersive Lighting is a BepInEx mod that adds dynamic lighting and shadows to MineMogul. Lamps, machine indicators, and glowing metal illuminate the surrounding mine, while nearby surfaces pick up a small amount of reflected light.

## Download and install

1. Install BepInEx 5 for Mono x64 in your Windows MineMogul folder if you do not already have it.
2. [Download Immersive Lighting 0.8.14](https://raw.githubusercontent.com/Pocketpac/Immersive-Lighting-MineMogul/main/downloads/Immersive-Lighting-0.8.14.zip) and extract it into the MineMogul folder, beside `MineMogul.exe`. The ZIP puts `MineScreenLighting.dll` in `BepInEx/plugins`.
3. Launch MineMogul. Press **F8** to toggle the lighting effects in-game.

## Features and controls

- World lamps and the handheld lantern cast shadows on nearby geometry.
- The mining helmet casts shadows with a softened beam that keeps the stock tint and brightness.
- Machine indicators light nearby surfaces in their current status color.
- Casting and blast furnace glow follows the pour cycle.
- The miner casts a person-shaped shadow that animates while walking.
- Press **F8** to toggle the mod's effects in-game. Press **F9** to start or cancel a performance benchmark that records results in the BepInEx log.

## Build from source

Use a Windows installation of MineMogul with BepInEx 5 for Mono. The build script compiles against the assemblies in your local game installation.

```powershell
./build.ps1 -GamePath 'C:\Program Files (x86)\Steam\steamapps\common\MineMogul'
```

Copy `build/MineScreenLighting.dll` into the game's `BepInEx/plugins` folder and launch MineMogul. After the first launch, you can adjust the mod in `BepInEx/config/local.minemogul.screenlighting.cfg`.
