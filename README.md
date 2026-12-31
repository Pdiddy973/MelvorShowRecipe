# Show Recipe

![Show Recipe: locked Smithing recipes with the level they need in red, the full details of a locked Stone Mallet, and a locked Sapphire Vein in Mining](docs/nexus-main.png)

Shows every recipe in Melvor Idle 2, also the ones you cannot make yet. The game only says "Smithing Level 20" for a locked recipe. With this mod you see its name, picture, inputs and XP, with what it still needs in red.

## Features

- Click a locked recipe to see all its details.
- Most locked tabs and locations show their name and can be opened. Locked Farming tabs stay closed.
- Works in Smithing, Crafting, Fletching, Runecrafting, Beastcrafting, Cooking, Herblore, Firemaking, Hunting, Astrology, Thieving, Agility, Fishing, Woodcutting and Mining, and for the seed tooltips and Grain Mill in Farming.

![Smithing with Show Recipe: a locked Stone Mallet is selected, with its inputs and outputs, the level it needs in red and a disabled Create button](docs/locked-recipes.png)

![Mining with Show Recipe: locked rocks with their name, picture and rewards, and the level they need in red](docs/mining.png)

## Notes

- You still cannot make or start anything that is locked.
- Quest recipes only show while their quest is active.

## Install

1. Install [Melvor Mod Loader](https://github.com/falorfrozen-cmd/MelvorModLoader) (tested with 0.3.2).
2. Download `ShowRecipe-<version>.zip` from [Releases](https://github.com/Pdiddy973/MelvorShowRecipe/releases) or [Nexus Mods](https://www.nexusmods.com/melvoridle2/mods/151).
3. Extract it into the game folder (Steam > right-click Melvor Idle 2 > Manage > Browse local files). The mod ends up in `mods\ShowRecipe\ShowRecipe.dll`.
4. Start the game.

To uninstall, delete `mods\ShowRecipe`.

## Links

- [Nexus Mods](https://www.nexusmods.com/melvoridle2/mods/151)
- [Releases](https://github.com/Pdiddy973/MelvorShowRecipe/releases)
- [Report a problem](https://github.com/Pdiddy973/MelvorShowRecipe/issues)

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## More

<details>
<summary>How it works</summary>

- **Locked recipes**, animals, courses, constellations, fishing spots, trees and rocks look like unlocked ones, with what they need in the game's own requirement text: red for what is missing (gray if you turned that on in the accessibility settings), green for what you already have. When you meet the requirements, they get the game's normal look.
- **Locked tabs and locations**, such as Ironsteel Gear, Super Combat Potions and the Farmer's Market, show their name and open. Locked Farming tabs show what they need but stay closed: the game would let you buy and plant their plots.
- **Quest recipes** show only while their quest is active, as in the game.
- **The Grain Mill** shows its locked recipes, and you can select them to see what they make. Start stays disabled while a locked recipe is selected, and your last unlocked recipe is selected again when you leave the page.
- **Animals you have not caught yet** stay black, as in the game.

The buttons that start something locked stay disabled or hidden. Most skills also check the requirements themselves before they start. Fishing and the bonfire do not, and Agility does not check a course's location, so there the button is what stops you.

The mod adds no data of its own to your save, but the game saves what you have open. In Agility and Fishing, while you look at a locked location, the mod keeps the last unlocked one as the open location, and that is the one you see when you come back to the page or load the save. A locked Thieving location, or a locked spot in a Fishing location, can still be open after you load, also without the mod. It cannot be started.

</details>

<details>
<summary>Build from source</summary>

Needs the game, Melvor Mod Loader and the .NET 10 SDK.

```powershell
dotnet build -c Release
```

The DLL goes straight to `<game>\mods\ShowRecipe\`. If the game is in another Steam library, add `-p:GameDir="D:\SteamLibrary\steamapps\common\Melvor Idle 2"`. Close the game first, because it locks the DLL.

To make a release zip in `dist\`:

```powershell
powershell -File package.ps1
```

Without the game installed (Linux, macOS or GitHub Actions), build against the stand-in assemblies in `refs/`. They hold only the names the mod uses, with no game code:

```bash
bash refs/build-refs.sh
dotnet build ShowRecipe.csproj -c Release -p:GameDir="$PWD/refs/game" -p:OutputPath="$PWD/build/"
```

</details>

<details>
<summary>After a game update</summary>

The mod reads a few private parts of the game's recipe lists. If a game update renames them, the locked recipes of that skill look the way the game shows them, and the mod writes a line to `MelvorModLoader.log`. Open an issue if that happens.

</details>

## Credits

Made with the help of Claude, Anthropic's AI assistant. Built on Melvor Mod Loader by falorfrozen.

## License

MIT. Not affiliated with Games by Malcs or Jagex; includes none of the game's files.
