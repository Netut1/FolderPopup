# Folder Popup

**Android-style folders for your Windows desktop.** Group files, folders and apps into a popup: one icon on the desktop, a tidy grid when you click it.

[Русская версия](README.ru.md) · [Releases](https://github.com/Netut1/FolderPopup/releases) · [Developer notes](DEVELOPMENT.md)

<!-- Add screenshots here: docs/popup.png, docs/main-window.png -->

## Features

- **Popups on the desktop.** Every popup is a shortcut on your desktop. Click it and a grid of icons opens next to the cursor, on the right monitor and at the right scaling.
- **Anything inside:** files, folders, programs, shortcuts and apps from the Start menu. A real folder can be shown inside a popup too, with navigation up and down.
- **Drag and drop** from the desktop and Explorer onto a popup. Files dragged from the desktop can be *moved* into the popup's own folder, so the desktop stays clean (hold **Shift** to leave them where they are).
- **Safe by design.** By default a popup only stores *links*. Moving or renaming real files is always a deliberate action, goes through a journal and can be undone (tray menu → "Undo last action"). Nothing is deleted: "delete" moves things to the program's own trash. System folders (Windows, Program Files, drive roots…) are protected.
- **Return to desktop** at any time: files go back where they were and the entry disappears from the popup (and comes back if you undo).
- **Runs quietly in the tray** as a single background process, so popups open instantly.
- **Styles:** five looks for the whole app: *Ours* (the original), *Material Design 3*, *Windows 11* (Mica/acrylic where the system supports it), *Liquid glass* and *Aero* (Windows 7 glass; both are approximations built with system blur, not true refraction). Each style also changes how the popup background is drawn over the desktop. A style changes shapes, borders, animations and window backgrounds, never the colours.
- **Themes and colours:** light, dark or automatic, independent of the style. Your own presets (gradient or solid fill, font, text and icon colours) with a large palette. All context menus follow the same style.
- **Background pictures:** one for the app, one shared by all popups, or one per popup, with a preview before applying.
- **Explorer menu (optional):** *New → Popup* in the right-click menu on the desktop or in any folder.
- **Built-in help** with mouse and keyboard controls (Settings → Help).
- **Keyboard and accessibility:** arrows, Home/End, PageUp/PageDown, Enter/Space, F2 to rename, the Menu key for the context menu, Backspace to go up, Esc to close. Items are exposed to screen readers (Narrator).
- **Languages:** English, Français, Deutsch, Русский, 中文（简体）(or automatic, following Windows) and, as a joke, a bureaucratic Soviet-style Russian.
- **Updates from GitHub** with a mandatory SHA-256 check of the installer (and a signature check when the installer is signed). The program never starts an installer on its own.
- **Portable mode** for a USB drive.

## Requirements

- Windows 10 (1607 or newer) or Windows 11, x64 or x86
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0/runtime) (the installer will tell you if it is missing)

## Install

1. Download `FolderPopup-Setup-<version>.exe` from the [latest release](https://github.com/Netut1/FolderPopup/releases/latest) and run it.
2. Choose the language, whether to install for you only (default) or for all users, the folder, autostart and shortcuts.
3. If an earlier version left data behind, the installer asks what to do with it: keep and update (default), keep with a backup copy, or start fresh. Nothing is ever deleted.

Everything the installer asks can also be given on the command line:

```
FolderPopup-Setup-1.4.1.exe /VERYSILENT /ALLUSERS /DIR="C:\Apps\FolderPopup" /LANG=german ^
    /TASKS="autostart,startmenuicon,!desktopicon" /DATAMODE=backup
```

| Option | Meaning |
|---|---|
| `/ALLUSERS` or `/CURRENTUSER` | install for everyone or only for you |
| `/DIR="…"` | installation folder |
| `/LANG=english\|french\|german\|russian` | installer and program language (Chinese is selected in the program: Settings → General → Language) |
| `/TASKS="…"` | `autostart`, `startmenuicon`, `desktopicon`, `explorernew` (prefix with `!` to turn off) |
| `/DATAMODE=keep\|backup\|fresh` | what to do with data of an earlier install (default `keep`) |

Remove silently with `unins000.exe /VERYSILENT` (your popups and settings stay) or add `/PURGEDATA=1` to delete them too.

### Portable version

Download `FolderPopup-Portable-x64.zip` (or `x86`), unzip anywhere and run `FolderPopup.exe`. Data is kept in `Data` next to the program, files moved from the desktop in `Files`. The `portable.flag` file switches this mode on; delete it to go back to the normal layout.

## Using it

1. Run the program (it starts in the tray) and open the main window.
2. **Create popup**, give it a name — a shortcut appears on the desktop.
3. Add things with **Add files / Add folder / Add apps**, or drag them onto the popup.
4. Click the desktop shortcut to open the popup. Right-click anything for more actions: open, run as administrator, open location, rename, properties, compress, remove from popup, return to desktop.

Tray menu: open the main window, settings, **undo last action**, exit.

### Where is my data?

| What | Where |
|---|---|
| Popups, links, icons, settings, journal | `%AppData%\FolderPopup` |
| Files moved from the desktop | `C:\Users\<you>\FolderPopup\<popup name>` (changeable in Settings) |
| Popup shortcuts | your desktop |

The program never deletes the folder with moved files, not even on uninstall. Uninstalling asks whether to keep or delete the data in `%AppData%\FolderPopup`.

### Upgrading from version 1.x

On first start the program offers to turn your old folders into popups (their contents are added as links, the folders stay untouched). The **Update popups** button does the same later and re-links old desktop shortcuts to the new program.

## Security notes

- `popup.json` is written atomically with a backup copy and a lock between processes, and is signed with a per-user key. If it was edited outside the program, launching programs from it requires confirmation first. (This protects against accidental or foreign edits, not against malware running as you.)
- Changes to real files go through a path-safety policy and a journal; cross-drive moves are copy → verify → delete.
- Updates: HTTPS from `github.com` only, SHA-256 from the release must match, otherwise the file is discarded.

## Build from source

```
git clone https://github.com/Netut1/FolderPopup
cd FolderPopup
dotnet run --project tests\FolderPopup.Tests     # unit tests of the core
powershell -ExecutionPolicy Bypass -File .\build-release.ps1 -SkipInstaller
```

The script publishes x64 and x86 single-file builds and the portable archives into `publish\`. To build the installer too, install [Inno Setup 6.3+](https://jrsoftware.org/isinfo.php) and run the script without `-SkipInstaller`. Details are in [DEVELOPMENT.md](DEVELOPMENT.md).

## Feedback

Found a bug or have an idea? [Open an issue](https://github.com/Netut1/FolderPopup/issues). If something goes wrong, `error.log` in `%AppData%\FolderPopup` helps a lot.
