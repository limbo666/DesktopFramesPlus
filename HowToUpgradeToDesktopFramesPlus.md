### How to Upgrade to Desktop Frames + (Without Losing Your Setup)

<img width="301" height="73" alt="image" src="https://github.com/user-attachments/assets/dc2c2d8e-586a-41f0-87fe-d766e7fe3cd2" />


The utility has been officially renamed to **Desktop Frames +**.

Because this is a portable application, upgrading does not require an installer. Keep a backup of the old folder until you verify the new copy.

Follow these steps to migrate your setup:

**Step 1: Shut Down the Old App** Ensure your current version of the program is completely closed. Right-click the icon in your Windows system tray and select Exit.

**Step 2: Prepare Your New Folder** Extract the new **Desktop Frames +** files anywhere on your computer. Because the app is 100% portable, you can name this new installation folder whatever you prefer (for example: `C:\Tools\DesktopFrames`).

**Step 3: Transfer Your Profile Data** Open your **old** program folder. Copy the following items if present:

-   The entire `Profiles` folder _(This contains all your individual profile configurations, layouts, shortcuts, and backups)_
    
-   `AppOptions.json` _(Shared settings and profile information)_
-   `ProfileOptions.json` _(Profile information from older releases)_
-   `MasterOptions.json` _(Optional settings shared by all profiles)_
-   `GlassPresets.json` _(Custom glass appearances)_
    

Paste these items directly into your **new** Desktop Frames + folder. If prompted, choose to overwrite/replace any existing files.

**Step 4: Launch and Let It Upgrade** Run the new application executable.

On first launch, Desktop Frames + reads your profiles and migrates older shared settings into `AppOptions.json` when needed. Verify your layouts and the targets of shortcuts and Portals. If you use **Start with Windows**, confirm the startup entry points to the new folder.

**Step 5: Clean Up** Once you have verified that your frames and shortcuts are displaying correctly, you can safely delete your old program folder.
