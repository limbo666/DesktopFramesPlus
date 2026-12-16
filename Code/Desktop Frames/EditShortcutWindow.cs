using Desktop_Frames.Localization;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Desktop_Frames;
using IWshRuntimeLibrary;

public partial class EditShortcutWindow : Window
{
    private readonly string shortcutPath;
    private readonly string nativeAppTarget;
    public string NewDisplayName { get; private set; }
    internal string? SavedArguments { get; private set; }
    private TextBox nameBox;
    private TextBox iconPathBox;
    private ShortcutBuiltInIcon? builtInIcon;
    private Image iconPreview; // For future icon preview functionality
    private TextBox targetPathBox;
    private TextBox argumentsBox;
    private Button _saveButton;

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern uint ExtractIconEx(string szFileName, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public EditShortcutWindow(string shortcutPath, string currentDisplayName)
    {
        this.shortcutPath = shortcutPath;
        nativeAppTarget = ShellShortcutDrop.ReadShortcutTarget(shortcutPath);
        if (nativeAppTarget == null && System.IO.Path.GetExtension(shortcutPath).Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
            Utility.IsStoreAppShortcut(shortcutPath) && string.IsNullOrEmpty(GetCurrentTargetPath()))
            nativeAppTarget = "shell:AppsFolder";
        NewDisplayName = currentDisplayName;
        InitializeModernComponent();
    }

    private void InitializeModernComponent()
    {
        Title = Strings.EditShortcutTitle;
        Width = 540;
        Height = 590;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(248, 249, 250));
        WindowStyle = WindowStyle.None;
        AllowsTransparency = false;

        //Effect = new DropShadowEffect
        //{
        //    Color = Colors.Black,
        //    Opacity = 0.15,
        //    BlurRadius = 12,
        //    ShadowDepth = 4,
        //    Direction = 270
        //};

        // Create main container like CustomizeFrameForm
        Grid mainContainer = new Grid
        {
            Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)),
            Margin = new Thickness(8)
        };

        // Create main card border (like CustomizeFrameForm mainCard)
        Border mainBorder = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(0) // No rounded corners like CustomizeFrameForm
        };

        Grid rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

        CreateModernHeader(rootGrid);
        CreateModernContent(rootGrid);
        CreateModernFooter(rootGrid);

        mainBorder.Child = rootGrid;
        mainContainer.Children.Add(mainBorder);
        Content = mainContainer;

        // Initialize with current values
        LoadCurrentValues();

        // Add keyboard support for Enter/Escape keys
        this.KeyDown += EditShortcutWindow_KeyDown;
        this.Focusable = true;
        this.Focus();
    }

    /// <summary>
    /// Handles keyboard input for EditShortcutWindow
    /// Enter = Save, Escape = Cancel
    /// </summary>
    private void EditShortcutWindow_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                // Trigger Save button logic
                Save_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.Escape:
                // Trigger Cancel button logic
                DialogResult = false;
                Close();
                e.Handled = true;
                break;
        }
    }

    private void LoadCurrentValues()
    {
        // Load current values - existing functionality preserved
        try
        {
            nameBox.Text = NewDisplayName ?? "";
            targetPathBox.Text = GetCurrentTargetPath();
            argumentsBox.Text = GetCurrentArguments();
            string location = GetCurrentIconLocation();
            if (ShortcutBuiltInIcon.FromLocation(location) is { } choice)
            {
                SetBuiltInIcon(choice);
                return;
            }
            iconPathBox.Text = location;

            // Load the actual icon being used on the frame
            LoadactualFrameIcon();
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error loading current values: {ex.Message}");
        }
    }

    // Existing methods preserved - just keeping method signatures for compatibility
    private string GetCurrentTargetPath()
    {
        if (nativeAppTarget != null) return nativeAppTarget;
        try
        {
            // FIX: Manual parsing for .url files
            // WshShell often fails to read the "Target" of a .url file if the header is non-standard.
            if (System.IO.Path.GetExtension(shortcutPath).ToLower() == ".url")
            {
                if (System.IO.File.Exists(shortcutPath))
                {
                    // Read file as text to find URL=...
                    string[] lines = System.IO.File.ReadAllLines(shortcutPath);
                    foreach (string line in lines)
                    {
                        if (line.Trim().StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                        {
                            return line.Trim().Substring(4);
                        }
                    }
                }
            }

            // Fallback to WshShell for .lnk files
            WshShell shell = new WshShell();
            IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
            return shortcut.TargetPath ?? "";
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error getting target path: {ex.Message}");
            return "";
        }
    }

    private string GetCurrentArguments()
    {
        try
        {
            WshShell shell = new WshShell();
            IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
            return shortcut.Arguments ?? "";
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error getting arguments: {ex.Message}");
            return "";
        }
    }



    private string GetCurrentIconLocation()
    {
        try
        {
            // FIX: Robust manual parsing for .url files
            if (System.IO.Path.GetExtension(shortcutPath).ToLower() == ".url")
            {
                if (System.IO.File.Exists(shortcutPath))
                {
                    var lines = System.IO.File.ReadAllLines(shortcutPath);
                    string iconFile = null;
                    string iconIndex = null;

                    foreach (var line in lines)
                    {
                        string trimmed = line.Trim();
                        if (trimmed.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                            iconFile = trimmed.Substring(9).Trim();
                        else if (trimmed.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                            iconIndex = trimmed.Substring(10).Trim();
                    }

                    if (!string.IsNullOrEmpty(iconFile))
                    {
                        // Return in format "path,index" or just "path"
                        return string.IsNullOrEmpty(iconIndex) ? iconFile : $"{iconFile},{iconIndex}";
                    }
                }
                return "Default";
            }

            // Standard .lnk handling
            WshShell shell = new WshShell();
            IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
            return string.IsNullOrEmpty(shortcut.IconLocation) || (nativeAppTarget != null && shortcut.IconLocation == ",0")
                ? "Default" : shortcut.IconLocation;
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error getting icon location: {ex.Message}");
            return "Default";
        }
    }



    private void BrowseTarget_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var fileDialog = new System.Windows.Forms.OpenFileDialog
            {
                Filter = "Executable Files (*.exe)|*.exe|All Files (*.*)|*.*",
                Title = Strings.EditSelectTarget,
                CheckFileExists = true,
                CheckPathExists = true
            };

            string currentTarget = targetPathBox?.Text ?? "";
            if (!string.IsNullOrEmpty(currentTarget) && System.IO.File.Exists(currentTarget))
            {
                fileDialog.InitialDirectory = System.IO.Path.GetDirectoryName(currentTarget);
                fileDialog.FileName = System.IO.Path.GetFileName(currentTarget);
            }

            if (fileDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                targetPathBox.Text = fileDialog.FileName;
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling, $"Target path updated to: {fileDialog.FileName}");
            }
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error in target browse dialog: {ex.Message}");
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgOpenFileBrowserFailed", ex.Message), Strings.DlgBrowseError);
        }
    }

    private void BrowseIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new System.Windows.Forms.OpenFileDialog
        {
            Filter = "Icon Files (*.ico)|*.ico|Executable Files (*.exe)|*.exe|DLL Files (*.dll)|*.dll|All Files (*.*)|*.*",
            Title = Strings.EditSelectIcon
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            string selectedPath = dialog.FileName;
            string extension = System.IO.Path.GetExtension(selectedPath).ToLower();

            if (extension == ".dll" || extension == ".exe")
            {
                var picker = new IconPickerDialog(selectedPath);
                if (picker.ShowDialog() == true && picker.SelectedIndex >= 0)
                {
                    builtInIcon = null;
                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling, $"User selected icon index: {picker.SelectedIndex} from {selectedPath}");
                    iconPathBox.Text = $"{selectedPath},{picker.SelectedIndex}";
                    LoadIconPreview(iconPathBox.Text);
                }
            }
            else
            {
                builtInIcon = null;
                iconPathBox.Text = selectedPath;
                LoadIconPreview(iconPathBox.Text);
            }
        }
    }

    private void BrowseBuiltInIcon_Click(object sender, RoutedEventArgs e)
    {
        var picker = new IconPickerDialog(this, builtInIcon);
        if (picker.ShowDialog() == true && picker.SelectedBuiltInIcon is { } choice) SetBuiltInIcon(choice);
    }

    private void SetBuiltInIcon(ShortcutBuiltInIcon choice)
    {
        builtInIcon = choice;
        iconPathBox.Text = BuiltInActionIcons.Choices[choice.Id].HasStates
            ? Strings.Get(choice.IsOn ? "ShortcutIconOn" : "ShortcutIconOff", choice.Label) : choice.Label;
        iconPreview.Source = choice.Image(64);
    }

    private void Default_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling, $"Restoring default values for shortcut: {shortcutPath}");

            string originalTarget = "";
            string originalName = System.IO.Path.GetFileNameWithoutExtension(shortcutPath) ?? "";
            bool isUrl = System.IO.Path.GetExtension(shortcutPath).ToLower() == ".url";
            builtInIcon = null;

            if (nativeAppTarget != null)
            {
                nameBox.Text = originalName;
                iconPathBox.Text = "Default";
                LoadIconPreview("Default");
                return;
            }

            if (isUrl)
            {
                // FIX: Manual parsing for .url files to avoid COM errors
                if (System.IO.File.Exists(shortcutPath))
                {
                    var lines = System.IO.File.ReadAllLines(shortcutPath);
                    foreach (var line in lines)
                    {
                        if (line.Trim().StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                        {
                            originalTarget = line.Trim().Substring(4);
                            break;
                        }
                    }
                }
            }
            else
            {
                // Standard .lnk handling
                WshShell shell = new WshShell();
                IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);
                originalTarget = shortcut.TargetPath ?? "";
            }

            // Reset UI Fields
            nameBox.Text = originalName;
            targetPathBox.Text = originalTarget;
            argumentsBox.Text = "";

            // Setting this to "Default" triggers the removal logic in Save_Click
            iconPathBox.Text = "Default";

            // Force the preview to update immediately
            LoadIconPreview("Default");

            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling, "Default values restored successfully");
        }
        catch (Exception ex)
        {
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling, $"Error restoring defaults: {ex.Message}");
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgRestoreDefaultsFailed", ex.Message), Strings.DlgDefaultError);
        }
    }


    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
