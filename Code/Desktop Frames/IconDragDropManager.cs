using System.Windows.Documents;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Newtonsoft.Json.Linq;
using Desktop_Frames.Localization;

namespace Desktop_Frames
{
    /// <summary>
    /// Manages drag and drop operations for icon reordering within Data frames.
    /// Updated to be TAB-AWARE (supports reordering inside specific tabs).
    /// </summary>
    public static class IconDragDropManager
    {
        #region Win32 API for cursor position
        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }
        #endregion

        #region Private Fields
        // Drag and drop state management for icon reordering
        private static bool _isDragging = false;
        private static StackPanel _draggedIcon = null;
        private static Point _dragStartScreen;
        private const string FrameItemFormat = "DesktopFramesPlus.FrameItem";
        private static string nativeDragToken;
        private static WrapPanel markerPanel;

        private static string _frameId;
        private static int _tabIndex;
        private static JArray _sourceItemsList;
        private static WrapPanel _sourceWrapPanel;
        private static Window _dragPreviewWindow;
        private static InsertionMarker _marker;
        private static readonly DependencyProperty ItemProperty =
            DependencyProperty.RegisterAttached("ReorderItem", typeof(JObject), typeof(IconDragDropManager));

        internal static void BindItem(StackPanel panel, JObject item) => panel.SetValue(ItemProperty, item);

        private static JObject ResolveItem(StackPanel panel, JArray list)
        {
            var item = panel.GetValue(ItemProperty) as JObject;
            if (item == null) return null;
            if (item.Parent == list) return item;
            var matches = list.OfType<JObject>().Where(candidate => JToken.DeepEquals(candidate, item)).Take(2).ToList();
            if (matches.Count == 1) return matches[0];
            // Newly added icons may have received their display order after insertion.
            var candidates = list.OfType<JObject>().Where(candidate =>
                JToken.DeepEquals(candidate["Filename"], item["Filename"]) &&
                JToken.DeepEquals(candidate["Arguments"], item["Arguments"])).Take(2).ToList();
            return candidates.Count == 1 ? candidates[0] : null;
        }

        internal static int ActiveTab(dynamic frame) => frame.TabsEnabled?.ToString().ToLowerInvariant() == "true"
            ? Convert.ToInt32(frame.CurrentTab?.ToString() ?? "0") : -1;

        internal static JArray Items(dynamic frame, int tab)
        {
            if (tab < 0) return frame.Items as JArray;
            var tabs = frame.Tabs as JArray;
            return tabs != null && tab < tabs.Count ? tabs[tab]["Items"] as JArray : null;
        }
        #endregion

        #region Public Properties
        /// <summary>
        /// Gets whether a drag operation is currently in progress
        /// </summary>
        public static bool IsDragging => _isDragging;
        internal static bool IsLocalDragging => _isDragging && nativeDragToken == null;
        #endregion

        #region Public Methods
        internal static bool CanDrag(StackPanel icon)
        {
            string id = FindVisualParent<NonActivatingWindow>(icon)?.Tag?.ToString();
            dynamic frame = FrameDataManager.FindFrameById(id);
            return frame != null && frame.ItemsType?.ToString() == "Data";
        }

        /// <summary>
        /// Starts a drag operation for icon reordering
        /// </summary>
        /// <param name="iconStackPanel">The icon being dragged</param>
        /// <param name="startPoint">The starting point of the drag</param>
        public static void StartIconDrag(StackPanel iconStackPanel, System.Windows.Point startPoint)
        {
            try
            {
                // Only allow dragging in Data frames, not Portal frames
                NonActivatingWindow parentWindow = FindVisualParent<NonActivatingWindow>(iconStackPanel);
                if (parentWindow == null) return;

                string frameId = parentWindow.Tag?.ToString();
                if (string.IsNullOrEmpty(frameId)) return;

                var FrameData = Framemanager.GetFrameData();
                dynamic frame = FrameData.FirstOrDefault(f => f.Id?.ToString() == frameId);
                if (frame == null || frame.ItemsType?.ToString() != "Data") return;

                // Find the WrapPanel containing the icons
                var wrapPanel = FindVisualParent<WrapPanel>(iconStackPanel);
                int tab = ActiveTab(frame);
                JArray list = Items(frame, tab);
                if (wrapPanel == null || list == null || ResolveItem(iconStackPanel, list) == null) return;

                _isDragging = true;
                IconHoverAnimation.Reset();
                _draggedIcon = iconStackPanel;
                _dragStartScreen = iconStackPanel.PointToScreen(startPoint);
                _sourceWrapPanel = wrapPanel;
                _sourceItemsList = list;
                _frameId = frameId;
                _tabIndex = tab;

                iconStackPanel.CaptureMouse();

                // Focus parent for Key events (Escape)
                if (parentWindow.Focusable) parentWindow.Focus();

                // Create visual drag preview
                CreateDragPreview(iconStackPanel);

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.UI, $"Started reorder in {frameId}");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error starting drag: {ex.Message}");
                CancelDrag();
            }
        }

        /// <summary>
        /// Cancels the current drag operation
        /// </summary>
        public static void CancelDrag()
        {
            try
            {
                if (_isDragging)
                {
                    if (_draggedIcon != null) _draggedIcon.ReleaseMouseCapture();

                    if (_dragPreviewWindow != null)
                    {
                        _dragPreviewWindow.Close();
                        _dragPreviewWindow = null;
                    }

                    if (_sourceWrapPanel != null) RemoveMarker();

                    _isDragging = false;
                    _draggedIcon = null;
                    _frameId = null;
                    _sourceItemsList = null;
                    _sourceWrapPanel = null;
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error cancelling drag: {ex.Message}");
                // Force reset state
                _isDragging = false;
            }
        }

        /// <summary>
        /// Handles mouse move during drag operation
        /// </summary>
        public static void HandleDragMove(System.Windows.Point screenPosition)
        {
            if (!_isDragging || _draggedIcon == null) return;

            try
            {
                if (nativeDragToken != null) return;
                var origin = _draggedIcon.PointFromScreen(_dragStartScreen);
                var current = _draggedIcon.PointFromScreen(screenPosition);
                if (Math.Abs(current.X - origin.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(current.Y - origin.Y) < SystemParameters.MinimumVerticalDragDistance) return;

                var sourceWindow = FindVisualParent<NonActivatingWindow>(_draggedIcon);
                if (sourceWindow == null) { CancelDrag(); return; }
                var inWindow = sourceWindow.PointFromScreen(screenPosition);
                if (!new Rect(sourceWindow.RenderSize).Contains(inWindow))
                {
                    BeginNativeDrag();
                    return;
                }

                UpdateDragPreviewPosition(screenPosition);
                ShowDropZoneIndicators(_sourceWrapPanel, _sourceWrapPanel.PointFromScreen(screenPosition));
            }
            catch { }
        }

        /// <summary>
        /// Completes the drag operation and performs reordering
        /// </summary>
        public static void CompleteDrag(System.Windows.Point finalPosition)
        {
            if (!_isDragging || _draggedIcon == null || _sourceWrapPanel == null) return;

            try
            {
                if (nativeDragToken != null) return;
                var sourceWindow = FindVisualParent<NonActivatingWindow>(_draggedIcon);
                if (sourceWindow == null || !new Rect(sourceWindow.RenderSize).Contains(
                        _sourceWrapPanel.TranslatePoint(finalPosition, sourceWindow)))
                {
                    CancelDrag();
                    return;
                }
                if (CopyIntoFolder(_sourceWrapPanel, finalPosition, sourceWindow)) { CancelDrag(); return; }
                var (target, before) = FindDropTarget(_sourceWrapPanel, finalPosition);
                if (target != null) Reorder(target, before);
                CancelDrag();
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.UI, $"Error completing drag: {ex.Message}");
                CancelDrag();
            }
        }
        private static void BeginNativeDrag()
        {
            var icon = _draggedIcon;
            var item = ResolveItem(icon, _sourceItemsList);
            if (item == null) { CancelDrag(); return; }

            string exportFile = StageShortcut(item);
            nativeDragToken = Guid.NewGuid().ToString("N");
            var data = CreateNativeDragData(nativeDragToken, exportFile);
            var allowed = exportFile == null ? DragDropEffects.Move : DragDropEffects.Move | DragDropEffects.Copy;

            var result = DragDropEffects.None;
            Action finishMove = exportFile == null ? null : MoveCompletion();
            bool overFileManager = false;
            void TrackTarget(object sender, QueryContinueDragEventArgs e)
            {
                if ((e.KeyStates & DragDropKeyStates.LeftMouseButton) == 0 && !e.EscapePressed)
                    overFileManager = IconDragOptions.IsFileManagerUnderCursor();
            }
            icon.QueryContinueDrag += TrackTarget;
            try
            {
                RemoveMarker();
                _dragPreviewWindow?.Close();
                _dragPreviewWindow = null;
                icon.ReleaseMouseCapture();
                result = DragDrop.DoDragDrop(icon, data, allowed);
            }
            finally
            {
                icon.QueryContinueDrag -= TrackTarget;
                nativeDragToken = null;
                CancelDrag();
                if (exportFile != null)
                {
                    // Explorer can finish a copy asynchronously after DoDragDrop returns.
                    if ((result & (DragDropEffects.Copy | DragDropEffects.Move)) != 0) _ = DeleteStagedShortcutLater(exportFile);
                    else DeleteStagedShortcut(exportFile);
                }
            }
            // Other programs also accept files (a chat, an editor). Only a drop in a file manager counts as a move.
            if (overFileManager && (result & (DragDropEffects.Copy | DragDropEffects.Move)) != 0) finishMove?.Invoke();
        }

        private static DataObject CreateNativeDragData(string token, string exportFile)
        {
            var data = new DataObject();
            data.SetData(FrameItemFormat, token, autoConvert: false);
            if (exportFile != null)
            {
                data.SetData(DataFormats.FileDrop, new[] { exportFile }, autoConvert: false);
                data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)),
                    autoConvert: false);
            }
            return data;
        }

        internal static bool IsFrameItem(IDataObject data) =>
            nativeDragToken != null && data.GetDataPresent(FrameItemFormat, autoConvert: false) &&
            string.Equals(data.GetData(FrameItemFormat, autoConvert: false) as string, nativeDragToken, StringComparison.Ordinal);

        internal static void PreviewFrameDrop(WrapPanel panel, Point position)
        {
            if (panel?.IsVisible == true) ShowDropZoneIndicators(panel, position);
            else RemoveMarker();
        }

        internal static void LeaveFrameDrop(WrapPanel panel)
        {
            if (ReferenceEquals(markerPanel, panel)) RemoveMarker();
        }

        internal static bool DropFrameItem(NonActivatingWindow destination, WrapPanel panel, Point position, TargetChecker checker)
        {
            if (panel?.IsVisible != true || _draggedIcon == null) return false;
            RemoveMarker();
            string destinationId = destination.Tag?.ToString();
            dynamic sourceFrame = FrameDataManager.FindFrameById(_frameId);
            dynamic targetFrame = FrameDataManager.FindFrameById(destinationId);
            if (sourceFrame == null || targetFrame == null ||
                targetFrame.ItemsType?.ToString() != "Data" || ActiveTab(sourceFrame) != _tabIndex) return false;

            if (CopyIntoFolder(panel, position, destination)) return true;

            var (target, before) = FindDropTarget(panel, position);
            if (destinationId == _frameId)
            {
                if (target != null) Reorder(target, before);
                return true;
            }

            JArray sourceItems = Items(sourceFrame, _tabIndex);
            if (sourceItems == null || !ReferenceEquals(sourceItems, _sourceItemsList)) return false;
            int destinationTab = ActiveTab(targetFrame);
            JArray targetItems = Items(targetFrame, destinationTab);
            if (targetItems == null) return false;

            var moved = ResolveItem(_draggedIcon, sourceItems);
            var anchor = target == null ? null : ResolveItem(target, targetItems);
            if (target != null && anchor == null) return false;
            if (!MoveItem((object)sourceFrame, _tabIndex, (object)targetFrame, destinationTab, moved, anchor, before))
                return false;

            try
            {
                _sourceWrapPanel.Children.Remove(_draggedIcon);
                int insertAt = target == null ? panel.Children.Count : panel.Children.IndexOf(target) + (before ? 0 : 1);
                Framemanager.AddMovedIcon(moved, panel, (object)targetFrame, destination, insertAt, checker);
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                    $"Item moved and saved, but the live icon could not be refreshed: {ex.Message}");
            }
            return true;
        }

        internal static bool MoveItem(object source, int sourceTab, object destination, int destinationTab,
            JObject item, JObject anchor = null, bool before = false)
        {
            dynamic sourceFrame = source;
            dynamic targetFrame = destination;
            JArray from = Items(sourceFrame, sourceTab);
            JArray to = Items(targetFrame, destinationTab);
            if (from == null || to == null || ReferenceEquals(from, to) || item?.Parent != from ||
                (anchor != null && anchor.Parent != to)) return false;

            var oldSource = from.OfType<JObject>().ToArray();
            var oldTarget = to.OfType<JObject>().ToArray();
            if (oldSource.Length != from.Count || oldTarget.Length != to.Count) return false;
            var oldOrders = oldSource.Concat(oldTarget).Select(i => (Item: i, Order: i["DisplayOrder"])).ToList();
            object oldSourceMain = sourceTab == 0 ? sourceFrame.Items : null;
            object oldTargetMain = destinationTab == 0 ? targetFrame.Items : null;

            var sourceOrder = Ordered(from);
            var targetOrder = Ordered(to);
            sourceOrder.Remove(item);
            targetOrder.Insert(anchor == null ? targetOrder.Count : targetOrder.IndexOf(anchor) + (before ? 0 : 1), item);
            try
            {
                from.RemoveAll();
                to.RemoveAll();
                WriteOrder(from, sourceOrder);
                WriteOrder(to, targetOrder);
                if (sourceTab == 0) sourceFrame.Items = from.DeepClone();
                if (destinationTab == 0) targetFrame.Items = to.DeepClone();
                FrameDataManager.SaveFrameData();
                return true;
            }
            catch
            {
                from.RemoveAll();
                to.RemoveAll();
                foreach (var previous in oldOrders)
                {
                    if (previous.Order == null) previous.Item.Remove("DisplayOrder");
                    else previous.Item["DisplayOrder"] = previous.Order;
                }
                foreach (var previous in oldSource) from.Add(previous);
                foreach (var previous in oldTarget) to.Add(previous);
                if (sourceTab == 0) sourceFrame.Items = oldSourceMain;
                if (destinationTab == 0) targetFrame.Items = oldTargetMain;
                throw;
            }
        }

        internal static JObject ResolveMenuItem(object frame, int tab, JObject requested)
        {
            JArray items = Items((dynamic)frame, tab);
            if (items == null || requested == null) return null;
            if (requested.Parent == items) return requested;
            var matches = items.OfType<JObject>().Where(item => JToken.DeepEquals(item, requested)).Take(2).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        internal static List<JObject> Ordered(JArray items) =>
            items.OfType<JObject>().OrderBy(item => int.TryParse(item["DisplayOrder"]?.ToString(), out int order) ? order : 0).ToList();

        private static void WriteOrder(JArray target, List<JObject> order)
        {
            for (int i = 0; i < order.Count; i++)
            {
                order[i]["DisplayOrder"] = i;
                target.Add(order[i]);
            }
        }

        private static string StageShortcut(JObject item)
        {
            string original = item["Filename"]?.ToString();
            if (string.IsNullOrEmpty(original) || FrameCommandItem.IsInternal(original) || !File.Exists(original)) return null;
            string extension = Path.GetExtension(original);
            if (!extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".url", StringComparison.OrdinalIgnoreCase)) return null;

            string staged = null;
            try
            {
                original = Path.GetFullPath(original);
                var folder = Directory.CreateTempSubdirectory("DesktopFrames-Drag-");
                staged = Path.Combine(folder.FullName, Path.GetFileName(original));
                File.Copy(original, staged);
                if (extension.Equals(".url", StringComparison.OrdinalIgnoreCase))
                    RebaseUrlArtwork(original, staged);
                return staged;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (staged != null) DeleteStagedShortcut(staged);
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.IconHandling,
                    $"Could not prepare shortcut export: {ex.Message}");
                return null;
            }
        }

        private static void RebaseUrlArtwork(string original, string staged)
        {
            try
            {
                var lines = File.ReadAllLines(original);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (!line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)) continue;
                    string path = Environment.ExpandEnvironmentVariables(line.Substring("IconFile=".Length).Trim().Trim('"'));
                    if (path.Length == 0 || Path.IsPathFullyQualified(path)) return;

                    string absolute = Path.GetFullPath(path, Path.GetDirectoryName(original));
                    if (File.Exists(absolute))
                    {
                        lines[i] = "IconFile=" + absolute;
                        File.WriteAllLines(staged, lines, System.Text.Encoding.Unicode);
                    }
                    return;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                // A non-file icon location can be left for the Shell to resolve.
            }
        }

        private static async Task DeleteStagedShortcutLater(string path)
        {
            await Task.Delay(TimeSpan.FromMinutes(2)).ConfigureAwait(false);
            DeleteStagedShortcut(path);
        }

        private static void DeleteStagedShortcut(string path)
        {
            try
            {
                File.Delete(path);
                Directory.Delete(Path.GetDirectoryName(path));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        #endregion

        #region Reordering Logic (The Core Fix)

        /// <summary>
        /// Returns the step that finishes a move: it takes the dragged entry out of its frame. Null means "copy".
        /// Like Remove in the menu, it leaves the managed shortcut file in the profile.
        /// </summary>
        internal static Action MoveCompletion()
        {
            if (SettingsManager.ShortcutDropAction != ShortcutDropAction.Move || _draggedIcon == null) return null;
            string frameId = _frameId;
            int tab = _tabIndex;
            var panel = _sourceWrapPanel;
            var item = ResolveItem(_draggedIcon, _sourceItemsList);
            if (item == null) return null;
            return () =>
            {
                try
                {
                    object frame = FrameDataManager.FindFrameById(frameId);
                    var live = frame == null ? null : ResolveMenuItem(frame, tab, item);
                    if (live == null) return;
                    var tile = panel.Children.OfType<StackPanel>().FirstOrDefault(child =>
                        child.GetValue(ItemProperty) is JObject bound && (ReferenceEquals(bound, live) || JToken.DeepEquals(bound, live)));
                    var order = Ordered(Items((dynamic)frame, tab));
                    order.Remove(live);
                    if (SaveItemOrder(frame, tab, order) && tile != null) panel.Children.Remove(tile);
                }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.IconHandling,
                        $"The shortcut was copied, but could not be removed from its frame: {ex.Message}");
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgMoveFailed", ex.Message), Strings.DlgError);
                }
            };
        }

        private static StackPanel FindFolderTile(WrapPanel panel, Point point) =>
            IconFolderDrop.Find(panel, point, _draggedIcon, tile => tile.GetValue(ItemProperty) as JObject);

        private static bool CopyIntoFolder(WrapPanel panel, Point point, NonActivatingWindow window)
        {
            var tile = FindFolderTile(panel, point);
            if (tile == null) return false;
            string folder = (tile.GetValue(ItemProperty) as JObject)?["Filename"]?.ToString();
            var item = ResolveItem(_draggedIcon, _sourceItemsList);
            string staged = item == null || string.IsNullOrEmpty(folder) ? null : StageShortcut(item);
            // A failed export must not turn into an unexpected reorder.
            if (staged != null)
                _ = IconFolderDrop.CopyAsync(window, folder, staged, () => DeleteStagedShortcut(staged), MoveCompletion());
            return true;
        }

        private static (StackPanel target, bool before) FindDropTarget(WrapPanel panel, Point point)
        {
            StackPanel closest = null;
            bool before = false;
            double distance = double.PositiveInfinity;
            foreach (var tile in panel.Children.OfType<StackPanel>())
            {
                if (!tile.IsVisible || tile.GetValue(ItemProperty) == null) continue;
                if (panel is DataFrameIconPanel dataPanel && !dataPanel.IsTileInViewport(tile)) continue;
                var center = tile.TranslatePoint(new Point(tile.ActualWidth / 2, tile.ActualHeight / 2), panel);
                double next = (point - center).LengthSquared;
                if (next >= distance) continue;
                distance = next;
                closest = tile;
                before = point.X < center.X;
            }
            return (closest == _draggedIcon ? null : closest, before);
        }

        private static void Reorder(StackPanel target, bool before)
        {
            dynamic frame = FrameDataManager.FindFrameById(_frameId);
            if (frame == null || ActiveTab(frame) != _tabIndex) return;
            JArray live = Items(frame, _tabIndex);
            if (live == null || (!ReferenceEquals(live, _sourceItemsList) && !JToken.DeepEquals(live, _sourceItemsList))) return;
            var moved = ResolveItem(_draggedIcon, live);
            var anchor = ResolveItem(target, live);
            if (moved == null || anchor == null || moved == anchor) return;

            if (!ReorderItem((object)frame, _tabIndex, moved, anchor, before)) return;

            // Keep each existing icon's launch arguments, context menu and filter visibility.
            var children = _sourceWrapPanel.Children;
            children.Remove(_draggedIcon);
            children.Insert(children.IndexOf(target) + (before ? 0 : 1), _draggedIcon);
        }

        internal static bool ReorderItem(object source, int tab, JObject moved, JObject anchor, bool before)
        {
            dynamic frame = source;
            JArray live = Items(frame, tab);
            if (live == null || moved == anchor || moved?.Parent != live || anchor?.Parent != live) return false;

            var order = Ordered(live);
            if (order.Count != live.Count) return false;
            order.Remove(moved);
            order.Insert(order.IndexOf(anchor) + (before ? 0 : 1), moved);
            return SaveItemOrder(source, tab, order);
        }

        internal static bool SaveItemOrder(object source, int tab, List<JObject> order)
        {
            dynamic frame = source;
            JArray live = Items(frame, tab);
            if (live == null || live.Any(item => item is not JObject)) return false;
            var previousItems = live.OfType<JObject>().ToArray();
            var previousOrders = previousItems.Select(item => item["DisplayOrder"]).ToArray();
            object previousMain = tab == 0 ? frame.Items : null;
            try
            {
                live.RemoveAll();
                WriteOrder(live, order);
                if (tab == 0) frame.Items = live.DeepClone();
                FrameDataManager.SaveFrameData();
            }
            catch
            {
                live.RemoveAll();
                for (int i = 0; i < previousItems.Length; i++)
                {
                    if (previousOrders[i] == null) previousItems[i].Remove("DisplayOrder");
                    else previousItems[i]["DisplayOrder"] = previousOrders[i];
                    live.Add(previousItems[i]);
                }
                if (tab == 0) frame.Items = previousMain;
                throw;
            }

            return true;
        }

        #endregion

        #region Private Helper Methods (Visuals & Utils)

        // ... (Standard FindVisualParent, FindWrapPanel, GetCursorPos, DragPreview logic remains same) ...
        // Included for completeness to ensure the file compiles without missing refs

        private static T FindVisualParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject parent = VisualTreeHelper.GetParent(child);
            while (parent != null && !(parent is T))
            {
                parent = VisualTreeHelper.GetParent(parent);
            }
            return parent as T;
        }

        private static System.Windows.Point GetCursorPosition()
        {
            POINT point;
            GetCursorPos(out point);
            return new System.Windows.Point(point.X, point.Y);
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);

        private static void CreateDragPreview(StackPanel originalIcon)
        {
            try
            {
                if (_dragPreviewWindow != null)
                {
                    _dragPreviewWindow.Close();
                    _dragPreviewWindow = null;
                }

                _dragPreviewWindow = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = System.Windows.Media.Brushes.Transparent,
                    ShowInTaskbar = false,
                    Topmost = true,
                    ShowActivated = false,
                    Width = originalIcon.ActualWidth > 0 ? originalIcon.ActualWidth : 60,
                    Height = originalIcon.ActualHeight > 0 ? originalIcon.ActualHeight : 80,
                    IsHitTestVisible = false,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };

                // Clone visual content for preview
                StackPanel previewContent = new StackPanel { Width = originalIcon.Width, Margin = originalIcon.Margin, Opacity = 0.7 };

                // Copy Image/Grid
                var originalGrid = originalIcon.Children.OfType<Grid>().FirstOrDefault();
                var originalImage = originalIcon.Children.OfType<System.Windows.Controls.Image>().FirstOrDefault();

                if (originalGrid != null)
                {
                    // Clone Grid (Network Icon)
                    Grid previewGrid = new Grid { Width = originalGrid.Width, Height = originalGrid.Height, Margin = originalGrid.Margin };
                    var gridImage = originalGrid.Children.OfType<System.Windows.Controls.Image>().FirstOrDefault();
                    if (gridImage != null) previewGrid.Children.Add(new System.Windows.Controls.Image { Source = gridImage.Source, Width = gridImage.Width, Height = gridImage.Height, Margin = gridImage.Margin });

                    var netInd = originalGrid.Children.OfType<TextBlock>().FirstOrDefault();
                    if (netInd != null) previewGrid.Children.Add(new TextBlock { Text = netInd.Text, FontSize = netInd.FontSize, Foreground = netInd.Foreground, Margin = netInd.Margin });

                    previewContent.Children.Add(previewGrid);
                }
                else if (originalImage != null)
                {
                    previewContent.Children.Add(new System.Windows.Controls.Image { Source = originalImage.Source, Width = originalImage.Width, Height = originalImage.Height, Margin = originalImage.Margin });
                }

                // Copy Label
                var originalLabel = originalIcon.Children.OfType<TextBlock>().FirstOrDefault();
                if (originalLabel != null)
                {
                    previewContent.Children.Add(new TextBlock
                    {
                        Text = originalLabel.Text,
                        TextWrapping = originalLabel.TextWrapping,
                        TextAlignment = originalLabel.TextAlignment,
                        Foreground = originalLabel.Foreground,
                        Width = originalLabel.Width
                    });
                }

                _dragPreviewWindow.Content = previewContent;

                new System.Windows.Interop.WindowInteropHelper(_dragPreviewWindow).EnsureHandle();
                UpdateDragPreviewPosition(GetCursorPosition());
                _dragPreviewWindow.Show();
            }
            catch { }
        }

        private static void UpdateDragPreviewPosition(System.Windows.Point screenPosition)
        {
            if (_dragPreviewWindow != null)
            {
                var handle = new System.Windows.Interop.WindowInteropHelper(_dragPreviewWindow).Handle;
                const uint keepSizeZOrderAndFocus = 0x0001 | 0x0004 | 0x0010;
                SetWindowPos(handle, IntPtr.Zero, (int)screenPosition.X + 10, (int)screenPosition.Y - 10,
                    0, 0, keepSizeZOrderAndFocus);
            }
        }

        private static void ShowDropZoneIndicators(WrapPanel panel, Point point)
        {
            var folder = FindFolderTile(panel, point);
            var (target, before) = folder != null ? (folder, false) : FindDropTarget(panel, point);
            if (_marker != null && _marker.AdornedElement == target && _marker.Before == before &&
                _marker.IntoFolder == (folder != null)) return;
            RemoveMarker();
            if (target == null) return;
            var layer = AdornerLayer.GetAdornerLayer(target);
            if (layer == null) return;
            _marker = new InsertionMarker(target, before, folder != null);
            markerPanel = panel;
            layer.Add(_marker);
        }

        private static void RemoveMarker()
        {
            if (_marker == null) return;
            (VisualTreeHelper.GetParent(_marker) as AdornerLayer)?.Remove(_marker);
            _marker = null;
            markerPanel = null;
        }

        private sealed class InsertionMarker : Adorner
        {
            public bool Before { get; }
            public bool IntoFolder { get; }
            public InsertionMarker(UIElement element, bool before, bool intoFolder) : base(element)
            {
                Before = before;
                IntoFolder = intoFolder;
                IsHitTestVisible = false;
            }

            protected override void OnRender(DrawingContext drawing)
            {
                if (IntoFolder)
                {
                    drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(70, 30, 144, 255)),
                        new Pen(Brushes.DodgerBlue, 2), new Rect(AdornedElement.RenderSize), 4, 4);
                    return;
                }
                double x = Before ? 0 : AdornedElement.RenderSize.Width - 3;
                drawing.DrawRoundedRectangle(Brushes.DodgerBlue, null,
                    new Rect(x, 0, 3, AdornedElement.RenderSize.Height), 1.5, 1.5);
            }
        }
        #endregion
    }
}
