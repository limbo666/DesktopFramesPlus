<h1 align="center">Desktop Frames +</h1>
<p align="center"><i>Organize your desktop like magic!</i></p>
<p align="center">
<img src="https://img.shields.io/github/downloads/limbo666/DesktopFramesPlus/total?style=flat-square" alt="Total Downloads"/>
<img src="https://img.shields.io/github/stars/limbo666/DesktopFramesPlus?style=flat-square" alt="Stars"/>
  <img src="https://img.shields.io/github/forks/limbo666/DesktopFramesPlus?style=flat-square" alt="Forks"/>
  <img src="https://img.shields.io/github/issues/limbo666/DesktopFramesPlus?style=flat-square" alt="Issues"/>
   <img src="https://img.shields.io/github/last-commit/limbo666/DesktopFramesPlus?style=flat-square" alt="Last Commit"/>
</p>

<p align="center">

  <img width="150" height="150" alt="Desktop Frames150" src="https://github.com/user-attachments/assets/a88f7771-8ae8-4be8-86dc-4e8aabfa5a77" />

</p>


## Welcome to Desktop Frames + 

Desktop Frames + turns the Windows desktop into a structured workspace with tabbed shortcuts, live folder Portals, Notes and desktop widgets. Use profiles to switch between different layouts.




### 🖕 ⭐🚢🏗️

## Support Me
Your support is the reason this tool exists.  

If this project has helped you, please consider supporting its development! Your contribution directly impacts how fast and far this project grows.

Maintaining and improving this tool takes time, effort, and resources. Donations help me:
- Dedicate more time to fixing bugs and adding features
- Cover the cost of tools (like AI assistance that speeds up development)
- Stay motivated and keep pushing the project forward

Your support literally drives the pace of development! Even small contributions mean a lot. Thank you for keeping this project alive and evolving!

### Continuous Support
If you'd like to become a regular supporter, Liberapay is a zero-fee platform designed for recurring open-source donations:

[![Support via Liberapay](https://liberapay.com/assets/widgets/donate.svg)](https://liberapay.com/limbo/donate)

### One-Time Tip
If you prefer to make a single, one-time contribution, you can use PayPal:

[![Donate](https://raw.githubusercontent.com/limbo666/DesktopFramesPlus/refs/heads/main/Images/paypal.png)](https://www.paypal.com/donate/?hosted_button_id=PPLWC66UC8Q42)



##  Version History  
**$\color{green}{\text{The list of changes is moved here:}}$**    
https://github.com/limbo666/DesktopFramesPlus/blob/main/VersionHistory.md

## Manual

[Simple user manual](desktop_frames_simple_manual.md) · [Tips & Tricks](TIPS.md) · [Settings and JSON tweaks](tweaks.md) · [Command-line guide](CLI.md)

Read the manual and tips before opening an issue. See [Usage statistics and privacy](UsageStatisticsPrivacy.md) for what the optional statistics collect and what you can share.

## Features

-   **Multiple Frame Types:** Create Data Frames for shortcuts, Portal Frames for live folder contents, Note Frames for autosaved text, and Plugin Frames for desktop widgets.
-   **Tabs Engine:** Keep your desktop clean by organizing shortcuts into multiple tabs within a single frame, complete with tab overflow management.
-   **Workspace Profiles:** Create independent layouts for different workflows (e.g., Work, Gaming). Switch profiles manually via hotkeys, or use Profile Automation to switch automatically when specific programs are launched.
-   **Smart Desktop Engine:** Automatically sort and move incoming files into specific Portal Frames or folders based on custom user rules.
-   **SpotSearch:** Triple-click an empty area of a frame or use the configurable hotkey to search shortcuts across your frames, including hidden frames.
-   **Dynamic Visibility:** Temporarily "Peek Behind" frames to see the desktop, "Rollup" frames to hide their contents, or enable Auto-hide to conceal frames after a period of inactivity.    
-   **Focus Mode:** Highlight a specific frame using the tray menu or a hotkey combination. 
-   **Windows Shortcuts:** Use files, folders, web links, Microsoft Store apps, Steam, and Spotify shortcuts. Drag Store apps directly from `shell:AppsFolder` into a Data Frame.
-   **Theming:** Customize individual frame background colors, set global tint levels, or use **Chameleon Mode** to automatically match your frames to your wallpaper's dominant color.   
-   **Launch Animations:** Select from multiple visual effects (Zoom, Bounce, Fadeout, SlideUp, Rotate, Elastic) when launching applications.
-   **Precision Layouts:** Move frames flush to a screen edge or set a gap. Resize from any edge or corner, align with guides, and dock frames into stacks.
-   **Shortcut Dragging:** Use `Ctrl + Drag` to reorder shortcuts, move them between Data Frames, drop them on a folder icon, or export them to Explorer. Choose the key and whether a drop copies or moves under **Options → Frame Behavior**.
-   **Idle Appearance:** Reveal quieter headers on hover. Notes fade into the frame theme after editing and let you preview the idle text color.
-   **Interface Languages:** Choose an interface language in **Options → General** or follow Windows.
-   **Local CLI:** Control frames, notes, shortcuts, profiles, layouts, and Desktop Organizer rules through `dfp.exe`. Enable access and test the connection under **Options → Integration & Privacy**.
-   **Icon Customization:** Choose built-in artwork or assign an icon from an executable, DLL, or image file.
-   **Automated Backups:** Features a daily automatic backup mechanism that saves your layouts, configurations, and shortcuts.   
-   **Export & Import:** Export individual frames and restore them from the menu or by dropping a `.frame` file onto a frame.
-   **Glass and Effects:** Choose a glass preset or design your own with Glass FX Creator. Select separate tray and idle transitions and optionally animate frames at startup.
-   **Notes and Alarms:** Format notes with Markdown, follow links in preview, and set one-time, repeating or countdown alarms.
-   **Custom Commands and System Meters:** Add app actions and frame group controls or display live CPU, memory, GPU, disk, network and battery readings inside Data Frames.
-   **Layout Recovery:** Save display snapshots and restore backed-up frame positions. A recovery snapshot is saved before startup moves frames from a missing monitor.
-   **Fully Portable:** Utilizes relative paths for files and folders to ensure seamless operation across different environments.


---

## Download

Get the current package from [Releases](https://github.com/limbo666/DesktopFramesPlus/releases).

---

## Installation

> Windows 10 or 11  
> Microsoft .NET 8 Desktop Runtime

- Extract the whole release package into a folder you can write to.
- Run `Desktop Frames.exe`. The app creates its configuration on first launch.
- For command-line access, keep the four `dfp` files from the ZIP together beside the desktop app and follow the [CLI guide](CLI.md).

## Update an existing installation

1. Exit Desktop Frames + from the tray and back up its folder.
2. Extract the new program files over the existing installation. Keep your `Profiles` folder and configuration files.
3. Run `Desktop Frames.exe`. The first launch migrates legacy shared settings and profile metadata into `AppOptions.json`.
4. Check your profiles and frames before retiring the backup.

Public update notices open the GitHub release page. Download and restart is available for signed developer testing.

Individual settings live in each profile. A valid, optional `MasterOptions.json` supplies one set of preferences for all profiles. [Settings setup and recovery](tweaks.md#settings-files).

---

## Build from source

From the `Code` folder, run `.\Build-Release.ps1` in PowerShell 7 with Visual Studio's .NET desktop development workload and the .NET 8 SDK installed. The script builds the app, CLI and updater and prints the complete output folder under `.artifacts\Release`.

---

##  License

Desktop Frames + is licensed under the [MIT License](License.md). The [original BirdyFences MIT notice](Code/Licenses/BirdyFences-MIT.txt) and [Markdig license](Code/Licenses/Markdig-LICENSE.txt) are included.

---

##  Credits

Developed and continuously expanded by Nikos Georgousis.  
Original spark: **BirdyFences** by HakanKokcu.  
Markdown rendering uses **Markdig** by Alexandre Mutel. [AppDock by samoray22](https://github.com/samoray22/AppDock) provided visual inspiration for frame transitions.  
Hand Water Pump 2025-2026
