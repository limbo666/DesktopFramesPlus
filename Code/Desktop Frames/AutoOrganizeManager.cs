using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Desktop_Frames.Localization;
using Microsoft.VisualBasic.FileIO; // Required for sending to Recycle Bin

namespace Desktop_Frames
{
    public enum RuleConflictAction { Rename, Overwrite, Skip }

    public class OrganizeRule
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; }
        public string Extensions { get; set; } = "";
        public string NameContains { get; set; } = "";
        public string TargetFolderPath { get; set; }
        public RuleConflictAction ConflictAction { get; set; } = RuleConflictAction.Rename;
        public bool AutoCreateFrame { get; set; } = false;
        public bool IsEnabled { get; set; } = true;
        public int Priority { get; set; } = 0;
        public DateTime? LastRun { get; set; }

        internal OrganizeRule Copy() => (OrganizeRule)MemberwiseClone();
    }

    internal sealed record OrganizerMove(string FileName, string? RuleId, string? RuleName, string? Destination,
        string Action, bool AutoCreatePortal);

    public static class AutoOrganizeManager
    {
        private static FileSystemWatcher _watcher;
        private static readonly OrganizerRuleStore ruleStore = new();
        private static readonly SemaphoreSlim moveGate = new(1, 1);
        private static long activityGeneration;
        private static readonly string _desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        public static IReadOnlyList<OrganizeRule> Rules => ReadRules().Rules;

        public static void Initialize()
        {
            Stop();
            ruleStore.Load(ProfileManager.CurrentProfileDir);
            if (SettingsManager.EnableAutoOrganize) Start();
        }

        internal static OrganizerRulesSnapshot ReadRules() => ruleStore.Read();

        internal static OrganizerRulesSnapshot ReplaceRules(string profileDirectory, string revision,
            IEnumerable<OrganizeRule> rules) => ruleStore.Replace(profileDirectory, revision, rules);

        internal static bool IsWatching => _watcher?.EnableRaisingEvents == true;

        public static void Start()
        {
            if (_watcher != null) return;

            try
            {
                _watcher = new FileSystemWatcher(_desktopPath)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
                    EnableRaisingEvents = false
                };

                // --- THE BROWSER SHIELD ---
                // Delay exactly 3 seconds before processing. This prevents browsers from panicking 
                // and deleting the file when we move it before they finish writing the Mark of the Web!
                var watcher = _watcher;
                watcher.Created += (s, e) => QueueFile(watcher, e.FullPath);
                watcher.Renamed += (s, e) => QueueFile(watcher, e.FullPath);
                watcher.EnableRaisingEvents = true;

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General, "Auto-Organize engine started.");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, $"Failed to start Auto-Organize: {ex.Message}");
            }
        }

        public static void Stop()
        {
            Interlocked.Increment(ref activityGeneration);
            if (_watcher != null)
            {
                var watcher = _watcher;
                _watcher = null;
                watcher.Dispose();
                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General, "Auto-Organize engine stopped.");
            }
        }
  
        private static void QueueFile(FileSystemWatcher watcher, string path)
        {
            long generation = Interlocked.Read(ref activityGeneration);
            if (!ReferenceEquals(_watcher, watcher) || !watcher.EnableRaisingEvents) return;
            var snapshot = ReadRules();
            _ = Task.Run(async () =>
            {
                await Task.Delay(3000);
                await ProcessFileAsync(path, snapshot, generation);
            });
        }

        public static void ProcessDesktopNow(bool silent = false)
        {
            long generation = Interlocked.Read(ref activityGeneration);
            var snapshot = ReadRules();
            if (snapshot.Rules.Count == 0) return;

            _ = Task.Run(async () =>
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(_desktopPath))
                    {
                        if (!CanRun(snapshot, generation)) return;
                        await ProcessFileAsync(file, snapshot, generation);
                    }

                    if (!silent && CanRun(snapshot, generation))
                        _ = Application.Current?.Dispatcher.InvokeAsync(() =>
                            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgDesktopOrganized, Strings.DlgSuccess));
                }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, $"Error organizing desktop: {ex.Message}");
                }
            });
        }

        private static bool CanRun(OrganizerRulesSnapshot snapshot, long generation) =>
            generation == Interlocked.Read(ref activityGeneration) &&
            SettingsManager.EnableAutoOrganize && ruleStore.IsCurrent(snapshot);

        private static async Task ProcessFileAsync(string filePath, OrganizerRulesSnapshot snapshot, long generation)
        {
            if (!CanRun(snapshot, generation) || !File.Exists(filePath)) return;
            var rule = MatchRule(snapshot.Rules, Path.GetFileName(filePath), out _);
            if (rule != null)
                await ExecuteMoveAsync(filePath, rule, snapshot, generation);
        }

        private static OrganizeRule? MatchRule(IReadOnlyList<OrganizeRule> rules, string fileName, out string action)
        {
            switch (Path.GetExtension(fileName).ToLowerInvariant())
            {
                case ".lnk": case ".url": case ".crdownload": case ".part": case ".tmp":
                    action = "ignored";
                    return null;
            }

            action = "no-match";
            return rules.FirstOrDefault(rule => rule.IsEnabled && DoesFileMatchRule(fileName, rule));
        }

        internal static OrganizerMove[] Preview(OrganizerRulesSnapshot snapshot, IReadOnlyList<string>? fileNames,
            CancellationToken cancellation)
        {
            if (snapshot.LoadError != null) throw new InvalidDataException(snapshot.LoadError);
            IEnumerable<string?> names = fileNames ?? Directory.EnumerateFiles(_desktopPath).Select(Path.GetFileName);
            var orderedNames = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                cancellation.ThrowIfCancellationRequested();
                if (orderedNames.Count == 5000)
                    throw new ArgumentException("Include at most 5000 filenames in a preview.");
                if (string.IsNullOrWhiteSpace(name) || name is "." or ".." ||
                    name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new ArgumentException("Preview inputs must be desktop file names without directories.");
                orderedNames.Add(name);
            }

            var moves = new List<OrganizerMove>(orderedNames.Count);
            foreach (var name in orderedNames)
            {
                cancellation.ThrowIfCancellationRequested();
                var rule = MatchRule(snapshot.Rules, name, out string action);
                if (rule == null)
                {
                    moves.Add(new(name, null, null, null, action, false));
                    continue;
                }

                try { moves.Add(PlanMove(Path.Combine(_desktopPath, name), rule)); }
                catch (ArgumentException) { moves.Add(new(name, rule.Id, rule.Name, null, "invalid-target", false)); }
            }
            return moves.ToArray();
        }

        /// <summary>
        /// True when the file matches one of the patterns in a rule's extension list.
        ///
        /// The asterisk has to behave like a wildcard here. The presets rely on it:
        /// "Documents" is "*.doc*; *.pdf; *.txt; *.rtf; *.xls*; *.ppt*", where the
        /// trailing asterisk is what is meant to cover .docx and .xlsx alongside the
        /// older .doc and .xls.
        ///
        /// The previous version removed every asterisk and compared the result to the
        /// file extension for equality, so "*.doc*" became ".doc" and matched .doc but
        /// not .docx — the preset quietly ignored every modern Office file.
        ///
        /// That exact comparison is kept as a first check, so any list that worked
        /// before still works, including entries someone typed without a wildcard.
        /// </summary>
        private static bool MatchesAnyExtensionPattern(string fileName, string patterns)
        {
            string name = Path.GetFileName(fileName).ToLowerInvariant();
            string ext = Path.GetExtension(fileName).ToLowerInvariant();

            foreach (string raw in patterns.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string pattern = raw.Trim().ToLowerInvariant();
                if (pattern.Length == 0) continue;

                // Old behaviour, preserved: "*.pdf" stripped of asterisks is ".pdf".
                if (pattern.Replace("*", "") == ext) return true;

                // New: the asterisk now stands for anything, on the whole file name.
                if (pattern.IndexOf('*') >= 0)
                {
                    string expression = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*") + "$";
                    if (System.Text.RegularExpressions.Regex.IsMatch(name, expression)) return true;
                }
            }

            return false;
        }

        private static bool DoesFileMatchRule(string fileName, OrganizeRule rule)
        {
            // 1. Check Extensions
            if (!string.IsNullOrWhiteSpace(rule.Extensions) && !rule.Extensions.Contains("*.*") && rule.Extensions.Trim() != "*")
            {
                // If the file matches none of the patterns, reject it
                if (!MatchesAnyExtensionPattern(fileName, rule.Extensions)) return false;
            }

            // 2. Check Name Contains (AND condition)
            if (!string.IsNullOrWhiteSpace(rule.NameContains))
            {
                // If the filename does NOT contain the required text, reject it
                if (fileName.IndexOf(rule.NameContains, StringComparison.OrdinalIgnoreCase) == -1)
                    return false;
            }

            // If it survived both filters, it is a perfect match!
            return true;
        }

        private static OrganizerMove PlanMove(string sourcePath, OrganizeRule rule)
        {
            string fileName = Path.GetFileName(sourcePath);
            string destination = Path.Combine(OrganizerRuleStore.NormalizePath(rule.TargetFolderPath), fileName);
            string action = "move";
            if (string.Equals(Path.GetFullPath(sourcePath), destination, StringComparison.OrdinalIgnoreCase))
                action = "same-folder";
            else if (Directory.Exists(destination))
                action = "blocked-directory";
            else if (File.Exists(destination))
            {
                switch (rule.ConflictAction)
                {
                    case RuleConflictAction.Skip:
                        action = "skip";
                        break;
                    case RuleConflictAction.Overwrite:
                        action = "overwrite";
                        break;
                    default:
                        action = "rename";
                        string folder = Path.GetDirectoryName(destination);
                        string name = Path.GetFileNameWithoutExtension(fileName);
                        string extension = Path.GetExtension(fileName);
                        int sequence = 1;
                        do { destination = Path.Combine(folder, $"{name} ({sequence++}){extension}"); }
                        while (Path.Exists(destination));
                        break;
                }
            }

            return new(fileName, rule.Id, rule.Name, destination, action,
                rule.AutoCreateFrame && action is ("move" or "rename" or "overwrite"));
        }

        private static async Task ExecuteMoveAsync(string sourcePath, OrganizeRule rule,
            OrganizerRulesSnapshot snapshot, long generation)
        {
            try
            {
                if (!await WaitForFileUnlockAsync(sourcePath, 60000, () => CanRun(snapshot, generation))) return;

                OrganizerMove plan;
                await moveGate.WaitAsync();
                try
                {
                    if (!CanRun(snapshot, generation) || !File.Exists(sourcePath)) return;
                    plan = PlanMove(sourcePath, rule);
                    if (plan.Action is not ("move" or "rename" or "overwrite")) return;

                    string folder = Path.GetDirectoryName(plan.Destination);
                    if (!CanRun(snapshot, generation)) return;
                    Directory.CreateDirectory(folder);
                    if (!CanRun(snapshot, generation)) return;
                    if (plan.Action == "overwrite")
                        FileSystem.DeleteFile(plan.Destination, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    File.Move(sourcePath, plan.Destination);
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                        $"Auto-Organize moved {plan.FileName} to {folder}");
                    ruleStore.RecordRun(snapshot, rule.Id, DateTime.Now);
                }
                finally
                {
                    moveGate.Release();
                }

                if (!CanRun(snapshot, generation)) return;
                if (SettingsManager.EnableAutoOrganizeNotifications)
                    SmartToast.Show($"Rule: {rule.Name} Executed", $"Moved '{plan.FileName}' to {new DirectoryInfo(rule.TargetFolderPath).Name}");

                if (plan.AutoCreatePortal)
                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        if (CanRun(snapshot, generation))
                            CheckAndCreatePortalFrame(rule.TargetFolderPath);
                    });
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General,
                    $"Auto-Organize failed to complete {Path.GetFileName(sourcePath)}: {ex.Message}");
            }
        }

        public static void CheckAndCreatePortalFrame(string targetFolder)
        {
            // Prevent duplicate frames: Check if a portal frame already points to this folder
            var existingFrames = Framemanager.GetFrameData();
            foreach (var f in existingFrames)
            {
                try
                {
                    string fType = null, fPath = null;
                    if (f is Newtonsoft.Json.Linq.JObject jObj)
                    {
                        fType = jObj["ItemsType"]?.ToString();
                        fPath = jObj["Path"]?.ToString(); // FIX: Changed from PortalFolderPath to Path
                    }
                    else
                    {
                        fType = f.GetType().GetProperty("ItemsType")?.GetValue(f)?.ToString() ?? f.ItemsType?.ToString();
                        fPath = f.GetType().GetProperty("Path")?.GetValue(f)?.ToString() ?? f.Path?.ToString(); // FIX
                    }

                    if (fType == "Portal" && string.Equals(fPath, targetFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        return; // Frame already exists!
                    }
                }
                catch { }
            }

            // Command Framemanager to generate a new Portal Frame using the exact required schema
            dynamic newFrame = new Newtonsoft.Json.Linq.JObject();
            newFrame.Id = Guid.NewGuid().ToString();
            newFrame.Title = new DirectoryInfo(targetFolder).Name; // FIX: Changed from Name to Title
            newFrame.X = 100.0; // FIX: Changed from Left to X
            newFrame.Y = 100.0; // FIX: Changed from Top to Y
            newFrame.Width = 350.0;
            newFrame.Height = 250.0;
            newFrame.ItemsType = "Portal";
            newFrame.Path = targetFolder; // FIX: Changed from PortalFolderPath to Path
            newFrame.Items = ""; // Portal expects empty string for Items

            // FIX: Initialize ALL frame properties with defaults to match JSON structure exactly
            newFrame.IsLocked = "false";
            newFrame.IsHidden = "false";
            newFrame.CustomColor = null;
            newFrame.CustomLaunchEffect = null;
            newFrame.IsRolled = "false";
            newFrame.UnrolledHeight = 250.0;
            newFrame.TextColor = null;
            newFrame.BoldTitleText = "false";
            newFrame.TitleTextColor = null;
            newFrame.DisableTextShadow = "false";
            newFrame.IconSize = "Medium";
            newFrame.GrayscaleIcons = "false";
            newFrame.IconSpacing = 5;
            newFrame.TitleTextSize = "Medium";
            newFrame.FrameBorderColor = null;
            newFrame.FrameBorderThickness = 2;

            // TABS FEATURE requirements
            newFrame.TabsEnabled = "false";
            newFrame.CurrentTab = 0;
            newFrame.Tabs = new Newtonsoft.Json.Linq.JArray();

            // 1. Add to the central data manager
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                FrameDataManager.FrameData.Add(newFrame);

                // 2. Pass a TargetChecker instance to the creation engine
                Framemanager.CreateFrame(newFrame, new TargetChecker(1000));

                // 3. Save using the correct data manager method
                FrameDataManager.SaveFrameData();
            });

            LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General, $"Auto-Organize spawned a new Portal Frame for {targetFolder}");
        }

        private static async Task<bool> WaitForFileUnlockAsync(string filePath, int timeoutMs, Func<bool> isCurrent)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs && isCurrent() && File.Exists(filePath))
            {
                try
                {
                    using (FileStream fs = File.Open(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        return true; // Lock acquired successfully, file is ready
                    }
                }
                catch (IOException)
                {
                    await Task.Delay(500); // Wait half a second and try again
                }
            }
            return false; // Timed out
        }


        public static void Pause()
        {
            Interlocked.Increment(ref activityGeneration);
            if (_watcher != null) _watcher.EnableRaisingEvents = false;
        }

        public static void Resume()
        {
            if (!SettingsManager.EnableAutoOrganize) return;

            if (_watcher == null)
            {
                Start();
            }
            else
            {
                _watcher.EnableRaisingEvents = true;
            }

            // Silently sweep the desktop to catch any files that landed while we were paused!
            ProcessDesktopNow(true);
        }
    }
}