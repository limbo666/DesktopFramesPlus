# Desktop Frames + | Command-line guide

Use `dfp.exe` to operate a running copy of Desktop Frames + from PowerShell, a script, or a local AI tool. Commands return JSON. Start with a read-only command to confirm you are connected to the right installation and profile.

---

## Get started

1. Keep `dfp.exe`, `dfp.dll`, `dfp.deps.json`, and `dfp.runtimeconfig.json` together beside `Desktop Frames.exe`. Use the matching release and install the Microsoft .NET 8 Desktop Runtime required by the desktop app.
2. Start Desktop Frames +. Open **Options → Integration & Privacy**.
3. Turn on **Enable local CLI access** and select **Test connection**. The connection test reports whether the app responded and shows the CLI version.
4. Open PowerShell in that folder and try these commands.

```powershell
.\dfp.exe --version
.\dfp.exe --help
.\dfp.exe status
.\dfp.exe capabilities
.\dfp.exe frame list
```

From another folder, run the client by its full path and pass the app folder with `--installation`.

```powershell
& 'D:\Tools\Desktop Frames+\dfp.exe' --installation 'D:\Tools\Desktop Frames+' status
```

The connection is local to the installation, Windows account, and interactive session. Run the client and app at the same privilege level.

## What the CLI can do

| Area | Commands to start with |
| --- | --- |
| Profiles and settings | `profile list`, `profile get <name>`, `profile switch`, `settings get`, `settings schema`, `settings set` |
| Frames | `frame list` and `frame get <id>`. Create, rename, show, hide, move, resize, roll, or lock frames with the corresponding frame commands. |
| Notes | `note read <id>`, `note append <id>`, `note replace <id>`, `note alarm list`, `note alarm status <id>`, `sound play` |
| Tabs and Data Frame shortcuts | `tab list <frame-id>`, `item list <frame-id>`, `item add`, `item move`, `item remove`, `item launch`, `item export`, `item set-arguments` |
| Portals and plugins | `portal status <id>`, `portal list <id>`, `plugin list`, `plugin get <frame-id>` |
| Layouts | `layout monitors`, `layout list`, `layout preview <id>`. Save or apply a layout with the corresponding layout commands. |
| Appearance and visibility | `appearance list`, `appearance status`, `desktop frames status`, `desktop icons status`, `frame appearance schema`, `frame auto-roll status` |
| Usage statistics | `usage status`, `usage summary`, `usage list`. Detailed access is separately opt-in. |
| Diagnostics | `log status`, `status visible`, `frame verify` |
| Desktop Organizer | `organizer status`, `organizer preview`, `organizer rule list`. Create, edit, reorder, enable, disable, or delete rules. |

Use `capabilities` to discover the connected app's features and `--help` to check the command syntax. Many writes take `--input <file>` or `--input -` for JSON on standard input. Read the current object first and use the returned profile and revision where requested. A conflict means the state needs to be read again before retrying.

**Usage statistics:** See [Usage statistics and privacy](UsageStatisticsPrivacy.md) for what the CLI can read and what you can share.

**Settings:** `settings get` reports the effective options and their sources. A valid `MasterOptions.json` supplies unified settings and receives supported settings writes while active. See [Settings and JSON tweaks](tweaks.md) for individual and unified preferences.

## Try a Note update

Create a disposable Note frame through the interface and copy its ID from `frame list`. Then append a line and read it back.

```powershell
$id = '<your Note frame ID>'
$read = .\dfp.exe note read $id | ConvertFrom-Json
if (-not $read.ok) { throw 'Could not read the Note.' }

@{
    profile  = $read.data.profile
    revision = $read.data.revision
    text     = "`nChecked via CLI"
} | ConvertTo-Json | .\dfp.exe note append $id --input -

.\dfp.exe note read $id
```

## Preview a Desktop Organizer rule

Use sample filenames to check which ones would match. A preview evaluates the rule without moving files. New rules start disabled unless the write explicitly enables them.

```powershell
$read = .\dfp.exe organizer rule list | ConvertFrom-Json
if (-not $read.ok) { throw 'Could not read the organizer rules.' }

@{
    profile  = $read.data.profile
    revision = $read.data.revision
    files    = @('Invoice 42.pdf', 'Receipt.pdf')
    draft    = @{
        name            = 'Invoice PDFs'
        extensions      = @('*.pdf')
        nameContains    = 'invoice'
        destination     = 'D:\Invoices'
        conflict        = 'rename'
        autoCreatePortal = $false
    }
} | ConvertTo-Json -Depth 6 | .\dfp.exe organizer preview --input -
```

## Use the CLI with a local AI tool

Give the AI terminal access to the folder containing `dfp.exe`. Ask it to run `status` and check the active profile. Have it read IDs and revisions from the app before proposing changes, then read back the results after applying an approved change.

Example prompts:

- “List the shortcuts in my Work frame. Suggest which ones belong in Browsers and show me the proposed moves.”
- “In my test profile, append a line to the Test Note and read it back. If the note changed since you read it, show me the current text.”
- “Preview a rule that sends PDFs containing ‘invoice’ to my Invoices folder. Use sample filenames and show the matches.”

## Troubleshooting and history

- **Connection unavailable:** Check **Options → Integration & Privacy**, confirm the running installation, and use **Test connection**. If `dfp.exe` is missing, restore it from the matching release.
- **Conflict:** Refresh the profile, object, or rule list and use its current revision. For a settings write, close the Options window first.
- **Timeout:** Check the current state before repeating a write.

The folder and trash icons in **Integration & Privacy** open or clear command history. **Recover CLI history** can import history from a previous installation folder under the same Windows account. History records request time, command, profile, known target IDs, outcome, and duration. It omits raw payloads and Note text. Disable local CLI access when you finish using it.
