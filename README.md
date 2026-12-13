# Hideout Craft Tabs

If you have a huge number of recipes at your workbench or notice stutters while recipes load when you open a hideout station, this mod is for you.

Hideout Craft Tabs replaces the long crafting list with a compact grid. On the left are scrollable item category filters like the ones in your stash. Empty categories are hidden automatically. Above the grid are colored tabs where you can organize recipes by drag and drop.

You can create, reorder, rename, recolor, and delete tabs. View all recipes at a station or just the ones you haven't assigned to a tab yet. Drag recipes between tabs or remove them from a tab altogether.

Each station has its own tabs and remembers the last custom tab you opened. Returning directly to that tab can reduce stutters from loading the full recipe list at once.

Search within the current tab, or across all recipes when **All** is selected. You can search by the name of the crafted item, by ingredient name, or by both. If the camera zoom bothers you or causes lag, you can turn it off. If you have Price Index installed, the workbench grid can also display the price and color of the crafted item.

![Workbench with the recipe grid, custom tabs, and filters](Screenshots/Full.PNG)

## Installation

1. Download `HideoutCraftTabs-0.4.19-SPT-4.1.6.zip`. [GitHub Releases](https://github.com/Moxxaart/HideoutCraftTabs/releases)
2. Close the game and extract the archive into your **SPT 4.1.6** root folder, merging the `BepInEx` folders.
3. Start the game and open any hideout station with crafting recipes.

## How to use

- Click **+** to create a tab. Right-click a tab to rename it, change its color, or delete it. Drag tabs to reorder them.
- Drag a recipe onto a tab. To remove it from a tab, right-click the recipe and choose **Remove from tab**. Open **▾** to see **Unassigned** or **All** recipes at the station.
- Choose a category on the left or turn on **Favorites** and **Available**. **Available** shows recipes for which you have the required ingredients.
- Search works within the current list and looks for the crafted item's name by default. Use the gear button to switch to **Components** or choose **Full** to search both.
- Click a recipe to open its crafting panel with the ingredient list and the button to start crafting. Hover over a recipe to see its ingredients, result, and craft time. From the hideout overview, hover over a station with an active craft to see its progress and remaining time.

[Interface demo GIF](Screenshots/1.gif) · [Tab editor](Screenshots/New_tab.PNG) · [Search menu](Screenshots/Search.PNG) · [Crafting progress tooltip](Screenshots/PopUpHintOnArea.png)

## Settings

Open **F12 → Hideout Craft Tabs** to adjust grid and tab sizes, the color palette, background colors and opacity, and tooltip delay and size. Enable **Open stations without zooming** to skip the camera zoom. Grid size and background changes apply the next time you open a station.

Settings are stored in `BepInEx/config/com.moxxaart.hideoutcrafttabs.cfg`. Tabs are saved per profile in `BepInEx/config/HideoutCraftTabs/`.

[Hideout, grid, and tabs](Screenshots/Setting1.PNG) · [Colors and backgrounds](Screenshots/Setting2.PNG) · [Tooltips and compatibility](Screenshots/Setting3.PNG)

## Localization

The release includes English and Russian translations. The mod follows the game's language and reads its translations from `BepInEx/plugins/HideoutCraftTabs/locales/`.

To add a language, copy `en.json` in that folder and name the copy using the game's language code, such as `de.json`. Translate the values, keep the keys intact, and save the file as UTF-8. A regional file such as `pt-br.json` can override individual strings from `pt.json`. Missing strings fall back to English. Restart the game to apply your changes.

## Compatibility

- **Price Index** displays the price per unit of the crafted item when its item tags are enabled. Prices and item backgrounds have separate settings.
- **Use item background colors** uses item template colors, including changes made by mods such as ODT.
- **Usable Crafting** and **Hideout We Deserve UI Improvements** change the same crafting screen. Use one crafting UI mod at a time.
- I tested the mod in solo play with **Fika 2.4.6** installed. Co-op with another player is untested.

## Build and license

You'll need the .NET 10 SDK and a local SPT 4.1.6 installation. [Build instructions](docs/Build.md)

Created by Moxxaart and released under the MIT License. You're welcome to use the code in your own projects under the license terms. I used generative AI to help write and revise parts of the code and documentation. [MIT License](LICENSE.md)
