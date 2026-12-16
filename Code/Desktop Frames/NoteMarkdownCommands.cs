using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Desktop_Frames;

public static partial class NoteFramemanager
{
    internal const string MarkdownProperty = "NoteMarkup";
    internal const string MarkdownMode = "Markdown";
    internal const string PlainNoteMode = "Plain";

    internal static bool IsMarkdown(object frame) =>
        string.Equals(Framemanager.ReadFrameSetting(frame, MarkdownProperty), MarkdownMode, StringComparison.OrdinalIgnoreCase);

    private static ContextMenu BuildPlainEditorMenu(TextBox editor)
    {
        var menu = new ContextMenu();
        foreach (var command in new[] { ApplicationCommands.Cut, ApplicationCommands.Copy, ApplicationCommands.Paste })
            menu.Items.Add(new MenuItem { Command = command, CommandTarget = editor });
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMarkdownToggle(menu, editor));
        AddSpellingSuggestions(menu, editor);
        return menu;
    }

    private static ContextMenu BuildMarkdownEditorMenu(TextBox editor)
    {
        var menu = new FrameContextMenu();
        foreach (var command in new[] { ApplicationCommands.Undo, ApplicationCommands.Redo, ApplicationCommands.Cut,
            ApplicationCommands.Copy, ApplicationCommands.Paste, ApplicationCommands.SelectAll })
            menu.Items.Add(new MenuItem { Command = command, CommandTarget = editor });
        menu.Items.Add(new Separator());
        AddMarkdownMenu(menu, editor);
        AddSpellingSuggestions(menu, editor);
        return menu;
    }

    private static void AddMarkdownMenu(ContextMenu menu, TextBox editor)
    {
        var group = new MenuItem { Header = Strings.Get("NoteMarkdownMenu") };
        menu.Items.Add(group);
        var enabled = CreateMarkdownToggle(menu, editor);
        group.Items.Add(enabled);
        var edit = MenuAction(group, "NoteMarkdownEdit", () => EditMarkdownSource(editor));
        var preview = MenuAction(group, "NoteMarkdownPreview", () =>
        {
            if (noteAppearances.TryGetValue(editor, out var appearance))
                appearance.PreviewMarkdown();
        });
        var format = new MenuItem { Header = Strings.Get("NoteMarkdownFormat") };
        group.Items.Add(format);
        MenuAction(format, "NoteMarkdownBold", () => FormatInline(editor, "**"));
        MenuAction(format, "NoteMarkdownItalic", () => FormatInline(editor, "*"));
        MenuAction(format, "NoteMarkdownCode", () => FormatInlineCode(editor));
        format.Items.Add(new Separator());
        MenuAction(format, "NoteMarkdownHeading", () => PrefixLines(editor, _ => "## "));
        MenuAction(format, "NoteMarkdownBullets", () => PrefixLines(editor, _ => "- "));
        MenuAction(format, "NoteMarkdownNumbers", () => PrefixLines(editor, index => $"{index}. "));
        MenuAction(format, "NoteMarkdownChecklist", () => PrefixLines(editor, _ => "- [ ] "));
        menu.Opened += (_, _) =>
        {
            bool reading = noteAppearances.TryGetValue(editor, out var appearance) && appearance.IsMarkdownReading;
            edit.Visibility = enabled.IsChecked && reading ? Visibility.Visible : Visibility.Collapsed;
            preview.Visibility = enabled.IsChecked && !reading ? Visibility.Visible : Visibility.Collapsed;
            format.Visibility = enabled.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private static MenuItem CreateMarkdownToggle(ContextMenu menu, TextBox editor)
    {
        var toggle = new MenuItem { Header = Strings.Get("NoteMarkdownEnable"), IsCheckable = true };
        toggle.Click += (_, _) => SetMarkdownMode(editor, toggle.IsChecked);
        menu.Opened += (_, _) =>
        {
            var frame = CurrentNote(editor);
            toggle.IsEnabled = frame != null;
            toggle.IsChecked = frame != null && IsMarkdown(frame);
        };
        return toggle;
    }

    private static object? CurrentNote(TextBox editor) =>
        Window.GetWindow(editor)?.Tag?.ToString() is { } id ? FrameDataManager.FindFrameById(id) : null;

    private static void SetMarkdownMode(TextBox editor, bool enabled)
    {
        var frame = CurrentNote(editor);
        if (frame == null || !TryFlushPendingNotes(showError: true)) return;
        var json = frame as JObject;
        var fields = frame as IDictionary<string, object>;
        if (json == null && fields == null) return;
        var rollback = new Stack<Action>();
        try
        {
            FrameDataManager.SetFrameValue(json!, fields!,
                MarkdownProperty, enabled ? MarkdownMode : PlainNoteMode, rollback);
            if (rollback.Count > 0) FrameDataManager.SaveFrameData();
        }
        catch (Exception ex)
        {
            while (rollback.TryPop(out var restore)) restore();
            LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes, $"Setting note Markdown: {ex.Message}");
            MessageBox.Show(Strings.Get("MsgSaveChangesFailed", ex.Message), Strings.DlgSaveError,
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        RefreshNoteVisuals(frame, editor);
    }

    private static MenuItem MenuAction(MenuItem parent, string key, Action action)
    {
        var item = new MenuItem { Header = Strings.Get(key) };
        item.Click += (_, _) => action();
        parent.Items.Add(item);
        return item;
    }

    private static void EditMarkdownSource(TextBox editor)
    {
        if (noteAppearances.TryGetValue(editor, out var appearance)) appearance.Edit();
        if (Window.GetWindow(editor) is NonActivatingWindow window)
            window.BeginKeyboardInteractiveEdit(editor, selectText: false);
        else
            editor.Focus();
    }

    private static void FormatInline(TextBox editor, string delimiter, bool pad = false)
    {
        int start = editor.SelectionStart;
        string selected = editor.SelectedText;
        if (delimiter[0] == '*' && selected.Trim().Length != 0)
        {
            int leading = selected.Length - selected.TrimStart().Length;
            start += leading;
            selected = selected.Trim();
        }
        EditMarkdownSource(editor);
        string edge = pad ? delimiter + " " : delimiter;
        string closing = pad ? " " + delimiter : delimiter;
        editor.Select(start, selected.Length);
        editor.SelectedText = edge + selected + closing;
        editor.Select(start + edge.Length, selected.Length);
    }

    private static void FormatInlineCode(TextBox editor)
    {
        string selected = editor.SelectedText;
        int backticks = Regex.Matches(selected, "`+").Select(match => match.Length).DefaultIfEmpty(0).Max();
        bool pad = selected.StartsWith('`') || selected.EndsWith('`') ||
            (selected.StartsWith(' ') && selected.EndsWith(' ') && selected.Trim().Length > 0);
        FormatInline(editor, new string('`', backticks + 1), pad);
    }

    private static void PrefixLines(TextBox editor, Func<int, string> prefix)
    {
        string source = editor.Text;
        int start = editor.SelectionStart;
        int end = start + editor.SelectionLength;
        while (start > 0 && source[start - 1] is not ('\r' or '\n')) start--;
        if (end == start || source[end - 1] is not ('\r' or '\n'))
            while (end < source.Length && source[end] is not ('\r' or '\n')) end++;
        string selected = source[start..end];
        int index = 1;
        string formatted = selected.Length == 0 ? prefix(index) :
            Regex.Replace(selected, @"(?m)^(?!\z)", _ => prefix(index++));
        EditMarkdownSource(editor);
        editor.Select(start, selected.Length);
        editor.SelectedText = formatted;
        editor.Select(start + formatted.Length, 0);
    }

    private static void AddSpellingSuggestions(ContextMenu menu, TextBox editor)
    {
        var spell = new MenuItem { Header = Strings.Get("NoteMarkdownSpelling"), Visibility = Visibility.Collapsed };
        menu.Items.Insert(0, spell);
        menu.Opened += (_, _) =>
        {
            spell.Items.Clear();
            spell.Visibility = Visibility.Collapsed;
            if (!editor.SpellCheck.IsEnabled || editor.Text.Length == 0) return;
            int hit = Mouse.DirectlyOver != null ? editor.GetCharacterIndexFromPoint(Mouse.GetPosition(editor), false) : -1;
            int index = Math.Clamp(hit >= 0 ? hit : editor.CaretIndex, 0, editor.Text.Length - 1);
            if (editor.GetSpellingError(index) is not { } error) return;
            foreach (string suggestion in error.Suggestions.Take(6))
            {
                var correction = new MenuItem { Header = suggestion };
                correction.Click += (_, _) =>
                {
                    EditMarkdownSource(editor);
                    editor.GetSpellingError(index)?.Correct(suggestion);
                };
                spell.Items.Add(correction);
            }
            if (spell.Items.Count > 0) spell.Visibility = Visibility.Visible;
        };
    }
}
