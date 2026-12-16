# TWEAKS

## Settings files

Desktop Frames + creates its configuration on first launch. For normal per-profile settings, use the app as usual and leave `MasterOptions.json` absent.

| File | What it holds |
| --- | --- |
| `AppOptions.json` beside the executable | Shared preferences such as language, hotkeys, logging, and the instance policy. Its `Profiles` section holds the profile list, active profile, and profile-switch rules. |
| `Profiles/<name>/options.json` | Individual preferences for that profile, including appearance, snap gaps, and Smart Desktop options. |
| `MasterOptions.json` beside the executable | Optional unified preferences for every profile, including shared startup preferences. |
| `GlassPresets.json` beside the executable | Custom glass presets shared by the installation. Use Glass FX Creator to edit them. |
| `AppOptions.json.bak` | The previous valid shared settings after an update to `AppOptions.json`. |

Settings that belong to Windows, such as startup and desktop context-menu registrations, still use the registry. After moving a portable installation, use **Start with Windows** in **Options → General** to register the intended copy. The app asks before replacing another copy's startup entry.

## Use one set of options for all profiles

1. Exit Desktop Frames + and back up the installation folder.
2. Start from the chosen profile's `options.json`. Add the keys from the `Application` section of `AppOptions.json` at the top level. If a key appears twice, use the shared value from `AppOptions.json`.
3. Save the result as `MasterOptions.json` beside `Desktop Frames.exe` and start the app. The Options window saves changes to the master file while it is active.

A valid master file activates unified settings. Omitted settings use built-in defaults. Values that fail validation fall back to defaults. An empty `{}` is valid and selects the defaults for all preferences, so keep drafts under a name such as `MasterOptions.example.json`. To return to individual settings, exit, rename or remove `MasterOptions.json`, and relaunch.

## Upgrade and recover

The first launch after updating copies the old `ProfileOptions.json` metadata and the effective shared settings into `AppOptions.json`. Legacy settings remain available for recovery.

- A missing or damaged `AppOptions.json` can be restored from `AppOptions.json.bak` when available. If a missing file has no backup, the app can create it from legacy settings. When recovery is unavailable, the app keeps the damaged file and uses the available legacy settings.
- A missing profile `options.json` is recreated with defaults. A damaged one is kept while the profile uses defaults plus the shared preferences.
- If `MasterOptions.json` is unreadable, the app keeps it and uses the available application and profile settings.

Profile backup restores use the saved frame positions. **Snapshots** in **Options → Desktop & Layout** are for saving and restoring arrangements, including a recovery snapshot when a monitor is missing at startup.

## Advanced values

Close the app and back up a file before editing it. Use Options for settings with an interface control, then restart after manual JSON edits.

| Key | Where to edit | What it does |
| --- | --- | --- |
| `MaxDisplayNameLength` | Profile options | Truncates item labels after 5–50 characters. |
| `IconVisibilityEffect` | Profile options | Accepts `None`, `Glow`, `Shadow`, `Outline`, `StrongShadow`, `ColoredGlow`, or `AngelGlow`. |
| `ShowPortalExtensions` | Profile options | Displays file extensions in Portal Frames. |
| `NoWildcardsOnPortalFilter` | Profile options | Allows plain-text filter matches without adding `*`. |
| `SuppressLaunchWarnings` | Profile options | Suppresses shortcut launch warnings. |
| `ExportShortcutsOnFrameDeletion` | Profile options | Exports shortcuts to the desktop when deleting a Data Frame or its tab. |
| `DeleteOriginalShortcutsOnDrop` | Profile options | Allows eligible imported shortcuts to be removed from their original location. |
| `DeletePreviousLogOnStart` | `AppOptions.json` → `Application` | Starts with a fresh application log. |
| `DisableSingleInstance` | `AppOptions.json` → `Application` | The stored value for **Options → General → Allow multiple instances**. It takes effect on the next launch. Use separate profile folders for parallel instances. |

When Master Options is active, these keys belong at the top level of `MasterOptions.json`.


