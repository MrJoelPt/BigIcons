# BigIcons for KeePass

A KeePass 2.x plugin that makes the icons and rows bigger in the **groups tree** and the **entries list**, so custom icons stay readable instead of being squeezed to 16 px.

## Features

- **Tools › Big Icons** menu with separate sizes for groups and entries: 16, 20, 24, 32, 40, 48 or 64 px.
- Standard icons use KeePass's own high-resolution images; custom icons are rescaled from their full-size image.
- Settings are saved in the KeePass config and reapplied when you open or close a database.
- **Tools › Big Icons › About BigIcons** shows the version and plugin location, with buttons for this repo and the plugin folder.
- Works with the [FluentTheme](https://github.com/WestMc002/KeePass-Fluent-Theme) plugin. With FluentTheme on, the entries list goes up to 36 px and its row height is raised to fit.

## Install

Requires Windows, KeePass 2.x and .NET Framework 4.x (already part of Windows 10/11).

1. Download `BigIcons.cs`, `Install-BigIcons.ps1` and `Install-BigIcons.vbs` into the same folder.
2. Double-click `Install-BigIcons.vbs`.
3. The installer finds KeePass, compiles the plugin with the .NET compiler built into Windows, and copies `BigIcons.dll` into `KeePass\Plugins`. Close KeePass when it asks.
4. Start KeePass and pick your sizes under **Tools › Big Icons**.

The plugin is compiled on your own machine from the source in this repo, so there is no prebuilt binary to trust.

### Manual build

```bat
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:library /out:BigIcons.dll ^
  /r:"C:\Program Files\KeePass Password Safe 2\KeePass.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll BigIcons.cs
```

Copy `BigIcons.dll` into the KeePass `Plugins` folder.

## Uninstall

Delete `BigIcons.dll` from the KeePass `Plugins` folder.

---

made by MrJoelPt ❤️
