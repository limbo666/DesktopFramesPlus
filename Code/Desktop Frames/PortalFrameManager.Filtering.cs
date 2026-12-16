using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames
{
    public partial class PortalFramemanager
    {
        private static List<PortalItemModel> ReadAllDetailsRows(ItemCollection items)
        {
            var filter = items.Filter;
            try
            {
                // ItemCollection enumerates only visible rows while filtered.
                if (filter != null) items.Filter = null;
                return items.OfType<PortalItemModel>().ToList();
            }
            finally
            {
                if (filter != null) items.Filter = filter;
            }
        }

        /// <summary>
        /// Updates the current filter and refreshes the visibility of all items.
        /// Publicly called by Framemanager when the user types in the filter bar.
        /// </summary>
        public void ApplyFilter(string filterText)
        {
            _currentFilter = filterText;
            _dispatcher.Invoke(() =>
            {
                // --- STEP 5: Apply Filter to Details View ---
                if (_isDetailsView && _detailsListView != null)
                {
                    var view = System.Windows.Data.CollectionViewSource.GetDefaultView(_detailsListView.Items);
                    if (view != null)
                    {
                        view.Filter = item =>
                        {
                            if (item is PortalItemModel model && !string.IsNullOrEmpty(model.FullPath))
                            {
                                return ShouldShowItem(model.FullPath);
                            }
                            return true;
                        };
                        view.Refresh();
                    }
                    return;
                }
                // --------------------------------------------
                foreach (StackPanel sp in _wpcont.Children.OfType<StackPanel>())
                {
                    if (sp.Tag != null)
                    {
                        // Safely retrieve path from anonymous type or object
                        string path = sp.Tag.GetType().GetProperty("FilePath")?.GetValue(sp.Tag)?.ToString();
                        if (!string.IsNullOrEmpty(path))
                        {
                            sp.Visibility = ShouldShowItem(path) ? Visibility.Visible : Visibility.Collapsed;
                        }
                    }
                }
            });
        }



        /// <summary>
        /// Determines if a file should be visible based on the current filter.
        /// Supports "Smart Match" if NoWildcardsOnPortalFilter is enabled.
        /// </summary>
        private bool ShouldShowItem(string filePath)
        {
            if (string.IsNullOrWhiteSpace(_currentFilter)) return true;

            string fileName = System.IO.Path.GetFileName(filePath);
            var terms = _currentFilter.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
                                      .Select(t => t.Trim())
                                      .ToList();

            bool hasIncludeRules = terms.Any(t => !t.StartsWith(">"));
            bool matchesInclude = !hasIncludeRules;
            bool matchesExclude = false;

            foreach (var term in terms)
            {
                if (string.IsNullOrEmpty(term)) continue;

                string pattern = term;
                bool isExclude = false;

                // 1. Identify Exclusion
                if (pattern.StartsWith(">"))
                {
                    isExclude = true;
                    pattern = pattern.Substring(1); // Remove '>' prefix
                }

                // 2. Apply Smart Wildcards (Hidden Option)
                // Logic: If user wants "No Wildcards", we treat text as "Contains".
                // We only auto-wrap if the user hasn't typed wildcards themselves.
                if (SettingsManager.NoWildcardsOnPortalFilter)
                {
                    if (!pattern.Contains("*") && !pattern.Contains("?"))
                    {
                        pattern = "*" + pattern + "*";
                    }
                }

                // 3. Match
                if (isExclude)
                {
                    if (IsMatch(fileName, pattern))
                    {
                        matchesExclude = true;
                        break; // Hard fail
                    }
                }
                else
                {
                    if (IsMatch(fileName, pattern))
                    {
                        matchesInclude = true;
                    }
                }
            }

            return !matchesExclude && matchesInclude;
        }




        /// <summary>
        /// Simple glob matching (* and ?)
        /// </summary>
        private bool IsMatch(string text, string pattern)
        {
            // Use VB's Like operator or simple Regex.
            // For a dependency-free C# solution, we convert glob to regex.
            try
            {
                string regexPattern = "^" + System.Text.RegularExpressions.Regex.Escape(pattern)
                                      .Replace(@"\*", ".*")
                                      .Replace(@"\?", ".") + "$";
                return System.Text.RegularExpressions.Regex.IsMatch(text, regexPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            catch { return false; }
        }
        // --- FILTERING ENGINE END ---
    }
}
