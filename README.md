# FolderPopup

An application that creates pop-up folders on your Windows desktop for storing a large number of applications (shortcuts), other folders, or documents. These folders are designed in the style of folders found on smartphones.

## Requirements
+ Windows
+ versions 7+

## What's new in 1.2.3
+ Fixed: shortcuts dragged from the desktop into a popup could be lost. Dropped files are now treated as a copy, so Explorer no longer deletes them before the popup has added them; failures are reported instead of being silent
+ The side bar sits under the top bar, shows only icons and the "Menu" title, and expands while the mouse or focus is on it
+ Popup list: no path, short ID instead, size chip on the right; "Open location" in popup, item and folder menus; smaller default window
+ Shortcut icons are taken from the program itself (no shortcut arrow) unless the shortcut has its own icon

## What's new in 1.2.2
+ Dropping desktop shortcuts into a popup: the program is added to the popup, then the shortcut can be deleted from the desktop. Shortcuts and other files are asked about in separate windows
+ Folder items: "Add" offers Files, Folders and Apps
+ Side bar: icon-only by default, opens over the window (does not move it), closes on click outside, mouse leave, Esc or focus loss; uses the app icon
+ Slimmer top bar with icon, name, developer and slogan; more compact layout overall
+ Faster list refresh (icon cache, no redundant reloads), deferred settings saving, crash-safe error handling

## What's new in 1.2.1
+ New look: side bar (collapsible, with animation), top bar with window buttons, glass panels; light and dark presets that are always available
+ Settings window (General / Theme): check for updates, language, uninstall; theme presets ribbon with custom presets (font, text color, solid or gradient fill, icon color, background image)
+ Main window context menus: popup (rename, add folders / files / apps, delete, delete softly - items move to the desktop as shortcuts) and item (rename, delete, add files / documents into a folder)
+ Clicking a popup or a folder expands it
+ Dropping desktop shortcuts into a popup can simply delete the shortcut from the desktop
+ "Create / update shortcuts" is now "Update shortcuts", "Import old folders" is now "Update popups"

## What's new in 1.2
+ The main window is single-instance and stays in sync with popups (drag & drop changes appear immediately)
+ Popup context menu: run as administrator, properties, copy, copy as path, compress as ZIP / RAR (RAR needs WinRAR installed)
+ Drag & drop inside a popup: reorder, drop into folders, take items out of a folder (to desktop / one level up)
+ Dragging items from the desktop into a popup asks what to do with the originals (move to the last used location, choose a folder, or keep on the desktop). Use the pin button in the popup to keep it open while dragging
+ "Import old folders" re-links all popups and their shortcuts to the current copy of the app (e.g. after deleting a portable version)
+ Small developer icons are scaled to the common size
+ Installer: optional desktop shortcut and taskbar pin
+ English interface (switch with the button at the bottom of the main window; by default follows the Windows language)
