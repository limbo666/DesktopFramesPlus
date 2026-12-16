using Strings = Desktop_Frames.Localization.Strings;
using IWshRuntimeLibrary;
using Microsoft.VisualBasic;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Desktop_Frames
{
    public partial class PortalFramemanager
    {
        // New field for the active filter
        private string _currentFilter = null;
        private int _sortMode = 0; // 0=Name, 1=Date Modified, 2=Type, 3=Size
        private bool _sortAscending = true; // --- STEP 7: Track sort direction for List View ---
        private GridViewColumn _currentSortColumn = null; // --- STEP 7: Track active sorted column ---


        private readonly dynamic _frame;
        private readonly WrapPanel _wpcont;
        private readonly ScrollViewer _parentScrollViewer; // --- NEW: Track parent for dual-mode switching ---
        private ListView _detailsListView; // --- NEW: Tabular view control ---
        private bool _isDetailsView = false; // --- NEW: Active mode flag ---
        private FileSystemWatcher _watcher;
        private string _targetFolderPath;
        private readonly Dispatcher _dispatcher;
        private readonly DispatcherTimer _debounceTimer;
        private readonly DispatcherTimer _retryTimer;
        private readonly TextBlock _targetStatus;
        private readonly DockPanel? _copyStatus;
        private readonly TextBlock? _copyStatusText;
        private readonly Button? _copyCancel;
        private Action? _cancelCopy;
        private static readonly ControlTemplate CopyCancelTemplate = CreateCopyCancelTemplate();
        private Dictionary<string, (bool IsFolder, DateTime Modified, long Size, bool IsNetwork)> _entries;
        private int _navigationGeneration;
        private int? _runningGeneration;
        private bool _syncRequested;
        private bool _disposed;


        // --- COMPILER FIX: Native safe property resolver ---
        private string GetSafeProperty(dynamic obj, string propertyName)
        {
            try
            {
                if (obj is IDictionary<string, object> dict)
                    return dict.ContainsKey(propertyName) ? dict[propertyName]?.ToString() : null;
                if (obj is JObject jObj)
                    return jObj[propertyName]?.ToString();
                return obj?.GetType().GetProperty(propertyName)?.GetValue(obj)?.ToString();
            }
            catch { return null; }
        }


        internal string CurrentFolder => _targetFolderPath;

        internal void SetCopyStatus(string? text, Action? cancel = null)
        {
            if (_copyStatus == null || _copyStatusText == null || _copyCancel == null) return;
            _cancelCopy = cancel;
            _copyStatusText.Text = text ?? "";
            _copyStatus.ToolTip = text;
            _copyCancel.IsEnabled = cancel != null;
            _copyStatus.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private static ControlTemplate CreateCopyCancelTemplate()
        {
            var surface = new FrameworkElementFactory(typeof(Border), "Surface");
            surface.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            surface.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            surface.AppendChild(content);

            var template = new ControlTemplate(typeof(Button)) { VisualTree = surface };
            var highlight = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
            highlight.Freeze();
            foreach (var property in new[] { UIElement.IsMouseOverProperty, UIElement.IsKeyboardFocusedProperty })
            {
                var trigger = new Trigger { Property = property, Value = true };
                trigger.Setters.Add(new Setter(Border.BackgroundProperty, highlight, "Surface"));
                template.Triggers.Add(trigger);
            }
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4));
            template.Triggers.Add(disabled);
            return template;
        }

        internal void RefreshWatermark()
        {
            if (_parentScrollViewer != null) Framemanager.ApplyPortalWatermark(_parentScrollViewer);
        }
        internal string Availability => _targetStatus?.Visibility == Visibility.Collapsed
            ? "ready" : _targetStatus?.Text == Strings.NetOffline ? "offline" : "checking";
        internal void RequestRefresh() => TriggerSync(immediate: true);

        internal object[] WorkspaceItems()
        {
            if (Availability != "ready" || _entries == null) return Array.Empty<object>();
            return _entries.Where(item => ShouldShowItem(item.Key))
                .OrderBy(item => Path.GetFileName(item.Key), StringComparer.OrdinalIgnoreCase)
                .Select(item => (object)new
                {
                    Name = Path.GetFileName(item.Key), Path = item.Key, item.Value.IsFolder,
                    ModifiedUtc = item.Value.Modified, Size = item.Value.IsFolder ? (long?)null : item.Value.Size
                }).ToArray();
        }

        public bool IsDetailsView => _isDetailsView; // --- STEP 6: Expose view mode cleanly ---

        // --- STEP 8: Column Persistence Engine (Width, Order, Visibility) ---
        private DispatcherTimer _columnSaveTimer = null;

        public PortalFramemanager(dynamic frame, WrapPanel wpcont)
        {
            _frame = frame;
            _wpcont = wpcont;
            _dispatcher = _wpcont.Dispatcher;

            // Initialize debounce timer with longer interval for Excel temp files
            _debounceTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500) // Increased for better stability
            };
            _debounceTimer.Tick += ProcessPendingEvents;

            // Extract folder path and properties safely
            IDictionary<string, object> frameDict = frame is IDictionary<string, object> dict ? dict : ((JObject)frame).ToObject<IDictionary<string, object>>();
            _targetFolderPath = PortalPaths.Home((object)frame);

            if (frameDict.ContainsKey("FilterString"))
                _currentFilter = frameDict["FilterString"]?.ToString();

            if (frameDict.ContainsKey("SortMode"))
                _sortMode = Convert.ToInt32(frameDict["SortMode"]?.ToString() ?? "0");

            // --- COMPILER FIX: Single, clean ViewMode initialization ---
            _parentScrollViewer = _wpcont.Parent as ScrollViewer;
            string activeViewMode = frameDict.ContainsKey("ViewMode") ? frameDict["ViewMode"]?.ToString() : null;
            if (string.IsNullOrEmpty(activeViewMode)) activeViewMode = SettingsManager.DefaultPortalView;
            _isDetailsView = string.Equals(activeViewMode, "Details", StringComparison.OrdinalIgnoreCase);

            _retryTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromSeconds(5)
            };
            _retryTimer.Tick += CheckFolderAvailability;

            if (_parentScrollViewer?.Parent is DockPanel host)
            {
                _targetStatus = new TextBlock
                {
                    Text = Strings.NetChecking,
                    Foreground = Brushes.White,
                    Margin = new Thickness(8, 8, 8, 0),
                    TextWrapping = TextWrapping.Wrap,
                    IsHitTestVisible = false
                };
                DockPanel.SetDock(_targetStatus, Dock.Top);
                host.Children.Insert(host.Children.IndexOf(_parentScrollViewer), _targetStatus);

                _copyStatus = new DockPanel
                {
                    Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(8, 3, 8, 2), MaxWidth = 154,
                    Background = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0))
                };
                _copyCancel = new Button
                {
                    Content = "×", ToolTip = Strings.BtnCancel, Template = CopyCancelTemplate,
                    Width = 21, Height = 20, Margin = new Thickness(2, 0, 0, 0),
                    FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Cursor = Cursors.Hand
                };
                AutomationProperties.SetName(_copyCancel, Strings.BtnCancel);
                _copyCancel.Click += (_, _) => _cancelCopy?.Invoke();
                DockPanel.SetDock(_copyCancel, Dock.Right);
                _copyStatus.Children.Add(_copyCancel);
                var activity = new ProgressBar
                {
                    IsIndeterminate = true, Width = 12, Height = 3, Margin = new Thickness(5, 0, 5, 0),
                    Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)),
                    VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
                };
                DockPanel.SetDock(activity, Dock.Left);
                _copyStatus.Children.Add(activity);
                _copyStatusText = new TextBlock
                {
                    FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false
                };
                _copyStatus.Children.Add(_copyStatusText);
                DockPanel.SetDock(_copyStatus, Dock.Top);
                host.Children.Insert(host.Children.IndexOf(_parentScrollViewer), _copyStatus);
            }

            if (_isDetailsView)
                BuildOrSwitchToDetailsView();

            InitializeFrameContents();
        }

        private void AddIcon(string path)
        {
            if (!_entries.TryGetValue(path, out var entry)) return;
            bool isFolder = entry.IsFolder;

            dynamic icon = new System.Dynamic.ExpandoObject();
            IDictionary<string, object> iconDict = icon;
            iconDict["Filename"] = path;
            iconDict["IsFolder"] = isFolder;





            // --- RESTORED: Network Path Detection ---
            iconDict["IsNetwork"] = entry.IsNetwork;


            string displayName;

            try
            {
                // FIX: Handle Extensions based on Global Setting
                if (SettingsManager.ShowPortalExtensions && !isFolder)
                {
                    // Force display name WITH extension
                    displayName = Path.GetFileName(path);
                }
                else
                {
                    if (isFolder)
                    {
                        // Folders → keep full name even if they contain dots
                        displayName = Path.GetFileName(path);
                    }
                    else
                    {
                        // Files → strip extension (default behavior)
                        displayName = Path.GetFileNameWithoutExtension(path);
                    }
                }
            }
            catch
            {
                // Fallback: act like it's a file without extension
                displayName = Path.GetFileNameWithoutExtension(path);
            }

            iconDict["DisplayName"] = displayName;

            // --- STEP 4: Branch Rendering for Details View ---
            if (_isDetailsView)
            {
                BuildOrSwitchToDetailsView();

                // Safety check against duplicates
                if (_detailsListView.Items.OfType<PortalItemModel>().Any(i => string.Equals(i.FullPath, path, StringComparison.OrdinalIgnoreCase)))
                    return;

                var itemModel = new PortalItemModel
                {
                    Index = _detailsListView.Items.Count + 1,
                    Name = displayName,
                    FullPath = path,
                    IsFolder = isFolder,
                    Type = isFolder ? "File folder" : "Loading...",
                    Size = isFolder ? "" : "..."
                };

                // Build Item Context Menu for this row
                ContextMenu contextMenu = new FrameContextMenu((object)_frame);

                MenuItem copyFileItem = new MenuItem { Header = Strings.MenuCopyItem };
                copyFileItem.Click += (s, e) =>
                {
                    try
                    {
                        var paths = new System.Collections.Specialized.StringCollection { path };
                        Clipboard.SetFileDropList(paths);
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Portals, $"Copied item to clipboard: {path}");
                    }
                    catch (Exception ex) { LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Error copying item: {ex.Message}"); }
                };
                contextMenu.Items.Add(copyFileItem);

                MenuItem cutFileItem = new MenuItem { Header = Strings.MenuCutItem };
                cutFileItem.Click += (s, e) =>
                {
                    try
                    {
                        var paths = new System.Collections.Specialized.StringCollection { path };
                        DataObject data = new DataObject();
                        data.SetFileDropList(paths);
                        byte[] moveEffect = new byte[] { 2, 0, 0, 0 };
                        data.SetData("Preferred DropEffect", new System.IO.MemoryStream(moveEffect));
                        Clipboard.SetDataObject(data, true);
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Portals, $"Cut item to clipboard: {path}");
                    }
                    catch (Exception ex) { LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Error cutting item: {ex.Message}"); }
                };
                contextMenu.Items.Add(cutFileItem);

                MenuItem renameItem = new MenuItem { Header = Strings.MenuRenameItem };
                renameItem.Click += (s, e) => RenameItem(path, null);
                contextMenu.Items.Add(renameItem);

                MenuItem deleteItem = new MenuItem { Header = Strings.MenuDeleteItem };
                deleteItem.Click += (s, e) =>
                {
                    DeleteItem(path, null);
                    if (_detailsListView.Items.Contains(itemModel)) _detailsListView.Items.Remove(itemModel);
                };
                contextMenu.Items.Add(deleteItem);

                if (!isFolder)
                {
                    MenuItem openWithItem = new MenuItem { Header = Strings.MenuOpenWith };
                    openWithItem.Click += (s, e) =>
                    {
                        try
                        {
                            // Modern approach: Native Windows shell verb
                            var psi = new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = path,
                                UseShellExecute = true,
                                Verb = "openas"
                            };
                            System.Diagnostics.Process.Start(psi);
                        }
                        catch
                        {
                            try
                            {
                                // Legacy fallback
                                System.Diagnostics.Process.Start("rundll32.exe", $"shell32.dll,OpenAs_RunDLL {path}");
                            }
                            catch (Exception ex) { LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Error opening 'Open with' dialog: {ex.Message}"); }
                        }
                    };
                    contextMenu.Items.Add(openWithItem);
                }

                contextMenu.Items.Add(new Separator());

                MenuItem copyItemPathItem = new MenuItem { Header = Strings.MenuCopyItemPath };
                copyItemPathItem.Click += async (_, _) => await PathClipboard.CopyAsync(path, PathClipboard.PathKind.Item);
                contextMenu.Items.Add(copyItemPathItem);
                MenuItem copyPathItem = new MenuItem { Header = Strings.MenuCopyFolderPath };
                copyPathItem.Click += async (_, _) => await PathClipboard.CopyAsync(path, PathClipboard.PathKind.PortalFolderOrTarget);
                contextMenu.Items.Add(copyPathItem);

                itemModel.RowMenu = contextMenu;
                _detailsListView.Items.Add(itemModel);

                // --- INSTANT ASYNC HYDRATION (Solves "Loading..." Hang) ---
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        if (!isFolder)
                        {
                            var fi = new System.IO.FileInfo(path);
                            long len = fi.Length;
                            string sizeStr = len > 1048576 ? $"{len / 1048576.0:F1} MB" : $"{len / 1024.0:F0} KB";
                            string typeStr = $"{fi.Extension.TrimStart('.').ToUpper()} File";
                            var time = System.IO.File.GetLastWriteTime(path);

                            _dispatcher.InvokeAsync(() =>
                            {
                                itemModel.RawSizeBytes = len;
                                itemModel.Size = sizeStr;
                                itemModel.Type = typeStr;
                                itemModel.RawDateModified = time;
                                itemModel.DateModified = time.ToString("yyyy-MM-dd HH:mm");
                            });
                        }
                        else
                        {
                            var time = System.IO.File.GetLastWriteTime(path);
                            _dispatcher.InvokeAsync(() =>
                            {
                                itemModel.RawDateModified = time;
                                itemModel.DateModified = time.ToString("yyyy-MM-dd HH:mm");
                            });
                        }
                    }
                    catch { }
                });

                return;
            }
            // -------------------------------------------------

            // --- FIX: ONE CALL ONLY ---
            // We use the new signature that passes '_frame' context.
            // This applies the custom settings (Size, Color, etc.) immediately.
            Framemanager.AddIcon(icon, _wpcont, _frame);

            // Now we grab the StackPanel that was just added to attach logic
            StackPanel sp = _wpcont.Children[_wpcont.Children.Count - 1] as StackPanel;
            if (sp != null)
            {
                // FIX: Apply filter immediately upon creation
                sp.Visibility = ShouldShowItem(path) ? Visibility.Visible : Visibility.Collapsed;

                Framemanager.ClickEventAdder(sp, path, isFolder);


                // Create and attach context menu
                ContextMenu contextMenu = new FrameContextMenu((object)_frame);

                // 1. Copy Item (File Object)
                MenuItem copyFileItem = new MenuItem { Header = Strings.MenuCopyItem };
                copyFileItem.Click += (s, e) =>
                {
                    try
                    {
                        // Add file to clipboard as a FileDropList (Standard Windows Copy)
                        var paths = new System.Collections.Specialized.StringCollection();
                        paths.Add(path);
                        Clipboard.SetFileDropList(paths);
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Portals, $"Copied item to clipboard: {path}");
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Error copying item: {ex.Message}");
                    }
                };
                contextMenu.Items.Add(copyFileItem);

                // 2. Cut Item (File Object with Move Effect)
                MenuItem cutFileItem = new MenuItem { Header = Strings.MenuCutItem };
                cutFileItem.Click += (s, e) =>
                {
                    try
                    {
                        var paths = new System.Collections.Specialized.StringCollection();
                        paths.Add(path);

                        // Create a DataObject to hold both the file list and the "Move" flag
                        DataObject data = new DataObject();
                        data.SetFileDropList(paths);

                        // Set "Preferred DropEffect" to Move (Byte value 2)
                        // This tells Windows Explorer to perform a MOVe operation on Paste
                        byte[] moveEffect = new byte[] { 2, 0, 0, 0 };
                        System.IO.MemoryStream stream = new System.IO.MemoryStream(moveEffect);
                        data.SetData("Preferred DropEffect", stream);

                        Clipboard.SetDataObject(data, true);
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Portals, $"Cut item to clipboard: {path}");
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Error cutting item: {ex.Message}");
                    }
                };
                contextMenu.Items.Add(cutFileItem);

                // 3. Rename item (Existing)
                MenuItem renameItem = new MenuItem { Header = Strings.MenuRenameItem };
                renameItem.Click += (s, e) => RenameItem(path, sp);
                contextMenu.Items.Add(renameItem);

                // 4. Delete item (Existing)
                MenuItem deleteItem = new MenuItem { Header = Strings.MenuDeleteItem };
                deleteItem.Click += (s, e) => DeleteItem(path, sp);
                contextMenu.Items.Add(deleteItem);

                // 4.5 Open with (Files only)
                if (!isFolder)
                {
                    MenuItem openWithItem = new MenuItem { Header = Strings.MenuOpenWith };
                    openWithItem.Click += (s, e) =>
                    {
                        try
                        {
                            // Modern approach: Native Windows shell verb
                            var psi = new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = path,
                                UseShellExecute = true,
                                Verb = "openas"
                            };
                            System.Diagnostics.Process.Start(psi);
                        }
                        catch
                        {
                            try
                            {
                                // Legacy fallback
                                System.Diagnostics.Process.Start("rundll32.exe", $"shell32.dll,OpenAs_RunDLL {path}");
                            }
                            catch (Exception ex) { LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Error opening 'Open with' dialog: {ex.Message}"); }
                        }
                    };
                    contextMenu.Items.Add(openWithItem);
                }

                // 5. Separator
                contextMenu.Items.Add(new Separator());

                // 6. Copy item path
                MenuItem copyItemPathItem = new MenuItem { Header = Strings.MenuCopyItemPath };
                copyItemPathItem.Click += async (_, _) => await PathClipboard.CopyAsync(path, PathClipboard.PathKind.Item);
                contextMenu.Items.Add(copyItemPathItem);

                // 7. Copy folder path
                MenuItem copyPathItem = new MenuItem { Header = Strings.MenuCopyFolderPath };
                copyPathItem.Click += async (_, _) => await PathClipboard.CopyAsync(path, PathClipboard.PathKind.PortalFolderOrTarget);
                contextMenu.Items.Add(copyPathItem);

                sp.ContextMenu = contextMenu;



            }
        }

        private void RemoveIcon(string path)
        {
            var sp = _wpcont.Children.OfType<StackPanel>().FirstOrDefault(s =>
            {
                string p = s.Tag?.GetType().GetProperty("FilePath")?.GetValue(s.Tag)?.ToString();
                return string.Equals(p, path, StringComparison.OrdinalIgnoreCase);
            });

            if (sp != null)
            {
                _wpcont.Children.Remove(sp);
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Portals, $"Successfully removed icon for {path}");
            }
            else
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Portals, $"Failed to find StackPanel for {path} in RemoveIcon");
            }
        }
        // TEST: Filter for only text files (REMOVE AFTER TEST)
        // ApplyFilter("*.txt");



 

    }
}
