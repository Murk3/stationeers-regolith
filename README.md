# Regolith

A mod for [Stationeers](https://store.steampowered.com/app/544550/Stationeers/): live off the land with real chemistry. Dig rock and soil, crush and screen it into minerals, and work those up into concrete, acids, salts, light metals and more, following real industrial processes as closely as the game allows.

**To play it, subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3849313987).** This repository is the source.

## What's here

| Folder | Contents |
|---|---|
| `Regolith/Content`, `Regolith/Patches`, `Regolith/Mining`, `Regolith/Profiles` | The C# code (BepInEx and Harmony) |
| `Regolith/Data` | Recipes, world profiles, trade prices and the GasCore gas and liquid definitions |
| `Regolith/GameData` | The game's XML data: recipes, mineables, language files |
| `Regolith/Pedia` | Source text for the in-game Stationpedia pages (English, German, French, Spanish) |
| `Regolith/Art/out` | Models, textures and icons as the mod loads them |
| `Regolith/Tools` | Python scripts that generate parts of the data and check mass balances |
| `Regolith/About` | Workshop metadata and images |
| `RegistryCheck` | Runs GasCore's own validator over the gas and liquid definitions, without starting the game |

Modding a world to work with Regolith? Start with [WORLD-MODDING-QUICKSTART.txt](Regolith/WORLD-MODDING-QUICKSTART.txt).

## Building

You need the .NET 8 SDK, Stationeers with BepInEx and StationeersLaunchPad installed, and [GasCore](https://steamcommunity.com/sharedfiles/filedetails/?id=3763763583) subscribed. The build references the game's assemblies from your own install; none are included here.

```powershell
dotnet build Regolith/Regolith.csproj -c Release -p:StationeersDir="C:\path\to\Stationeers" -p:GasCoreDir="C:\path\to\workshop\content\544550\3763763583"
```

The mod is assembled in `Regolith/dist/Regolith`. Copy that folder into `Documents\My Games\Stationeers\mods` to run it.

Add `-p:RegolithDev=true` for a development build, which includes startup self-checks and some debugging aids. Don't publish one.

## Checking the gas and liquid data

GasCore rejects its whole registry if any one definition is invalid, so check before you load the game:

```powershell
dotnet run --project RegistryCheck -c Release -- "$PWD\Regolith\dist\Regolith\GasCore"
```

## Licence

[MIT](LICENSE), for the code and for the art made for this mod.

This is an unofficial mod for Stationeers, which is the property of RocketWerkz. Some icons and pictures are derived from, or rendered with, the game's own art (the light-metal ingot icons, for example, are recolours of the game's ingot icon); that art remains RocketWerkz's and is not covered by the MIT licence. GasCore is a separate project under its own licence.
