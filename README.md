# DuskersAPI

This BepInEx 5 plugin places **[F3] Mods (WIP)** in the blank row below Stats
on the Duskers main menu. It shows the number of plugins loaded by BepInEx,
including DuskersAPI. The screen is read-only.

## Install

Close Duskers. Extract `bin\DuskersAPI.zip` into the folder containing
`Duskers.exe`. The resulting file should be
`BepInEx\plugins\DuskersAPI\DuskersAPI.dll`.
Remove that DLL with the game closed to uninstall.

## Build from source

From this directory, run `dotnet build -c Release`. Add `-p:InstallMod=true`
to copy the DLL into the game after building. The project uses the installed
game and BepInEx libraries from `%USERPROFILE%\Games\Heroic\Duskers`.
For another location, add `-p:GameDir="D:\Games\Duskers"`.

## Check in game

1. Wait for Duskers Boot Utility, then press F3 or click Mods.
2. Check the plugin count and use B or Escape to return.
3. Open Options and return. Check that Mods still appears once, below Stats.

If the row is missing, check `BepInEx\LogOutput.log` for
`Mods menu patch loaded (F3).` The patch expects the game to add an empty
row immediately after the action named `MainMenu.ShowStats`.
