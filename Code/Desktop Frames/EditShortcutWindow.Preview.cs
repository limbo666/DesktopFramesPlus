using Desktop_Frames;
using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class EditShortcutWindow
{
    /// <summary>
    /// Loads and displays the icon in the preview Image control
    /// </summary>
    private void LoadIconPreview(string iconPath)
    {
        try
        {
            ImageSource iconSource = null;
            bool isUrl = System.IO.Path.GetExtension(shortcutPath).ToLower() == ".url";

            // Handle "Default" case
            if (string.IsNullOrEmpty(iconPath) || iconPath == "Default")
            {
                if (nativeAppTarget != null)
                {
                    iconSource = FrameIconArtwork.AppsFolderIcon(nativeAppTarget, 64);
                }
                else if (isUrl)
                {
                    // FIX: Show the correct App Theme icon for Web Links
                    iconSource = new BitmapImage(new Uri("pack://application:,,,/Desktop Frames;component/Resources/link-White.png"));
                }
                else
                {
                    // Standard .lnk logic (Extract from target)
                    string targetPath = GetCurrentTargetPath();

                    if (!string.IsNullOrEmpty(targetPath) && System.IO.File.Exists(targetPath))
                    {
                        iconSource = IconManager.ExtractIconFromFile(targetPath, 0);
                    }
                    else if (System.IO.Directory.Exists(targetPath))
                    {
                        iconSource = new BitmapImage(new Uri("pack://application:,,,/Desktop Frames;component/Resources/folder-White.png"));
                    }
                }
            }
            else if (iconPath.Contains(","))
            {
                // Handle format: "path,index"
                string[] parts = iconPath.Split(',');
                string filePath = parts[0];
                int iconIndex = 0;

                if (parts.Length == 2 && int.TryParse(parts[1], out int parsedIndex))
                    iconIndex = parsedIndex;

                if (System.IO.File.Exists(filePath))
                    iconSource = IconManager.ExtractIconFromFile(filePath, iconIndex);
            }
            else
            {
                // Handle direct file path
                if (System.IO.File.Exists(iconPath))
                {
                    string extension = System.IO.Path.GetExtension(iconPath).ToLower();
                    if (extension == ".ico")
                        iconSource = new BitmapImage(new Uri(iconPath));
                    else if (extension == ".exe" || extension == ".dll")
                        iconSource = IconManager.ExtractIconFromFile(iconPath, 0);
                }
            }

            // Apply to UI
            if (iconSource != null)
            {
                iconPreview.Source = iconSource;
            }
            else
            {
                // Fallback for unknowns
                iconPreview.Source = new BitmapImage(new Uri("pack://application:,,,/Desktop Frames;component/Resources/file-WhiteX.png"));
            }
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error loading icon preview: {ex.Message}");
            iconPreview.Source = new BitmapImage(new Uri("pack://application:,,,/Desktop Frames;component/Resources/file-WhiteX.png"));
        }
    }

    /// <summary>
    /// Loads the actual icon being used on the frame (same logic as Frame display)
    /// </summary>
    private void LoadactualFrameIcon()
    {
        try
        {
            string targetPath = GetCurrentTargetPath();
            bool isShortcut = System.IO.Path.GetExtension(shortcutPath).ToLower() == ".lnk";
            bool isFolder = !isShortcut && System.IO.Directory.Exists(targetPath);
            bool isLink = System.IO.Path.GetExtension(shortcutPath).ToLower() == ".url";

            ImageSource frameIcon = nativeAppTarget != null
                ? FrameIconArtwork.Shell(shortcutPath, 64, false)
                : IconManager.GetIconForFile(targetPath, shortcutPath, isFolder, isLink, isShortcut, null);

            if (frameIcon != null)
            {
                iconPreview.Source = frameIcon;
            }
            else
            {
                // Fallback to LoadIconPreview method
                LoadIconPreview(iconPathBox.Text);
            }
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling, $"Error loading frame icon: {ex.Message}, using fallback");
            // Fallback to the original method
            LoadIconPreview(iconPathBox.Text);
        }
    }
}
