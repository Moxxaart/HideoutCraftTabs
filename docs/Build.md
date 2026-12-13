# Build Hideout Craft Tabs

You need the .NET 10 SDK and a local installation of SPT 4.1.6.

Run the following commands in PowerShell from the repository root. Set the path to your local SPT installation.

```powershell
$sptPath = 'D:/Games/SPT'
dotnet build .\HideoutCraftTabs.csproj -c Release "-p:SPTPath=$sptPath"
```

The build produces `HideoutCraftTabs.dll` and the `locales/` folder in `bin/Release/netstandard2.1/`. The plugin reads translations from the JSON files next to the installed DLL.

To make a release ZIP, put the DLL and the `locales/` folder under `BepInEx/plugins/HideoutCraftTabs/`. Put `LICENSE.md` at the root of the archive.
