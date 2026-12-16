using Desktop_Frames;
using Desktop_Frames.Localization;
using IWshRuntimeLibrary;
using System;
using System.Linq;
using System.Windows;

public partial class EditShortcutWindow
{
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {

            string newDisplayName = nameBox?.Text?.Trim() ?? "";
            string newTargetPath = targetPathBox?.Text?.Trim() ?? "";
            string newIconPath = iconPathBox?.Text?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(newDisplayName) ||
                (nativeAppTarget == null && string.IsNullOrWhiteSpace(newTargetPath)))
            {
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgNameAndTargetRequired, Strings.DlgValidationError);
                return;
            }

            bool isUrl = System.IO.Path.GetExtension(shortcutPath).ToLower() == ".url";
            if (builtInIcon != null) newIconPath = builtInIcon.ShellLocation();

            if (isUrl)
            {
                // --- FIX: ROBUST INI WRITING FOR .URL ---
                var lines = System.IO.File.ReadAllLines(shortcutPath).ToList();

                void UpdateIniKey(string key, string value)
                {
                    // Find existing key properly ignoring case and whitespace
                    int idx = lines.FindIndex(l => l.Trim().StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));

                    if (idx != -1)
                    {
                        if (value == null) lines.RemoveAt(idx);
                        else lines[idx] = $"{key}={value}";
                    }
                    else if (value != null)
                    {
                        // Key missing: Find header to insert after
                        int headerIdx = lines.FindIndex(l => l.Trim().Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase));
                        if (headerIdx == -1)
                        {
                            // Header missing? Add it at the top (safest fallback)
                            lines.Insert(0, "[InternetShortcut]");
                            headerIdx = 0;
                        }
                        lines.Insert(headerIdx + 1, $"{key}={value}");
                    }
                }

                UpdateIniKey("URL", newTargetPath);

                // Handle Icon
                if (!string.IsNullOrEmpty(newIconPath) && newIconPath != "Default")
                {
                    var (iconFile, iconIndex) = FrameIconArtwork.SplitIconLocation(newIconPath);
                    UpdateIniKey("IconFile", iconFile);
                    UpdateIniKey("IconIndex", iconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                else
                {
                    // Reset: Remove the keys entirely
                    UpdateIniKey("IconFile", null);
                    UpdateIniKey("IconIndex", null);
                }

                System.IO.File.WriteAllLines(shortcutPath, lines);
            }
            else if (nativeAppTarget != null)
            {
                SaveNativeAppIcon(newIconPath);
            }
            else
            {
                // Standard .lnk Saving (Keep existing working logic)
                WshShell shell = new WshShell();
                IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
                string oldTarget = shortcut.TargetPath;
                bool targetChanged = !string.Equals(oldTarget, newTargetPath, StringComparison.OrdinalIgnoreCase);
                if (targetChanged)
                {
                    string startIn = shortcut.WorkingDirectory;
                    bool inheritedDirectory = string.IsNullOrWhiteSpace(startIn) ||
                        string.Equals(startIn, System.IO.Path.GetDirectoryName(oldTarget), StringComparison.OrdinalIgnoreCase);
                    shortcut.TargetPath = newTargetPath;
                    if (inheritedDirectory && System.IO.File.Exists(newTargetPath))
                        shortcut.WorkingDirectory = System.IO.Path.GetDirectoryName(newTargetPath);
                }
                string newArguments = argumentsBox?.Text?.Trim() ?? "";
                shortcut.Arguments = newArguments;

                // Handle Icon
                if (!string.IsNullOrEmpty(newIconPath) && newIconPath != "Default")
                    shortcut.IconLocation = newIconPath;
                else
                {
                    if (System.IO.File.Exists(newTargetPath)) shortcut.IconLocation = $"{newTargetPath},0";
                    else shortcut.IconLocation = ",0";
                }
                shortcut.Save();
                SavedArguments = newArguments;
            }

            NewDisplayName = newDisplayName;
            System.Windows.Application.Current.Dispatcher.Invoke(() => {
                Framemanager.RefreshIconClickHandlers(shortcutPath, newDisplayName, SavedArguments);
            });

            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error saving shortcut: {ex.Message}");
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgSaveShortcutFailed", ex.Message), Strings.DlgSaveError);
        }
    }








    private void SaveNativeAppIcon(string iconLocation)
    {
        string currentIcon = GetCurrentIconLocation();
        string requestedIcon = string.IsNullOrEmpty(iconLocation) || iconLocation == "Default" || iconLocation == ",0"
            ? "Default" : iconLocation;
        if (string.Equals(currentIcon, requestedIcon, StringComparison.Ordinal)) return;

        string original = System.IO.Path.GetFullPath(shortcutPath);
        string temporary = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(original),
            Guid.NewGuid().ToString("N") + ".lnk");
        string originalTarget = ShellShortcutDrop.ReadShortcutTarget(original);
        try
        {
            System.IO.File.Copy(original, temporary);
            WshShell shell = new WshShell();
            IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(temporary);
            shortcut.IconLocation = requestedIcon == "Default" ? ",0" : requestedIcon;
            shortcut.Save();

            bool targetPreserved = originalTarget != null
                ? string.Equals(originalTarget, ShellShortcutDrop.ReadShortcutTarget(temporary), StringComparison.OrdinalIgnoreCase)
                : Utility.IsStoreAppShortcut(temporary) && string.IsNullOrEmpty(shortcut.TargetPath);
            if (!targetPreserved) throw new System.IO.IOException(Strings.DlgSaveError);
            System.IO.File.Replace(temporary, original, null);
        }
        finally
        {
            if (System.IO.File.Exists(temporary)) System.IO.File.Delete(temporary);
        }
    }
}
