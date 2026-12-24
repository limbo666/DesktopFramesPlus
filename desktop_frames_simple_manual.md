# Desktop Frames + User Manual


<div style="width:20%; margin: auto;">


</div>


## Overview

Desktop Frames + is a powerful desktop organization tool that creates virtual "Frames" on your desktop, allowing you to group and organize icons in a clean and convenient way. Think of Frames as visible containers that help you organize your desktop shortcuts, files, and folders into logical groups.

---

## Getting Started

### System Requirements

- Windows 10 or Windows 11 operating system
- Microsoft .NET 8 Desktop Runtime


### First Launch

When you first start Desktop Frames +, the application will:

1. Create its shared settings and the Default profile.
2. Add a tray icon and create the starter frames on a fresh installation.

---

## Core Features

### 1. Creating Frames

**What are Frames?**
Frames are containers on your desktop that group related shortcuts and files together. You can think of them as boxes that keep your desktop organized.

**Frame types**

- **Data Frames** group shortcuts to apps, files, folders, and websites. Use tabs to keep multiple groups in one frame.
- **Portal Frames** mirror a folder and offer navigation and filters.
- **Note Frames** display and autosave text, support Markdown, and can schedule alarms.
- **Plugin Frames** display widgets available in the New Frame menu.

**Create or rename a frame**

1. Open the heart menu on an existing frame and choose the frame type to create. You can also create a frame from the tray.
2. Hold **Ctrl** and click the title to rename it. Press **Enter** or click outside the editor to finish.

To draw a frame, hold **Ctrl + Shift** and drag on an empty part of the desktop. Choose a name and a Data or Note Frame. Find the switch in **Desktop & Layout** and change the modifier in **Hotkeys**.

### 2. Adding items

Drag a shortcut, file, folder, or web link onto a Data Frame to add it to the active tab. You can also open `shell:AppsFolder` in Explorer and drag a Microsoft Store app directly into a Data Frame. You can also drag This PC and Network from the desktop into a Data Frame. Data Frames can hold Windows shortcuts such as `.lnk` and `.url` entries, including shortcuts to network locations, Steam, and Spotify.

### 3. Moving, copying, and exporting items

- **Reorder:** Hold **Ctrl**, drag a shortcut, and release where the insertion marker appears in the same Data Frame.
- **Move between frames:** Hold **Ctrl** and drop the shortcut at the marker in the destination Data Frame's active tab. **Move to...** in the shortcut menu also lets you choose a destination.
- **Export a copy:** Hold **Ctrl** and drop the shortcut on the desktop or in an Explorer folder. The original entry stays in its frame.
- **Put into a folder:** Hold **Ctrl** and drop the shortcut on the middle of a folder icon in a Data Frame. The icon is highlighted; its left and right edges still reorder.
- **Drag options:** Under **Options → Frame Behavior → Dragging shortcuts**, choose **Ctrl**, **Shift** or no modifier, and whether dropping into a folder copies the shortcut (default) or moves it out of the frame.
- **Copy and paste:** Select **Copy Item** on the shortcut, then choose **Paste Item** from the destination frame's context menu.

---

## Customization Options

### 1. frame Appearance

Right-click the frame title bar and choose **Customize...**. **Apply** updates the current frame immediately. **Save** applies and closes. Hold **Ctrl** when clicking **Apply** or **Save** to copy applicable settings to other frames.



**frame Settings:**

- **Custom Color**: Choose from 13 preset colors (Red, Green, Teal, Blue, Bismark, White, Beige, Gray, Black, Purple, Fuchsia, Yellow, Orange)
- **Custom Launch Effect**: Customize the effect on icon click. See Launch Effects below
- **Border Color**: Customize the frame border appearance
- **Border Thickness**: Adjust border width (0–5)

**Title**

- **Title Text Color**: Change frame title color
- **Title Text Size**: Small, Medium, or Large
- **Bold Title Text**: Make frame titles bold

**Icons**

- **Icon Size**: Tiny (24px), Small (32px), Medium (40px), Large (48px), Huge (64px)
- **Icon Spacing**: Adjust space between icons (0-20 pixels)
- **Text Color**: Color for item labels
- **Disable Text Shadow**: Remove shadow effects from text
- **Grayscale Icons**: Convert all icons to grayscale

### 2. Launch Effects

When you click on items in Frames, choose from these visual effects:

- **Zoom**: Items grow before launching
- **Bounce**: Items bounce up and down
- **FadeOut**: Items fade away
- **SlideUp**: Items slide upward
- **Rotate**: Items spin before launching
- **Agitate**: Items shake vigorously
- **GrowAndFly**: Items grow and fly off screen
- **Pulse**: Items pulse with light
- **Elastic**: Items stretch elastically
- **Flip3D**: Items flip in 3D space
- **Spiral**: Items spiral outward
- **Shockwave**: Creates a shockwave effect
- **Matrix**: Matrix-style digital rain effect
- **Supernova**: Explosive light effect
- **Teleport**: Items teleport with particle effects


## Move and resize frames

Drag the title to move the frame. Resize an unlocked, expanded frame from any edge or corner. Cyan guides show nearby edges as you resize. **Enable Snap Near Frames** aligns close edges. **Enable Dimension Snap** rounds free resizing to ten-unit increments.

Under **Options → Desktop & Layout**, choose a **Screen edge gap** and a **Gap between frames**. Both accept 0–16. The screen-edge gap defaults to 0 for flush placement. The frame gap defaults to 10 and also sets the spacing in existing docked stacks.

### Notes

Click in a Note to edit it. Changes autosave. After five seconds without editing, the editor blends into the frame. Clicking or typing brings back the editing appearance. Right-click the Note and choose **Text Format** to set font, word wrap, spell check, and **Idle text color**. The preview shows the resulting color, including any contrast adjustment.

New notes have Markdown enabled by default. Use the editor's context menu to format text, or use the title menu to switch Markdown on or off. In preview, links can open directly.

Choose **Alarm…** from the Note title menu to set a one-time, repeating or countdown reminder. Use the bell to check its status, snooze it or change the schedule. Alarms run while Desktop Frames + is open in the active profile.

## Customize Shortcuts

You can check and change the icons properties by right clicking the icon and selecting "Edit..."

In the edit window you can set name, target path, arguments and icon for the shortcut. Note: The program supports ICO, EXE and DLL files as icon sources. Choose **Built-in Icons** for included artwork.

From the Data Frame context menu, **Add Custom Command** also adds spacers, action tiles and live system meters. Frame actions can target a single frame, selected frames, or all Data, Note, Portal or Widget frames in the active profile.



## Manage Invalid Shortcuts

The icons on the Frames which are targeting files and folders are getting continuously checked for target validity. If target is missing or it is not accessible an icon indicate that this shortcut is not functioning, so you can check the target and fix it or delete the dead shortcut. You can right click on this icon and select "Remove".   

**Clear Dead Shortcuts:** If you want to remove all dead shortcuts within a frame with just one move right click on the frame and select "Clear Dead Shortcuts"



## Convenient Usage Functions

**Hide a frame:** Right-click it and choose **Hide frame**. Use **Show Hidden Frames** in the tray menu to bring it back.

**Peek Behind:** Right-click a frame and select **Peek Behind** to temporarily access the desktop behind it. A countdown appears until the frame returns.

**Hide/Unhide All Frames**: Double click the tray icon. All Frames will toggle. Note: This function doesn't change the status of hidden Frames with teh above mentioned "Hide frame" function.

**Roll up or expand:** Double-click the title to switch between a compact header and the original frame size. Enable **Auto Roll** in the frame menu to collapse the frame on idle and expand it on hover.

**Lock a frame:** Click the shield in the top-right corner to lock the frame position and size. You can still roll it up or expand it.



## Advanced usage

Right clicking any shortcut the following usage options are available:
**Run as Administrator :** Executes the target program using administrator rights. Note: This uses also the passed arguments on the icon.

**Always run as Administrator :** Marks the shortcut to be executed using administrator rights on each launch. Note: This uses also the passed arguments on the icon.

**Copy Path -> Folder Path** : Copies the target folder path

**Copy Path -> Full Path** : Copies the target file path

**Open target folder** : Open target folder in file explorer



## Search

Triple-click an empty area of a frame or press the SpotSearch hotkey to find shortcuts across Data Frames, including hidden frames. Set the hotkey in **Options → Hotkeys**.

## Import/Export Frames

Click on the heart ❤️ menu and select "Export this frame" to export a frame into a  *.frame file.  This file will be exported into "Exports" subfolder on program path.
To import a frame exported previously click on the heart ❤️ menu and select "Import a frame", browse for a *.frame file and import it. You can also drop a `.frame` file onto a frame. Import uses the saved position and size where the connected displays allow it.



---

## Application Settings

Access settings through the system tray icon → "Options". Use the search box or **Ctrl + F** to find controls. **Apply** keeps Options open and **Save** closes it.

### General

- **Start with Windows** launches the app when you sign in.
- **Allow multiple instances** applies on the next launch. Use separate profile folders when running instances in parallel.
- **Language** follows Windows or uses the language you choose.

### Desktop & Layout and Appearance

**Desktop & Layout** includes desktop drawing, desktop icon visibility, snapping gaps and **Snapshots** for saved display layouts.

**Appearance** includes frame tint, default color, **Chameleon Mode**, glass presets, **Glass FX Creator**, and Data Frame icon alignment.

### Other tabs

- **Effects** controls launch and icon hover effects and the tray, idle and optional startup transitions.
- **Frame Behavior** controls single-click launch, auto-hide, idle fading, auto-roll delay, scrollbars and idle frame headers. Hover to reveal dimmed header controls.
- **Profiles & Rules** and **Hotkeys** handle profiles, Desktop Organizer rules and keyboard shortcuts.
- **Integration & Privacy** contains the CLI connection test, command history and [optional usage statistics](UsageStatisticsPrivacy.md).
- **Backups & Tools** provides backup, restore, cleanup and the Portal Recycle Bin setting. Restoring a backup uses its saved frame positions.
- **Diagnostics** contains the application and cleanup logs.

---

## Troubleshooting

### Configuration issues

Back up the installation before editing settings. A missing profile options file is recreated with defaults. If shared settings are missing or damaged, check the available backup and legacy files. See [Settings and JSON tweaks](tweaks.md) for the file layout, optional unified settings, and recovery steps.

### Portal issues

Check that the target path exists and is accessible. If a filter is active, clear it to see the current folder contents.

### Performance or display issues

Try a lighter launch effect or turn off detailed logging when you finish troubleshooting. When reporting a display issue, include the monitor layout and Windows scaling used.

---

## Tips for Best Use

### Organization Strategies

**By Category:**

- Create Frames for different types of applications (Games, Work, Utilities)
- Use color coding to visually distinguish categories
- Keep related items together for easy access

**By Frequency:**

- Place frequently used items in easily accessible Frames
- Use larger icon sizes for important applications
- Consider using launch effects for visual feedback

**By Project:**

- Create temporary Frames for specific projects

- Include all related files, documents, and tools

  

---

## Technical Information

### File locations

- `AppOptions.json` is beside the executable and holds shared settings and profile metadata.
- `Profiles/<name>/options.json` holds individual preferences. An optional `MasterOptions.json` beside the executable supplies unified preferences for every profile.
- `Profiles/<name>/frames.json` stores that profile's frames and content. Its `Shortcuts`, `Backups`, and `Layouts` folders hold shortcut files, backups, and saved layouts.
- Use **Options → Diagnostics → Open Log** to find the desktop application log.

Desktop Frames + runs on .NET 8 with WPF and Windows Forms. See the [settings guide](tweaks.md) for migration and recovery details.

---

### Version Information

The application version is displayed in the About dialog, accessible through the system tray menu. This information is useful when reporting issues or checking for updates.

---

*This manual covers the core functionality of Desktop Frames +. The application includes many additional features and customization options discoverable through exploration and experimentation.*

*Ctrl + Click is your friend* <br>


Nov 2025 Nikos Georgousis
Hand Water Pump
