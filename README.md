# Scrapyard

Scrapyard is a mod for Space Engineers. It places abandoned farms, yards, hangars and wrecks on planets, around players
who travel there. You can explore them, loot them, salvage them for parts or take them over. Each place is put together
by chance from a set of buildings and vehicles, so the same kind of place varies from one to the next.

**[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3863933174)** ·
**[Wiki](https://github.com/Nevcairiel/SpaceEngineersScrapyard3/wiki)**

- Works in single player and on dedicated servers, also in worlds that already exist.
- Admins set how often places appear, how far away and how many. Markers on the HUD can lead players to them.
- The buildings, vehicles and loot come from content mods. Anyone can make one with prefabs and a few XML files, without
  scripts.

Scrapyard places nothing by itself, so a world also needs at least one content mod.

## Where to start

- **Add Scrapyard to a world:** [Install and set up](https://github.com/Nevcairiel/SpaceEngineersScrapyard3/wiki/Install-and-set-up)
- **Change how it behaves:** [Settings](https://github.com/Nevcairiel/SpaceEngineersScrapyard3/wiki/Settings) and
  [Commands](https://github.com/Nevcairiel/SpaceEngineersScrapyard3/wiki/Commands)
- **Find out what is wrong:** [Logs and messages](https://github.com/Nevcairiel/SpaceEngineersScrapyard3/wiki/Logs-and-messages)
- **Make your own content:** [Start a content mod](https://github.com/Nevcairiel/SpaceEngineersScrapyard3/wiki/Start-a-content-mod).
  There is a small [example mod](mods/ScrapyardExample/Scrapyard) to look at, and a large one with
  [the content of the old Scrapyard](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion).
- **Work on the code:** [Development](#development)

## Development

This repository has the engine, which is the mod on the Workshop, with its example content, tests and tools.

| Folder | What is in it |
| --- | --- |
| [mods](mods) | The core mod, an example mod with an add-on, and the mod that tests the core in the game |
| [projects](projects) | The C# projects: unit tests, the generator of the XML schema and the reference pages, the upload to the Workshop |
| [plugins](plugins) | A Torch plugin that lets the test server load local mods |
| [tests](tests) | The test world, and small mods that answered single questions about the game |
| [tools](tools) | Scripts to link, test and publish the mods |
| [wiki](wiki) | The pages of the wiki. Change them here, as each push replaces what was edited in the browser |
| [site](site) | The start page of [scrapyard3.1f0.de](https://scrapyard3.1f0.de), which has the XML schema for authors |
| [docs](docs) | How the engine works and why, and how it is tested |

You need Windows, the .NET SDK and Space Engineers. If your game is in another folder than the one in
[Directory.Build.props](Directory.Build.props), write a file `Directory.Build.local.props` next to it:

```xml
<Project>
  <PropertyGroup>
    <SpaceEngineersBin>C:\Program Files (x86)\Steam\steamapps\common\SpaceEngineers\Bin64</SpaceEngineersBin>
  </PropertyGroup>
</Project>
```

Build everything and run the unit tests:

    dotnet test Scrapyard.sln

Link the mods into the game's `Mods` folder, to load them in a world you play alone:

    powershell -File tools/Link-Mods.ps1

Add `ScrapyardCore` and `ScrapyardExample` to the world. `ScrapyardTests` is only for the tests and takes the place of
the core.

To read on:

- [Design](docs/Design.md): why the engine works as it does, and how it works inside.
- [Notes](docs/notes): what the game does and what was measured, by topic.
- [Testing](docs/Testing.md): the tests in the game, the content check and uploads.
- [Handoff](docs/Handoff.md): the current state and what is open.
- [CLAUDE.md](CLAUDE.md): the rules for changes and commits.

## License

Scrapyard is under the [MIT license](LICENSE).

**The license doesn't cover the prefabs** in `Data/Prefabs` of the two example mods,
[ScrapyardExample](mods/ScrapyardExample/Data/Prefabs) and
[ScrapyardExampleAddOn](mods/ScrapyardExampleAddOn/Data/Prefabs). They come from the old Scrapyard mod and belong to the
people who built them.

It doesn't cover [WaterModAPI.cs](mods/ScrapyardCore/Data/Scripts/Scrapyard/Vendor/WaterModAPI.cs) either. That file
is the API of the [Water Mod](https://github.com/jakariamods/SE-Water) for other mods and belongs to its author.
