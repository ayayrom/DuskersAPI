# Start a Duskers mod

These templates target the development build of DuskersAPI, BepInEx 5 and
the .NET 3.5 runtime bundled with Duskers. Use the .NET 10 SDK to build.
The released 0.2.1 library lacks the registration and gameplay hooks.

## Try a working mod

From the DuskersAPI repository, build one example and copy only its DLL
from `bin/Release/net35` under that project into `BepInEx/plugins/<ModName>`.
Install the development API in `BepInEx/plugins/DuskersAPI` first. Close
the game before replacing plugins. Loading DuskersAPI starts a modded run
and uses separate saves.

| Build command | What to try in a mission |
| --- | --- |
| `dotnet build examples/Locator -c Release` | Run `whereis 1 2` to see each drone's room. Omit the numbers for the selected drone. |
| `dotnet build examples/HazardWatch -c Release` | Watch the schematic for yellow outlines and a notice when a discovered room becomes radioactive. |
| `dotnet build examples/HoldPosition -c Release` | Select a moving drone and press Shift+F7 outside the command line to cancel its route. |

All three are separate plugins. Removing Locator removes `whereis`.
DuskersAPI itself registers no gameplay commands. Give a fork its own
plugin ID and rename the command or shortcut if you run both versions.

## Generate a project

Build the local template package from the repository, then install it into
your .NET CLI template list.

```sh
dotnet pack examples/DuskersAPI.Templates.csproj -c Release -o obj/templates
dotnet new install ./obj/templates/DuskersAPI.Templates.1.0.0.nupkg
```

In your own workspace, choose a template. Supply a C# class name for
`-n` and a unique BepInEx plugin ID with letters, digits, dots, dashes or
underscores for `--id`.

```sh
dotnet new duskers-command -n FleetLocator --id org.example.fleetlocator
dotnet new duskers-hazards -n RadiationWatch --id org.example.radiationwatch
dotnet new duskers-controls -n BrakeKey --id org.example.brakekey
dotnet build FleetLocator -c Release
```

Projects look for the installed game's libraries and for
`BepInEx/plugins/DuskersAPI/DuskersAPI.dll`. Override paths for a custom
installation or an API build outside the game folder.

```sh
dotnet build FleetLocator -c Release -p:GameDir="/path/to/Duskers" -p:DuskersApiPath="/path/to/DuskersAPI.dll"
```

Alternatively set `DUSKERS_GAME_DIR` and `DUSKERS_API_PATH`. Add
`-p:InstallMod=true` to copy only the example DLL into its own plugin
folder. Restart Duskers and check F3 for the new ID. If a named load
profile is active, enable the plugin there and restart.

Keep the BepInEx dependency attribute. Register handlers during `Awake`,
wait for a mission event to read live rooms and release the mod context
in `OnDestroy`. The examples show how to check action failures, avoid
revealing unexplored hazards and release per-mission displays.
