using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Desktop_Frames;

internal sealed record OrganizerRulesSnapshot(
    string ProfileDirectory, string Revision, IReadOnlyList<OrganizeRule> Rules, string? LoadError);

internal sealed class OrganizerRuleConflictException(string message) : InvalidOperationException(message);

internal sealed class OrganizerRuleStore
{
    private readonly object gate = new();
    private OrganizerRulesSnapshot current = new("", "", [], null);

    internal void Load(string profileDirectory)
    {
        lock (gate)
        {
            string path = Path.Combine(profileDirectory, "auto_organize.json");
            try
            {
                List<OrganizeRule> rules;
                try
                {
                    rules = JsonConvert.DeserializeObject<List<OrganizeRule>>(File.ReadAllText(path)) ?? [];
                }
                catch (FileNotFoundException)
                {
                    rules = [];
                }

                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var rule in rules)
                {
                    if (rule == null || string.IsNullOrWhiteSpace(rule.Id) || !ids.Add(rule.Id))
                        throw new InvalidDataException("Organizer rule IDs must be present and unique.");
                }

                current = new(profileDirectory, NewRevision(), rules.OrderBy(rule => rule.Priority).ToArray(), null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                current = new(profileDirectory, NewRevision(), [], ex.Message);
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.DesktopOrganizer, $"Error loading organizer rules: {ex.Message}");
            }
        }
    }

    internal OrganizerRulesSnapshot Read()
    {
        lock (gate)
            return current with { Rules = current.Rules.Select(rule => rule.Copy()).ToArray() };
    }

    internal OrganizerRulesSnapshot Replace(string profileDirectory, string revision, IEnumerable<OrganizeRule> proposed)
    {
        lock (gate)
        {
            if (!Matches(profileDirectory, revision))
                throw new OrganizerRuleConflictException("The organizer rules or active profile changed. Read the current rules and retry.");
            if (current.LoadError != null)
                throw new InvalidDataException(current.LoadError);

            var rules = proposed.Select(rule => rule.Copy()).ToArray();
            var existing = current.Rules.ToDictionary(rule => rule.Id, StringComparer.OrdinalIgnoreCase);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < rules.Length; index++)
            {
                var rule = rules[index];
                if (string.IsNullOrWhiteSpace(rule.Id) || !ids.Add(rule.Id))
                    throw new ArgumentException("Organizer rule IDs must be present and unique.");

                rule.Priority = index;
                rule.LastRun = existing.TryGetValue(rule.Id, out var previous) ? previous.LastRun : null;
                if (previous == null || !SameDefinition(rule, previous))
                    Normalize(rule);
            }

            Save(profileDirectory, rules);
            current = new(profileDirectory, NewRevision(), rules, null);
            return Read();
        }
    }

    internal bool IsCurrent(OrganizerRulesSnapshot snapshot)
    {
        lock (gate) return Matches(snapshot.ProfileDirectory, snapshot.Revision);
    }

    internal void RecordRun(OrganizerRulesSnapshot snapshot, string id, DateTime time)
    {
        lock (gate)
        {
            if (!Matches(snapshot.ProfileDirectory, snapshot.Revision)) return;
            var rules = current.Rules.Select(rule => rule.Copy()).ToArray();
            var ran = rules.FirstOrDefault(rule => string.Equals(rule.Id, id, StringComparison.OrdinalIgnoreCase));
            if (ran == null) return;
            ran.LastRun = time;
            Save(current.ProfileDirectory, rules);
            current = current with { Rules = rules };
        }
    }

    private bool Matches(string profileDirectory, string revision) =>
        string.Equals(profileDirectory, current.ProfileDirectory, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(revision, current.Revision, StringComparison.Ordinal);

    internal static void Normalize(OrganizeRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.Name))
            throw new ArgumentException("A rule name is required.");
        if (!Enum.IsDefined(rule.ConflictAction))
            throw new ArgumentException("Conflict must be rename, skip, or overwrite.");

        rule.Name = rule.Name.Trim();
        rule.TargetFolderPath = NormalizePath(rule.TargetFolderPath);
        rule.Extensions = rule.Extensions?.Trim() ?? "";
        rule.NameContains = rule.NameContains?.Trim() ?? "";
    }

    internal static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            throw new ArgumentException("The organizer target must be an absolute folder path.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static bool SameDefinition(OrganizeRule rule, OrganizeRule previous) =>
        rule.Name == previous.Name && rule.Extensions == previous.Extensions &&
        rule.NameContains == previous.NameContains && rule.TargetFolderPath == previous.TargetFolderPath &&
        rule.ConflictAction == previous.ConflictAction && rule.AutoCreateFrame == previous.AutoCreateFrame &&
        rule.IsEnabled == previous.IsEnabled;

    private static string NewRevision() => Guid.NewGuid().ToString("N");

    private static void Save(string profileDirectory, IReadOnlyList<OrganizeRule> rules)
    {
        string path = Path.Combine(profileDirectory, "auto_organize.json");
        string temporaryPath = path + "." + NewRevision() + ".tmp";
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(JsonConvert.SerializeObject(rules, Formatting.Indented));
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
                File.Replace(temporaryPath, path, null);
            else
                File.Move(temporaryPath, path);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}
