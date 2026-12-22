# DuskersAPI

**Work in progress (WIP).** Features and compatibility may change before the 1.0 release.

DuskersAPI is a shared C# library for [Duskers](https://store.steampowered.com/app/254320/Duskers/)
mods built with BepInEx 5 and HarmonyX. Mods can read mission, drone and room
data and react when a mission starts or a drone changes rooms.

Custom terminal commands, upgrades and mod management are planned for 1.0.

## Installation

1. Install BepInEx 5, launch Duskers once, then close the game.
2. Download the API ZIP from [GitHub Releases](https://github.com/ayayrom/DuskersAPI/releases)
   and extract it into the folder containing `Duskers.exe`.
3. Launch Duskers and press **F3** at the main menu to check the loaded plugin count.

Install gameplay mods separately.

## Building from source

Install the .NET 10 SDK and BepInEx 5 for Duskers. From the folder containing
`DuskersAPI.csproj`, run the following command with your game's install path.

```powershell
dotnet build -c Release -p:GameDir="D:\Games\Duskers"
```

The build targets .NET Framework 3.5 and writes `bin/Release/net35/DuskersAPI.dll`.
To install the DLL automatically, close Duskers and add `-p:InstallMod=true`
to the command.
