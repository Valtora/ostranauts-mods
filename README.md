# Ostranauts mods

Source for the [Ostranauts](https://store.steampowered.com/app/1022980/Ostranauts/) mods published on the Steam Workshop by Valtora.

> **No longer maintained.** Development stopped in December 2026. The mods stay on the Workshop as they are, and anyone may continue them under the [MIT licence](LICENSE).

| Mod | Steam |
| --- | --- |
| [Ship's Water](ShipsWater/) | [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3757331189) |
| [Conduit Toggle](ConduitToggle/) | [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3757480894) |
| [Hands Free Lamp](HandsFreeLamp/) | [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3768331808) |
| [Testudo Safe Pump](TestudoSafePump/) | [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3768554122) |
| [Tile Counter](TileCounter/) | [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3755815537) |

Each mod folder has its own README and changelog. All five are BepInEx code mods built against the game's `Assembly-CSharp.dll`, and `ModTools` holds the shared deploy script and the notes that apply across them. Start with [ModTools/README.md](ModTools/README.md) and [ModTools/docs/mods.md](ModTools/docs/mods.md).

For modding Ostranauts in general, read the [Official Ostranauts Modding Guide](https://steamcommunity.com/sharedfiles/filedetails/?id=3748342946) on Steam, then [ModTools/docs/game-notes.md](ModTools/docs/game-notes.md), which records how the game behaves in the places the guide does not cover.

## Taking over a mod

Fork this repository, or copy the mod's folder together with `ModTools`, and publish your version as a new Workshop item. The licence asks for one thing: keep the copyright notice in [LICENSE](LICENSE). Please also say in your Workshop description which mod yours is based on, and link back to the original page.

Before your first upload, set `strWorkshopID` in the mod's `mod_info.json` to an empty string, or the game will try to update the original item and fail. If players might run your version beside the original, give your plugin its own BepInEx GUID too.

## Licence

[MIT](LICENSE), copyright Valtora. It covers the code, data and images in this repository. Ostranauts and its assets belong to Blue Bottle Games and are not covered.