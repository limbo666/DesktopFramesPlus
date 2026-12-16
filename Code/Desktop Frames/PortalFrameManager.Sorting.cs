using Strings = Desktop_Frames.Localization.Strings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace Desktop_Frames
{
    public partial class PortalFramemanager
    {
        public string CycleSortMode()
        {
            // --- STEP 6 FIX: Completely disable CTRL+Click sort cycling when in Details/List View ---
            if (_isDetailsView) return null;

            _sortMode++;
            if (_sortMode > 3) _sortMode = 0;

            // Save state using the existing updater
            Framemanager.UpdateFrameProperty(_frame, "SortMode", _sortMode.ToString(), "Updated portal sort mode");

            string[] modeNames = { "Name", "Date Modified", "Type", "Size" };
            string activeMode = modeNames[_sortMode];

            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Portals, $"Portal frame sorted by: {activeMode}");

            SortContents();

            return activeMode;
        }

        // --- STEP 7: Handle Column Header Clicking & Arrow Indicators ---
        private void SortDetailsViewColumn(GridViewColumnHeader headerClicked)
        {
            GridView gridView = _detailsListView?.View as GridView;
            if (gridView == null || headerClicked?.Column == null) return;
            string headerText = headerClicked.Column.Header?.ToString();
            if (string.IsNullOrEmpty(headerText) || headerText.StartsWith("#")) return; // Ignore index column

            string cleanHeader = headerText.Replace(" ▲", "").Replace(" ▼", "");

            // Toggle direction if clicking the same column, otherwise default to Ascending
            if (_currentSortColumn == headerClicked.Column)
            {
                _sortAscending = !_sortAscending;
            }
            else
            {
                _currentSortColumn = headerClicked.Column;
                _sortAscending = true;
            }

            // Strip arrows from all columns
            foreach (var col in gridView.Columns)
            {
                if (col.Header != null)
                {
                    col.Header = col.Header.ToString().Replace(" ▲", "").Replace(" ▼", "");
                }
            }

            // Apply arrow to clicked column
            headerClicked.Column.Header = cleanHeader + (_sortAscending ? " ▲" : " ▼");

            // Map column name to _sortMode
            // Not a switch: the column headers are translated, so the labels
            // are not compile-time constants any more.
            if (cleanHeader == Strings.ColDateModified) _sortMode = 1;
            else if (cleanHeader == Strings.ColType) _sortMode = 2;
            else if (cleanHeader == Strings.ColSize) _sortMode = 3;
            else _sortMode = 0; // Name

            Framemanager.UpdateFrameProperty(_frame, "SortMode", _sortMode.ToString(), "Updated portal sort mode from header click");
            SortContents();
        }

        private void SortContents()
        {
            _dispatcher.Invoke(() =>
            {
                // --- STEP 7: Branch Sorting for Details View with Direction Support ---
                if (_isDetailsView && _detailsListView != null)
                {
                    var items = _detailsListView.Items;
                    var listItems = ReadAllDetailsRows(items);
                    if (listItems.Count == 0) return;

                    IEnumerable<PortalItemModel> sortedList;
                    switch (_sortMode)
                    {
                        case 1:
                            sortedList = _sortAscending
                                ? listItems.OrderByDescending(i => i.IsFolder).ThenBy(i => i.RawDateModified)
                                : listItems.OrderByDescending(i => i.IsFolder).ThenByDescending(i => i.RawDateModified);
                            break;
                        case 2:
                            sortedList = _sortAscending
                                ? listItems.OrderByDescending(i => i.IsFolder).ThenBy(i => i.Type)
                                : listItems.OrderByDescending(i => i.IsFolder).ThenByDescending(i => i.Type);
                            break;
                        case 3:
                            sortedList = _sortAscending
                                ? listItems.OrderByDescending(i => i.IsFolder).ThenBy(i => i.RawSizeBytes)
                                : listItems.OrderByDescending(i => i.IsFolder).ThenByDescending(i => i.RawSizeBytes);
                            break;
                        default:
                            sortedList = _sortAscending
                                ? listItems.OrderByDescending(i => i.IsFolder).ThenBy(i => i.Name)
                                : listItems.OrderByDescending(i => i.IsFolder).ThenByDescending(i => i.Name);
                            break;
                    }

                    items.Clear();
                    foreach (var item in sortedList) items.Add(item);
                    // Reapply the active filter to the rebuilt rows.
                    if (items.Filter != null) items.Refresh();
                    return;
                }
                // -----------------------------------------------

                var children = _wpcont.Children.OfType<StackPanel>().ToList();
                if (children.Count == 0) return;

                _wpcont.Children.Clear();

                string GetPath(StackPanel sp)
                {
                    dynamic tag = sp.Tag;
                    return tag?.GetType().GetProperty("FilePath")?.GetValue(tag)?.ToString() ?? "";
                }

                bool IsFolder(StackPanel sp)
                {
                    dynamic tag = sp.Tag;
                    return tag != null && tag.GetType().GetProperty("IsFolder")?.GetValue(tag) as bool? == true;
                }

                IEnumerable<StackPanel> sorted;

                switch (_sortMode)
                {
                    case 1: // Date Modified (Newest first)
                        sorted = children.OrderByDescending(IsFolder)
                                         .ThenByDescending(sp => _entries != null && _entries.TryGetValue(GetPath(sp), out var entry) ? entry.Modified : DateTime.MinValue);
                        break;
                    case 2: // Type (A-Z)
                        sorted = children.OrderByDescending(IsFolder)
                                         .ThenBy(sp => System.IO.Path.GetExtension(GetPath(sp))?.ToLower() ?? "");
                        break;
                    case 3: // Size (Largest first)
                        sorted = children.OrderByDescending(IsFolder)
                                         .ThenByDescending(sp => _entries != null && _entries.TryGetValue(GetPath(sp), out var entry) ? entry.Size : 0);
                        break;
                    default: // 0 = Name (A-Z)
                        sorted = children.OrderByDescending(IsFolder)
                                         .ThenBy(sp => System.IO.Path.GetFileName(GetPath(sp))?.ToLower() ?? "");
                        break;
                }

                foreach (var sp in sorted)
                {
                    _wpcont.Children.Add(sp);
                }
            });
        }
        // --- SORTING ENGINE END ---
    }
}
