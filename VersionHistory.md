
#  Version history
v 2.9.10.573  
<img width="285" height="76" alt="image" src="https://github.com/user-attachments/assets/ffabf4a3-6e5f-4438-a7ff-2c010d62da98" />
- **Added**:⭐ Crystal Glass and eight built-in glass presets, including Dark Smoked Glass, Thin Air and Teal Vitraux.
- **Added**:🔥 Glass FX Creator with live preview, shadow strength and controls to save, rename or delete custom presets.
- **Improved**: Tabs and context menus follow the active frame theme, with clearer selected and hovered states in Chameleon and glass modes.
- **Added**: Selectable tray and idle transitions, including 3D Flip, Swing, Tip, Accordion and Genie, with optional startup animation.
- **Improved**: Individual frame hide and tray restore use the configured transition, including when a custom command targets a group.
- **Added**: A seven-piece Origami transition for Peek Behind when an animated tray or idle effect is selected.
- **Added**: Lift, Zoom, Tilt, Bounce, Sway and Pulse effects for icon hover.
- **Added**: Draw a Data or Note frame on the desktop with a configurable mouse-and-keyboard gesture.
- **Improved**: Data Frame icon grids have even side margins, Left, Center and Right alignment, and whole-row scrolling where space permits.
- **Added**: Clickable top and bottom arrows scroll one icon row at a time when frame scrollbars are hidden.
- **Improved**: Resize guides pick up nearby frame edges from farther away, including side edges on docked frames.
- **Fixed**: 🐜 The first resize of the starter Note frame now survives startup and restart.
- **Fixed**: 🐜 The heart menu closes after the pointer leaves it, and individually hidden frames restore without a double flash.
- **Added**:🚀 Note alarms with one-time, repeating and countdown schedules, selectable sounds, snooze and missed-alarm indicators.
- **Added**: ❤️ Markdown previews for notes with headings, lists, checklists, code, dividers and clickable web links.
- **Improved**: New notes default to Markdown, the startup tips demonstrate it, and preview waits while the editor's context menu is open.
- **Fixed**: Note Text Format opens on the monitor where it was invoked.
- **Added**: 💥 Custom Command tiles for app actions, profile and appearance switching, frame visibility and HTTP GET or POST requests.
- **Added**: Frame visibility commands can target selected frames or all Data, Note, Portal or Widget frames in the active profile.
- **Added**: Built-in shortcut artwork and colored on/off icon pairs for Custom Commands.
- **Added**:🍀 Eleven icon-sized system meters for CPU, memory, GPU, disk, network and battery, with number, bar, sparkline and ring styles.
- **Improved**: System widgets share a more consistent layout, stay usable at smaller sizes and respect the frame scrollbar setting.
- **Improved**: Options are grouped by task, with searchable settings and an Apply button that saves without closing the window.
- **Added**: A shortcut from Customize Frame directly to Options → Appearance.
- **Added**: An Audit Performance panel with live resource and responsiveness metrics, periodic recording and export.
- **Added**: Optional usage statistics with a shareable summary and separate permission for CLI access.
- **Improved**: The split CLI shows its version in Options and adds commands for profile and frame management, appearance, tabs, shortcuts, note formatting, alarms, logging and privacy.
- **Added**: CLI controls for desktop icon visibility, per-frame Auto Roll and idle behavior, plus a preview before frame deletion.
- **Added**: CLI history can be recovered after moving the portable installation to a new folder.
- **Improved**: Data Frames accept This PC, Network and shortcuts dragged from AppsFolder search results.
- **Fixed**:🐛 Shortcut paste and bulk desktop export work with tabbed frames, and editing a shortcut can clear its launch arguments.
- **Fixed**: Portable shortcuts use the correct working directory when launched from a frame.
- **Fixed**: 🐜 Copy Path uses bounded clipboard retries and can copy a stored target path even when the target is missing.
- **Improved**: Portal copies run in the background with an in-frame activity indicator and cancellation.
- **Improved**: Portals linked to folders inside the installation follow it when moved, and their target can be changed from the frame menu.
- **Fixed**: Filtered Portal Details lists update and sort correctly as files change.
- **Added**: Drop a `.frame` or legacy `.fence` file onto a frame to import it, keeping the saved position and size where the display allows.
- **Improved**: Restore Last Deleted Frame survives restart and recovers stored shortcuts from all saved tabs.
- **Added**: Backup retention, unused-shortcut cleanup, recoverable quarantine and a dedicated cleanup log.
- **Added**: Purge Quarantine previews verified unused files before permanently removing them.
- **Improved**: Startup saves a recovery snapshot before repositioning frames when a saved monitor is missing.
- **Improved**: Profile restore supports older backups and rolls back if a file cannot be restored.
- **Fixed**: 🐛 Restoring a backup uses its saved frame positions and keeps the previous layout in the pre-restore recovery copy.
- **Fixed**: Start with Windows checks which installation owns the startup entry so a temporary copy cannot silently replace it.
- **Improved**: 😎 Logs use clearer categories, rotate automatically and include shortcut validation in the main log.
- **Fixed**: 🐛 Settings saves roll back on failure, and mixed Newtonsoft.Json versions no longer trigger the reported missing-method error.
- **Added**: Signed Download and restart support for developer-feed testing, with rollback and optional CLI updates.
- **Improved**: Reorganized the frame, Options, shortcut and Portal code to make future fixes easier to maintain.


v 2.7.8.381  
<img width="295" height="79" alt="image" src="https://github.com/user-attachments/assets/264052df-8009-49a8-84dc-0b771cfce656" />
- **Fixed**: Halloween theme misbehaviors.
- **Fixed**: 🪲 Bug on Fixed manual unroll after restart for Note frames.
- **Fixed**: 🪲 Fixed Ctrl + Drag reordering.The insertion marker leaves the icon layout in place and saved.
- **Fixed**: 🐜 Frame position and size is saved also survives restart.
- **Improved**: Icon artwork and icon quality overal. Still depends on original icon quality, so some old executable may not provide high resolution icons to be extracted.
- **Fixed**: 🪲 Live application of customization option. Customize form performs as should expected on Apply & Save as well on Ctrl + Apply & Ctrl + Save
- **Fixed**: 🪲 MS Store and other store application handling. Added support to drag apps from `shell:AppsFolder` directly to frame and improved the edit screen to support store apps editing.
- **Added**: ♨️ Ctrl + Drag between frames to move items between data frames and Ctrl + Drag to drag shortcust to desktop or folders while frame preserves the icon.
- **Improved**: 🩵 Frames can be resized from any edge!
- **Added**: Guides while resizing to help match frame size and boredrs
- **Fixed**: The heart icon (menu icon) doens't have that ungly different color behind it. The top bar is unified.
- **Improved**: 🎈 Huge impovement on note frames to have better layout editing behavior and mostly looks.
- **Changed**: Spot Search call listens to **tripple click** instead of double click
- **Added**: ✴️ CLI a help executable dfp.exe is created that bridges CLI commnds to help Desktop Frames + to be control from powershell and AI agents.
- **Added**: Option to hide or dim titles on non rolled frames wehn inactive.
- **Fixed**: Rolled frames size to avoid cutting the title text.
- **Added**: Screen edge handler to set fixed space from screen edges.
- **Added**: Snap near selectable margin.
- **Improved**: Snap near mechanism to avoid dragged frame to jumping arround during drag.
- **Added**: `AppOptions.json` beside the executable. Tis handles the `ProfileOptions.json` and other shared settings between profiles.
- **Added**: Control to allow multiple instances, previously only available with `.json` file tweak.
- **Improved**: Load mechanism to avoid hangs on unavailable items.



v 2.7.8.375   
<img width="282" height="80" alt="image" src="https://github.com/user-attachments/assets/6d898fd5-fa7d-443d-a98c-3a8fb58528a3" />
- **Fixed**: 🪲 Bug with icon opacity not following the frame opacity.
- **Added**: ☑️ Checkbox to select whether icons follow the frame opacity (see above).
- **Added**: 🎩 Plugin engine and plugin frames (limited to internal plugins).
- **Added**: Photo Frame plugin. What would Desktop Frames + be without actual photo frames? 
- **Added**: ️Terminal plugin.  
- **Added**: ️System Performance plugin.
- **Added**: ️VU meter plugin.
- **Added**: ️Simple Calculator plugin.
- **Added**: ️IP Info plugin.
- **Added**: ️System Queue Saturation plugin.
- **Fixed**: 🪲 Bug in the move item function.
- **Fixed**: 🪲 Bug with loading values in the customization window.
- **Fixed**: 🪲 Bug when showing previously hidden frames. 
- **Fixed**: 🪲 Bug with network targets that caused the program to hang on loading.
- **Changed**: Minor changes to the update detection engine.
- **Added**: 🍒 Context menu theming.
- **Added**: Function to detect clicks on the taskbar's lower right corner (Show Desktop).
- **Fixed**: 💊 Bug in color customization.
- **Changed**: Large code refactoring, suggested and implemented by https://github.com/lilei105 (Thanks, pal!).
- **Added**: ♨️ List view for Portal Frames, as suggested by https://github.com/Darlio (Thanks, pal!).
- **Improved**: 🩵 Snap Near Frames function to snap and move with the parent frame above. Suggested as "Grouping the frames" by lanalancia.
- **Added**: ️Multi-language engine. Thanks to vittop89 (https://github.com/vittop89) and coopsocialelibera (https://github.com/coopsocialelibera).
- **Changed**: Options screen rearranged for better control organization.
- **Added**: Snapshot system to save and restore layouts. Thanks to Sharrnah (https://github.com/Sharrnah/).
- **Fixed**: Autoroll and Snap Near Frames bug caused by the snapshot system blocking the functions. 
- **Fixed**: 🪲 Bug in settings management. Thanks to danieltobon21 (https://github.com/danieltobon21).
- **Fixed**: 🪲 Bug in the startup load mechanism.



v 2.7.7.294            
<img width="301" height="73" alt="image" src="https://github.com/user-attachments/assets/9b71557a-3fe3-4d29-a31f-256824ec9dcb" />
- **Fixed**: 🪲 Bug with Frames flickering on restore visibility after autohide.  
- **Added**: Auto roll Frames. Each Frame has another (right click selectable) option to auto roll after a predifined period of time.    
- **Improved**: Options window. Control grouping changed through the optiosn winow tabs. Added up/down controls. Controls re-arranged.  
- **Added**: 👻 Desktop elements hide function with option to select whether the desktop elements will hide with the program running or when frames are hidden. 
- **Added**: 🔳 Tweak to turn off round corners on Frames.   
- **Improved**: Portal Frames file watcher engine.
- **Added**: 🔮 'Apply to all' and 'Save to all' for customization screen to apply changes to all existing Frames. Press 'CTRL' key before clicking "Apply" or "Save" https://github.com/limbo666/DesktopFramesPlus/issues/46  
- **Fixed**: 🐜 Program lags under slow .lnk sources bug. https://github.com/limbo666/DesktopFramesPlus/issues/93  
- **Added**: ✴️ Option 'Always on top'. Each Frame has another (right click selectable) option to stay above other windows.  
- **Added**: Toast indication on files drop on portal Frames (copy confirmation to target folder).  
- **Changed**: Hotkeys for profile switching set to disabled by default.  
- **Imporved**: Internal Message Boxes are now draggable.  
- **Improved**: Added hardware-acceleration optimizations to drop the VRAM footprint significantly and prevent the DWM memory leak during Frame creation.
- **Fixed**: 🪲 Bug caused crash on renaming Portal Frames with long name.
- **Fixed**: 🪲 Target file detection bug (once again).  
- **Fixed**: 🐜 Bug on clear dead shortcuts function.  
- **Added**: Sound selection for internal message boxes.  
- **Improved**: Enormous code refactoring.  
- **Added**: Routines to migrate configuration files to new scheme and convert values to new ones.  
- **Fixed**: Restore engine to avoid program stall.  
- **Added**: Simple mouse wait indicator while backing up or restoring.  
- **Fixed**: Some other minor bugs.   


## 2.6.6.234 (Release 11)
- **Added**: ✔️ Support for shortcuts with target spotify (e.g. "spotify:search:rock").
- **Added**: 👻 Auto hide Frames. All Frames can autohide after a user selectable period of time of inactivity.
- **Added**: ⚡Run as different user and Always run as different options for shortcuts (available under icon's `CTRL + right click` menu).
- **Fixed**: 🪲 Bug for Frame not rolling down (https://github.com/limbo666/DesktopFramesPlus/issues/85).
- **Fixed**: 🐜 Crash on tray double click (https://github.com/limbo666/DesktopFramesPlus/issues/75)).
- **Added**:  🎈 Support for position blank spacers (available as option on `CTRL + right click` on any frame area).
- **Added**: 🎈 Focus Frame function (available either on tray menu or by pressing hotkey combination).
- **Improved**: Filter indicator icon on portal Frames follows fade logic of other indicators.
- **Improved**: Portal Frames can be shorted by: Name, Date modified, Type, Size (cycle shorting method by `CTRL + Click` on any area on the portal frame).    
- **Improved**: ☑️ Startup icons extraction proccess. The program now is significantly faster on startup.
- **Added**: Icon indication effect when user tries to `CTRL + drag`, to re-arrange items order on the frame.
- **Fixed**: Bug on `Restore` function.
- **Improved**: frame and tab renaming function.
- **Fixed**: Disabling single instance bug. Now the program can be run as multi instance if needed by tweaking `options.json` file.
- **Fixed**: Startup contents generation for `options.json` files.
- **Improved**: File and folder paths are switched to relative to program location for safer operation and portability.
- **Added**: ✅ Hotkey selection tab on option window. Hotkeys can be selected by user and settings are applied to all profiles. (Program restart required).
- **Added**: ✅ Options to disable hotkeys for Profile switching, Focus frame and Spot Search.
- **Improved**: Icon load strategy adopting Lazy loader logic from https://github.com/SMSMy/DesktopFrames fork.
- **Added**: 🦎 Chameleon mode for Frames color to match wallpaper major color.
- **Added**: 💥 Smart Desktop engine, to move files to specific Portal Frames or folders. Basic rules window and functionality.
- **Fixed**: 🐛 Bug on Portal Frames navigation, where program denied navigation to subfolder with `CTRL + click`
- **Fixed**: 🪲 Bug on first tab elements renaming.
- **Fixed**: 🪲 Bug on export engine for Frame names ending with dots or spaces.
- **Fixed**: 🐛 Bug on size indicator for dimension snap.
- Some other minor fixes.

## 2.6.5.210 (Release 10)
- **Added**: 💥 Profiles<br>
  &nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;🔖Profile Manager<br>
  &nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;🔖Profile Automation - Switches profile based on specific program activation <br>
  &nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;🔖Profile Swicthing Hotkeys - (`CTRL+ALT+[Profile Number]`, `CTRL+ALT+<`, `CTRL+ALT+>`) <br>
- **Changed**: Support files `ProfileOptions.json` is automatically created to manage profile info, `Options.json` moved under profile folder,
- **Added**: Optional `MasterOptions.json` file. This file should be manually created on program root to apply Global Configuration for all Profiles.
- **Changed**: Support folders moved under profile name folder.
- **Fixed**: 🐛 Bug for shortcuts displayed without their original icon.
- **Fixed**: 🐛 Bug for powerpoint origin shorctuts.
- **Added**: Resolution related techniques to restore frame position.
- **Added**: Manual tool to "Screen Bound Frames" available under "Options" > "Tools".
- **Updated**: Backup/Restore engine to support profiles.  

## 2.5.4.188 (Release 9)
- **Added**: ⤵️ Import tab function.
- **Fixed**: 🐛 Tab renaming bug fixed.

## 2.5.4.186
- **Added**: Basic folder navigation for Portal Frames.
- **Changed**: Tab naming pattern.

## 2.5.4.184
- **Changed**: Log engine optimized to reduce file system load.


## 2.5.4.183
- **Changed**: Heart Menu rearranged.
- **Added**: Tab overflow management and navigation mechanism.
- **Fixed**: 🐛 Bug in settings application from the Options window.


## 2.5.4.178
- **Changed**: Massive tab-related adjustments.
- **Changed**: Backup and Export/Import engine updated to support tabs.
- **Fixed**: 🐛 Several minor bugs.


## 2.5.4.172
- **Fixed**: 💊 Visual glitches in various program functions.
- **Fixed**: 🐛 Missing context menu for weblinks dropped into Frames.
- **Added**: 🎨 Icon customization option for shortcuts targeting weblinks. (This one was not easy.)

## 2.5.4.170
- **Added**: 🎨 Icon customization option for shortcuts targeting folders.
- **Added**: Support for rearranging icons on tabs using CTRL + Drag.


## 2.5.4.161
- **Added**: 💥 Tabs❕ 👋 Half of the tabs code was already present, but this release involved a long journey of debugging, stabilizing, and improving functionality to finally bring tabs to life.
- **Fixed**: 🐛 Minor bugs discovered during tab development. Overall program stability improved.
- **Changed**: Backup engine updated. The program now backs up and restores options.json (if selected during restore).


## 2.5.3.155
- **Changed**: 🎨 Customization window for Portal Frames now allows changes to icon size, icon text, etc., which were previously disabled.
- **Changed**: Snap logic improved for better Snap Near Frames functionality.
- **Changed**: 🆒 Right-click menu items on Data Frames are now populated dynamically and displayed only when actions are available.
- **Added**: ☑️ Ability for Portal Frames to display folders with their original customized icons.
- **Added**: ☑️ Daily automatic backup functionality.
- **Added**: ☑️ Cut and Copy options in the right-click menu for Portal frame items.
- **Added**: ☑️ Reset and Clear All Data buttons in Options.


## 2.5.3.145
- **Changed**: Portal frame filters. Added predefined filters. Added a (hidden) option to disable wildcards.
- **Added**: ☑️ Filter history for Portal frame filters.
- **Fixed**: 🐛 Bug in tint application.

## 2.5.3.144
- **Changed**: Initial startup values and Frames. Added a short Note frame on first start for user information.
- **Fixed**: 🐛 Bug in the frame renaming escape mechanism.
- **Added**: ☑️ Tweak to show/hide file extensions on Portal Frames.
- **Added**: ☑️ Filters for Portal Frames.


## 2.5.3.140
- **Added**: ☑️ Tweak to select a key combination for SpotSearch (~, title, space, q, F1)


## 2.5.3.137 Release 8
- **Added**: ☑️ Update checker engine
- **Fixed**: 🐛 Missing functions from drop icon restored.
- **Added**: ⚙️ Additional tweaks to automate icon extraction to desktop on frame deletion and icon removal from desktop on drop to Frames.


## 2.5.3.135
- **Fixed**: 🐛 Frames now are escaping the Windows Snap Assistant. https://github.com/limbo666/DesktopFramesPlus/issues/39
- **Changed**: Portal Frames background image.
- **Added**: ☑️ Controls to new customization functions.
- **Changed**: Options window. Controls re-arranged. Added function to remember last tab used on options menu (during runtime).
- **Changed**: Start with Windows function changed into a more reliable approach. Now registry is used instead of startup folder. This possibly fixes the issue: 🐛 https://github.com/limbo666/DesktopFramesPlus/issues/29
- **Fixed**: 🐛 Failed to save new name bug. https://github.com/limbo666/DesktopFramesPlus/issues/45
- **Added**: Basic support for MS store based apps. This is a bare minimum implementation, no shortcut icon customization support. 🐞 Bugs expected to be found on this. https://github.com/limbo666/DesktopFramesPlus/issues/34
- **Fixed**: 🐛 Bug with program stability. Caused by icon updates and introduced during code migration.
- **Fixed**: 🐛 Bug with lost context menu on frame customization and dead shortcut cleanup. https://github.com/limbo666/DesktopFramesPlus/issues/27
- **Added**: ✨🔎📣 Search pane "SpotSearch" to search and quick launch shortcuts in all data Frames. 🔥📝 Use hotkey ``CTRL+` ``
- **Changed**: 🔩 Some code refactoring.


## 2.5.2.125
- **Fixed**: 🐛 Folder name display for folder with dots on their name.
- **Fixed**: 🐛 Steam shortcuts support finally fixed https://github.com/limbo666/DesktopFramesPlus/issues/25.
- **Added**: Function to override Win + D key combination. Frames now re-appearing after Win + D is pressed https://github.com/limbo666/DesktopFramesPlus/issues/26.
- **Added**: Opacity change effect on Heart menu and Lock icons https://github.com/limbo666/DesktopFramesPlus/issues/31.
- **Added**: Option to select Menu icon and Lock icon (4 icons for each one) https://github.com/limbo666/DesktopFramesPlus/issues/31.
- **Added**: Option to set shortcut to "Always run as administrator".
- **Added**: Option to disable sound globally. 🔇 Requested on https://github.com/limbo666/DesktopFramesPlus/issues/40.
- **Added**: 🎇 Note Frames (still a bit buggy but working).
- **Changed**: Double click on frame title scrolls up/down. Ctrl + Click enters rename mode. Requested on https://github.com/limbo666/DesktopFramesPlus/issues/38.




## 2.5.2.111 Release 7
- **Added**: Program made single instance (with a twist 😃).
- **Added**: "Clear Dead Shortcuts" right click option to remove all not valid shortcuts from a frame.
- **Added**: "Send To Desktop" right click option to copy a shortcut to desktop (📝 Use CTRL + right click).
- **Added**: "Copy and Paste" options to copy items across Frames.
- **Fixed**: 🐛 All forms were redesigned and made dpi aware to work under monitors with scaling enabled.
- **Added**: Message boxes accepted Enter and Esc as validation.
- **Added**: Variables can be set on `options.json` to manual tweak program. 🐉 See [tweaks](https://github.com/limbo666/DesktopFramesPlus/blob/main/tweaks.md).
- **Changed**: Target launch mechanism. This probably will fix most common launch errors. https://github.com/limbo666/DesktopFramesPlus/issues/24
- **Changed**: 🔨🔩🔧 Another source code refactoring.
- **Added**: Option to disable frame scrollbars. https://github.com/limbo666/DesktopFramesPlus/issues/21
- **Fixed**: 🪲 🐛 Edit icon panel. Now arguments editing, icon preview, restore default settings bugs are eliminated.




## 2.5.2.95
- **Fixed**: 🐛 🪲 A majority of minor bugs and annoyances


## 2.5.2.86
- **Changed**: Major changes to existing windows messages and other forms.
- **Changed**: 🔨🔩🔧 Another massive source code refactoring.
- **Added**: Customize window, available on frame context menu of each frame that allow user to tweak all available options.
- **Removed**: ❌ Customization submenus for effects and colors from context menu.
- **Fixed**: 🐛 Bug on Unicode folder icon.

## 2.5.1.75
- **Added**: Error Handles on JSON loading for better stability against corrupted `.json` files
- **Changed**: Portal Frames are named after the target folder upon creation.
- **Changed**: Minor interface improvements for systems with resolution scaling enabled.
- **Fixed**: 🐛 Handling of shortcuts with unicode characters.
- **Changed**: Improved stability of filesystem watcher for portal Frames.
- **Added**: `Rename` option for files on portal Frames.
- **Added**: Lot of tweaks user can set by editing JSON files.



## 2.5.1.70
- **Changed**: 🔨🔩🔧 Major code refactoring.
- **Added**: 🎇 Four new launch effects.

## 2.5.1.67
- **Added**: Function to re-order icons within a frame (https://github.com/limbo666/DesktopFramesPlus/issues/15). 📝 Use `CTRL + drag`.


## 2.5.1.65
- **Changed**: `Delete frame` option moved to Heart context menu
- **Fixed**: 🐛 Bug on handling shortcuts targeting web links.
- **Added**: New icon for shortcuts targeting web links.
- **Changed**: Target check mechanism to prevent errors.
- **Added**: Indicator for network based files.


## 2.5.1.64
- **Added**: Rollup function when `Ctrl + Click` on frame title (📝 Use CTRL + click).
- **Added**: Function to filter hidden files on Portal Frames (request https://github.com/limbo666/DesktopFramesPlus/issues/13 and possibly fixing https://github.com/limbo666/DesktopFramesPlus/issues/14 as well).


## 2.5.1.58 Release 6
- **Added**: Option to show/hide tray icon (requested on https://github.com/limbo666/DesktopFramesPlus/issues/9). Attention: Hiding tray icon means you don't have access to: showing hidden Frames and hiding/showing Frames by double clicking on tray icon.
- **Added**: Option to show/hide portal Frames watermark (requested on https://github.com/limbo666/DesktopFramesPlus/issues/11).
- **Added**: Option to use recycle bin when deleting files or folders using portal Frames right click menu.
- **Added**: Lock function to Frames (requested on https://github.com/limbo666/DesktopFramesPlus/issues/9).
- **Changed**: 🔨🔩🔧 Large refactoring on Log code to organize and filter logs.
- **Changed**: Options window redesigned for better user experience.
- **Fixed**: 🐛 Bug on custom message box with wrong color selection.
- **Added**: "Peek Behind" right click selection to make Frames to reveal desktop contents behind them for 10 seconds.



## 2.5.1.42
- **Fixed**: 🐛 Bug on `Portal Frames` created by misuse of FileSystemWatcher. The program now updates target files as renamed, removed. https://github.com/limbo666/DesktopFramesPlus/issues/3
- **Added**: Context menu items for `Portal Frames` and items. Now user is able to copy target file path or shortcut destination path and open `Portal frame` target folder from right click.




## 2.5.1.40
- **Fixed**: 🐛 Bug on `Start with Windows`. The program now displays shortcuts correctly https://github.com/limbo666/DesktopFramesPlus/issues/6
- **Fixed**: 🐛 Bug with `Options` and `About` screen that misplaced controls on scaled displays https://github.com/limbo666/DesktopFramesPlus/issues/5
- **Added**: Function to display Frames which are saved out of screen bounds (restored from other systems).


## 2.5.1.37 - Release 3
- **Added**: Snap to Dimension function for better size alignment
- **Added**: Export frame and Import frame options to help move Frames across systems. Few exported Frames can be found [here](https://github.com/limbo666/DesktopFramesPlus/tree/main/Exported%20Frames)
- **Added**: Ability to get icons from dll libraries or executables on under `Edit` Requested on https://github.com/limbo666/DesktopFramesPlus/issues/1
- **Changed**: All message boxes changed to internal themed ones to follow mouse position across multimonitor systems
- **Changed**: Some theming correction on message boxes.
- **Added**: Sound on custom message box appearance.


## 2.5.0.30
- **Added**: Restore for previously backed up configurations
- **Added**: Reload all Frames function
- **Added**: Tooltips on options window
- **Added**: Restore hidden Frames to their hidden status on startup
- **Added**: Temporarily hide function for all Frames (show desktop) on tray icon double click, restore with double click


## 2.5.0.26
- **Changed**: Background color codes
- **Added**: More background colors
- **Added**: More launch effects (I ♥ Elastic)
- **Fixed**: 🐛 Bug on context menus items unchecking behavior
- **Fixed**: 🐛 Bug on customization where changes were not applied into Frames under same name
- **Added**: Random name generator for new Frames instead of the dull "New frame"
- **Added**: Custom delete confirmation message box


## 2.5.0.23
- **Added**: ❤️ Heart menu to separate right click menu item on Frames
- **Added**: Function to undo frame deletion (Restore frame)
- **Fixed**: 🐛 Bug on frame removal causing program to crash
- **Changed**: Lot of menus, descriptions, and other visual elements changed.
- **Added**: Number overlay on tray icon that indicates number of the hidden Frames


## 2.5.0.18
- **Added**: Custom animation selection for each frame
- **Added**: Custom background color selection for each frame
- **Fixed**: 🐛 Bug on frame movement across multiscreen systems (https://github.com/limbo666/DesktopFramesPlus/issues/2)
- **Changed**: Start with windows option moved under `Options` window
- **Fixed**: Passing argument in `Run as administrator` selection
- **Fixed**: 🐛 Bug on portal Frames causing program crash on startup when target folder is missing
- **Changed**: Code improvements on log function
- **Added**: Basic `Hide` function for each frame


  ## First release 🔥
- **frame JSON File** now placed in the same directory as the executable
- **First frame Line** is created automatically during the first execution
- **Program Icon** added
- **Error Handlers** for Move actions, Program execution, Empty or invalid JSON files
- **Tray Icon** indicates the application is running
- **Program Exit Option** in the tray icon’s context menu
- **New frame Creation** at mouse location for intuitive placement
- **About Screen**
- **Shortcuts no longer depend** on original shortcut files
- **Execution Arguments** of original shortcuts are preserved
- **Target Type Detection** with proper error handling
- **Visual Effects** on icon click and icon removal
- **Right-Click Context Menu for Icons** with: Run as Administrator (when applicable), Copy Path, Find Target
- **Folder Icon Appearance** fixed
- **Broken Link Detection** on startup and updated every second
- **Automatic JSON Format Updater** for existing .json
- **Frames No Longer Take Focus** from other windows when clicked
- **Options Window** to: Enable/disable snap function, Set tint level, Select base color
- **Options Saved** in `options.json`
- **Manual Backup Mechanism**: Saves Frames and shortcuts to a `backups` subfolder
- **Logging Option** for diagnostics
- **Selectable Launch Effects**: Zoom, Bounce, Fadeout, SlideUp, Rotate, Agitate
- **Run at Windows Startup** option


---
