
# Desktop Frames + | Tips & Tricks

Welcome to the hidden features guide. This document highlights advanced functionality and "power-user" shortcuts to help you get the most out of Desktop Frames +.

---

## The Power of the CTRL Key
The `CTRL` key acts as a "modifier" that reveals advanced context menus and shortcuts. When in doubt, try holding `CTRL`.

* **Rename:** `CTRL + Left Click` on a frame title to rename it.
* **Arrange Icons:** Hold `Ctrl` and drag an icon to the insertion marker in a Data Frame.
* **Move a shortcut between frames:** Keep holding `Ctrl` and drop it in the destination Data Frame's active tab.
* **Export a copy:** Hold `Ctrl` and drop a shortcut onto the desktop or into an Explorer folder. The shortcut in the frame stays available.
* **Put a shortcut into a folder:** Hold `Ctrl` and drop it on the middle of a folder icon. Choose another key, no key, or moving instead of copying under **Options → Frame Behavior**.
* **Frame Icons Export:** `CTRL + Right Click` an empty area inside a frame to access hidden administrative tools (e.g., *Export all icons to desktop*).
* **Portal Navigation:** `CTRL + Left Click` a folder inside a **Portal Frame** to navigate into that folder within the same frame, rather than opening a new Windows Explorer window.
* **Portal Frame Naming:** `CTRL + Right Click` and select "Name Frame After Target Path" renames Portal Frame to target path.
* **Add a spacer or action tile:** Right-click a Data Frame and choose **Add Custom Command**. Pick a blank or dot spacer, an app action, or a live system meter.
* **Export all shortcuts from a frame:** `CTRL + Right Click` any area on a data frame and select "Export all icons to desktop" 
* **Export a single shortcut:** `CTRL + Right Click` an icon and select "Send to desktop"
* **Run as different user:** `CTRL + Right Click` an icon and select "Run as a different user"  (v2.6.5.222 and later)

 ---

## Portal Frame Filters
Click the **Filter Icon** (located next to the Lock icon) to toggle the filter bar. Filters allow you to dynamically control which files are visible.

### Usage & Syntax:
* **Wildcards:** Use `*` to match patterns (e.g., `*.txt` displays only text files).
* **Multi-Filter:** Separate multiple formats with commas (e.g., `*.mp4, *.avi`).
* **Negative Filtering:** Use the `>` prefix to exclude specific terms.
    * *Example:* `*.mp3, >*live*` (Shows all MP3s EXCEPT those with "live" in the filename).
* **Persistent State:** Filters stay active until cleared. An **orange indicator** signifies an active filter. Use the **"X"** on the right of the bar to reset.


---

## SpotSearch

Triple-click an empty area of a frame or press the configured SpotSearch hotkey. The default is `Ctrl + ~` on a US keyboard. Search includes shortcuts in hidden frames. Use **Options → Hotkeys** to change the key.

---

## Line up your frames

* Drag the title to position the frame. In **Options → Desktop & Layout**, **Screen edge gap** sets the distance from the usable monitor edge and **Gap between frames** sets the spacing between snapped frames. Use zero for flush edges or touching frames.
* Resize an unlocked, expanded frame from any edge or corner. Cyan guides show nearby frame edges. **Snap Near Frames** makes close edges align, and **Dimension Snap** rounds free resizing to ten-unit increments.
* Snap a frame below another to dock it. A child can dock under two overlapping parents and follows the lowest bottom edge when a parent rolls or resizes.
* Under **Options → Frame Behavior → Idle frame headers**, choose **Dim titles** or **Hide titles** for a quieter desktop. Hover to reveal the controls. Rolled frames keep the title readable, and locked frames keep the shield visible.

---

## Show Frames above all open windows
To quick show all Frames above your open windows use `WIN + Shift + D` 

---

## Focus Frame (v2.6.5.218 and later)
Use the dedicated menu to select which frame should bring to the front. Press hotkey combination `Ctrl + Alt + Z` (default) or use the "Focus Frame..." tray menu item.  
Double click a frame name on the list or select the name and click on "Focus Frame" button 


### Profiles
Profiles offering multiple configuration switching. It is a flexible method to switch icon collections between work and home, desk and presentation, work and fun or whatever mode you like to switch to.  
Profiles are the best way to keep your desktop organized and grouped according to your needs.  
Profiles can be created by using tray menu items, and/or the profile manager.   

  
Use the tray to switch profiles, or enable profile hotkeys in **Options → Hotkeys**. The default shortcuts use `Ctrl + Alt + 0–9` for a profile number, `Ctrl + Alt + .` for the next profile, and `Ctrl + Alt + ,` for the previous one.

  Profile Manager  
   - Profile manager can help you switch, arrange, delete and rename profiles.  

  Profile automation
   - This is a flexible feature that can automatically make Desktop Frames switch profile according to a selected program activity. Select the window you want to detect on profile automation and create the rule you want.   
   - Switch to the profile can be permanent or while the program is active.  
   - Profile automation can be turned off and on via tray menu or options window.  
  

### Smart Desktop  (v2.6.5.225 and later)
 - This is an advanced file manager for desktop which can work in the background and move files to specific folder by checking their file extension or filename.  
 - Rules can be set on "Smart Desktop Rules" window.  
 - Multiple rules can be set and notification for every successful run can be shown on the lower right screen corner to inform user that files have been moved.
 - The Smart Desktop Auto-Organize can be enabled and disabled by tray icon menu or by options window.
 - Rule priority can be set by arranging the rule order on "Smart Desktop Rules" window.  
 

---

## Find a setting quickly

Open Options and press `Ctrl + F`. Search for a setting by name, then select the result to open its category and highlight the control. Use **Apply** to update the app while keeping Options open.

## Advanced JSON tweaks

For the file layout, recovery steps, and advanced keys, see [Settings and JSON tweaks](tweaks.md). Use **Options → Hotkeys** for SpotSearch and **Options → General** for the instance policy and **Options → Desktop & Layout** for snap gaps.

## Use Desktop Frames from PowerShell or an AI tool

Enable local CLI access in **Options → Integration & Privacy**, then use **Test connection**. See the [CLI guide](CLI.md) for commands, examples, and history.

---
