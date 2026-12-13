using Strings = Desktop_Frames.Localization.Strings;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Desktop_Frames
{
    public partial class PortalFramemanager
    {
        private bool? _reportedAvailability;
        private void TriggerSync(bool immediate = false)
        {
            _dispatcher.InvokeAsync(() =>
            {
                if (_disposed) return;
                _debounceTimer.Stop();
                if (immediate)
                    _ = RunReconcilerAsync();
                else
                    _debounceTimer.Start();
            }, DispatcherPriority.Background);
        }

        private void ProcessPendingEvents(object sender, EventArgs e)
        {
            _debounceTimer.Stop();
            _ = RunReconcilerAsync();
        }

        private async void CheckFolderAvailability(object sender, EventArgs e)
        {
            _retryTimer.Stop();
            if (_disposed || _runningGeneration == _navigationGeneration) return;

            var watcher = _watcher;
            if (watcher == null)
            {
                await RunReconcilerAsync();
                return;
            }

            // A watcher can remain open after its folder is renamed, without notifying us.
            string path = _targetFolderPath;
            bool available = await Task.Run(() => Directory.Exists(path));
            if (_disposed || _watcher != watcher) return;

            if (!available)
                ShowUnavailable();
            ScheduleAvailabilityCheck();
        }

        private void ScheduleAvailabilityCheck()
        {
            if (string.IsNullOrWhiteSpace(_targetFolderPath)) return;
            _retryTimer.Interval = TimeSpan.FromSeconds(_watcher == null ? 5 : 10);
            _retryTimer.Start();
        }

        private FileSystemWatcher TryWatchFolder(string path)
        {
            FileSystemWatcher watcher = null;
            try
            {
                watcher = new FileSystemWatcher(path)
                {
                    IncludeSubdirectories = false,
                    InternalBufferSize = 65536
                };
                watcher.Created += (s, e) => TriggerSync();
                watcher.Deleted += (s, e) => TriggerSync();
                watcher.Renamed += (s, e) => TriggerSync();
                watcher.Error += (s, e) => _dispatcher.InvokeAsync(() =>
                {
                    if (_disposed || _watcher != watcher) return;
                    _watcher.Dispose();
                    _watcher = null;
                    TriggerSync(immediate: true);
                });
                watcher.EnableRaisingEvents = true;
                return watcher;
            }
            catch (Exception)
            {
                watcher?.Dispose();
                // If the watcher cannot be installed, periodic scans still keep the frame current.
                return null;
            }
        }

        private async Task RunReconcilerAsync()
        {
            if (_disposed) return;
            int generation = _navigationGeneration;
            if (_runningGeneration == generation)
            {
                _syncRequested = true;
                return;
            }
            _runningGeneration = generation;
            _syncRequested = false;
            _retryTimer.Stop();
            string targetPath = _targetFolderPath;
            bool shouldWatch = _watcher == null;
            FileSystemWatcher newWatcher = null;

            try
            {
                var entries = await Task.Run(() =>
                {
                    if (string.IsNullOrWhiteSpace(targetPath)) return null;
                    if (shouldWatch)
                    {
                        if (!Directory.Exists(targetPath)) return null;
                        newWatcher = TryWatchFolder(targetPath);
                    }

                    var files = new Dictionary<string, (bool IsFolder, DateTime Modified, long Size, bool IsNetwork)>(StringComparer.OrdinalIgnoreCase);
                    foreach (var item in new DirectoryInfo(targetPath).EnumerateFileSystemInfos())
                    {
                        FileAttributes attributes = item.Attributes;
                        if (CoreUtilities.IsTemporaryFile(item.FullName, attributes)) continue;

                        bool isFolder = (attributes & FileAttributes.Directory) != 0;
                        long size = !isFolder && item is FileInfo file ? file.Length : 0;
                        files[item.FullName] = (isFolder, item.LastWriteTimeUtc, size, Framemanager.IsNetworkPath(item.FullName));
                    }
                    return files;
                });

                if (_disposed || generation != _navigationGeneration) return;
                if (entries == null)
                {
                    ShowUnavailable();
                    return;
                }

                if (newWatcher != null)
                {
                    _watcher = newWatcher;
                    newWatcher = null;
                }
                if (_targetStatus != null) _targetStatus.Visibility = Visibility.Collapsed;
                _entries = entries;
                if (_reportedAvailability == false)
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Portals,
                        $"Portal folder '{targetPath}' is available again ({entries.Count} items).");
                _reportedAvailability = true;

                HashSet<string> current;
                if (_isDetailsView && _detailsListView != null)
                {
                    var items = _detailsListView.Items;
                    var rows = ReadAllDetailsRows(items);
                    current = rows.Select(row => row.FullPath).Where(path => path != null)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var row in rows.Where(row => row.FullPath != null && !entries.ContainsKey(row.FullPath)))
                    {
                        items.Remove(row);
                    }
                }
                else
                {
                    current = _wpcont.Children.OfType<StackPanel>()
                        .Select(tile => tile.Tag?.GetType().GetProperty("FilePath")?.GetValue(tile.Tag)?.ToString())
                        .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (string path in current.Where(path => !entries.ContainsKey(path)))
                        RemoveIcon(path);
                }

                bool added = false;
                foreach (string path in entries.Keys.Where(path => !current.Contains(path)))
                {
                    await _dispatcher.InvokeAsync(() =>
                    {
                        if (!_disposed && generation == _navigationGeneration)
                            AddIcon(path);
                    }, DispatcherPriority.Background);
                    if (_disposed || generation != _navigationGeneration) return;
                    added = true;
                }
                if (added) SortContents();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                if (!_disposed && generation == _navigationGeneration)
                    ShowUnavailable(ex);
            }
            catch (Exception ex)
            {
                LogManager.LogError(LogManager.LogCategory.Portals, $"Could not refresh Portal folder '{targetPath}'", ex);
            }
            finally
            {
                newWatcher?.Dispose();
                if (!_disposed && generation == _navigationGeneration)
                {
                    _runningGeneration = null;
                    if (_syncRequested)
                        TriggerSync(immediate: true);
                    else
                        ScheduleAvailabilityCheck();
                }
            }
        }

        private void ShowUnavailable(Exception? error = null)
        {
            if (_reportedAvailability != false)
            {
                string reason = error == null ? "The folder could not be reached." : $"{error.GetType().Name}: {error.Message}";
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.Portals,
                    $"Portal folder '{_targetFolderPath ?? "(unconfigured)"}' is unavailable. {reason}");
            }
            _reportedAvailability = false;
            _watcher?.Dispose();
            _watcher = null;
            if (_targetStatus == null) return;
            _targetStatus.Text = Strings.NetOffline;
            _targetStatus.Visibility = Visibility.Visible;
        }

        private void InitializeFrameContents()
        {
            _dispatcher.Invoke(() =>
            {
                _wpcont.Children.Clear();
                if (_detailsListView != null) _detailsListView.Items.Clear(); // --- STEP 5: Clear Details table ---
            });

            // --- NAVIGATION LAG FIX ---
            // Pass 'true' to completely bypass the FileWatcher's 500ms debounce timer.
            // This guarantees the folder begins loading instantly upon click.
            TriggerSync(immediate: true);

        }

        /// <summary>
        /// Safely switches the monitored folder without destroying the frame window.
        /// </summary>
        public void NavigateTo(string newPath)
        {
            if (_disposed || string.IsNullOrWhiteSpace(newPath)) return;

            _navigationGeneration++;
            _targetFolderPath = newPath;
            _reportedAvailability = null;
            _watcher?.Dispose();
            _watcher = null;
            _entries = null;
            if (_targetStatus != null)
            {
                _targetStatus.Text = Strings.NetChecking;
                _targetStatus.Visibility = Visibility.Visible;
            }

            InitializeFrameContents();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _watcher?.Dispose();
            _watcher = null;
            _retryTimer.Stop();
            _retryTimer.Tick -= CheckFolderAvailability;
            _debounceTimer.Stop();
            _debounceTimer.Tick -= ProcessPendingEvents;
        }
    }
}
