using Strings = Desktop_Frames.Localization.Strings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Desktop_Frames
{
    public partial class PortalFramemanager
    {
        private void TriggerColumnSave()
        {
            if (_columnSaveTimer == null)
            {
                _columnSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _columnSaveTimer.Tick += (s, e) => { _columnSaveTimer.Stop(); SaveColumnState(); };
            }
            _columnSaveTimer.Stop();
            _columnSaveTimer.Start();
        }

        private void SaveColumnState()
        {
            if (!_isDetailsView || _detailsListView?.View as GridView == null) return;
            var gridView = _detailsListView.View as GridView;

            var parts = new List<string>();
            foreach (var col in gridView.Columns)
            {
                string cleanName = col.Header?.ToString().Replace(" ▲", "").Replace(" ▼", "") ?? "";
                if (string.IsNullOrEmpty(cleanName)) continue;
                double w = col.Width;
                string wStr = double.IsNaN(w) ? "-1" : w.ToString("F0");
                parts.Add($"{cleanName}:{wStr}");
            }
            string savedString = string.Join(";", parts);
            Framemanager.UpdateFrameProperty(_frame, "DetailsViewColumns", savedString, "Saved Details View columns");
            LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Portals, $"Saved portal column state: {savedString}");
        }

        private void LoadColumnState(GridView gridView, string overrideString = null)
        {
            if (gridView == null) return;

            string savedColumns = overrideString;
            if (savedColumns == null)
            {
                try
                {
                    IDictionary<string, object> frameDict = _frame is IDictionary<string, object> dict ? dict : ((Newtonsoft.Json.Linq.JObject)_frame).ToObject<IDictionary<string, object>>();
                    savedColumns = frameDict.ContainsKey("DetailsViewColumns") ? frameDict["DetailsViewColumns"]?.ToString() : null;
                }
                catch { }
            }

            if (string.IsNullOrEmpty(savedColumns)) return;

            try
            {
                var existingCols = gridView.Columns.ToList();
                gridView.Columns.Clear();

                var entries = savedColumns.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                var processedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var entry in entries)
                {
                    var parts = entry.Split(':');
                    if (parts.Length != 2) continue;
                    string colName = parts[0];
                    if (double.TryParse(parts[1], out double w))
                    {
                        var match = existingCols.FirstOrDefault(c => string.Equals(c.Header?.ToString().Replace(" ▲", "").Replace(" ▼", ""), colName, StringComparison.OrdinalIgnoreCase));
                        if (match != null)
                        {
                            match.Width = (w == -1) ? double.NaN : w;
                            gridView.Columns.Add(match);
                            processedNames.Add(colName);
                        }
                    }
                }

                // Append any fallback columns that weren't in the saved string
                foreach (var col in existingCols)
                {
                    string cleanName = col.Header?.ToString().Replace(" ▲", "").Replace(" ▼", "") ?? "";
                    if (!processedNames.Contains(cleanName))
                    {
                        gridView.Columns.Add(col);
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Portals, $"Error loading column state: {ex.Message}");
            }
        }
        // --------------------------------------------------------------------

        private void AttachGridViewHeaderMenu(object sender, RoutedEventArgs e)
        {
            GridView gridView = _detailsListView?.View as GridView;
            if (gridView == null) return;

            ContextMenu headerMenu = new FrameContextMenu((object)_frame);

            foreach (var col in gridView.Columns)
            {
                string cleanName = col.Header?.ToString().Replace(" ▲", "").Replace(" ▼", "") ?? "";
                if (string.IsNullOrEmpty(cleanName)) continue;

                var targetCol = col;
                // Double.IsNaN check guarantees auto-sized columns show as checked!
                MenuItem colItem = new MenuItem { Header = cleanName, IsCheckable = true, IsChecked = double.IsNaN(targetCol.Width) || targetCol.Width > 0 };
                colItem.Click += (ms, me) =>
                {
                    targetCol.Width = colItem.IsChecked ? Double.NaN : 0;
                    TriggerColumnSave(); // Save visibility change
                };
                headerMenu.Items.Add(colItem);
            }

            headerMenu.Items.Add(new Separator());

            MenuItem resetSortItem = new MenuItem { Header = Strings.MenuResetSorting };
            resetSortItem.Click += (ms, me) => { _sortMode = 0; SortContents(); };
            headerMenu.Items.Add(resetSortItem);

            MenuItem resetColsItem = new MenuItem { Header = Strings.MenuResetColumns };
            resetColsItem.Click += (ms, me) =>
            {
                string defaultLayout = "#:30;Name:160;Date modified:110;Type:90;Size:70";
                Framemanager.UpdateFrameProperty(_frame, "DetailsViewColumns", defaultLayout, "Reset column layout");
                LoadColumnState(gridView, defaultLayout);
            };
            headerMenu.Items.Add(resetColsItem);

            var headerRow = FindVisualChild<GridViewHeaderRowPresenter>(_detailsListView);
            if (headerRow != null) headerRow.ContextMenu = headerMenu;
        }
    }
}
