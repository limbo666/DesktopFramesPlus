using Desktop_Frames.Layouts;
using Desktop_Frames.Localization;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Rect = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace Desktop_Frames;

internal sealed class NoteAlarmWindow : Window
{
    private static NoteAlarmWindow? current;
    private const double SetupWidth = 390;
    private const double ActionsWidth = 335;
    private const double MaxPanelHeight = 520;
    private static readonly NoteAlarmSound?[] soundChoices =
    {
        NoteAlarmSound.Beep, null, NoteAlarmSound.Bell, NoteAlarmSound.PhoneChime,
        NoteAlarmSound.Echo, NoteAlarmSound.Notification, NoteAlarmSound.Piano
    };
    private readonly string id;
    private readonly NonActivatingWindow? anchor;
    private readonly Border card = new() { BorderThickness = new Thickness(1) };
    private readonly Border header = new() { Padding = new Thickness(12, 4, 8, 4) };
    private readonly StackPanel form = new() { Margin = new Thickness(12, 8, 12, 0) };
    private readonly StackPanel editor = new();
    private readonly StackPanel editorFooter = new();
    private readonly WrapPanel footer = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly StackPanel actions = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock message = new()
    {
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0), Visibility = Visibility.Collapsed
    };
    private readonly TextBlock editorHint = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
    private readonly ComboBox mode = new() { Width = 145 };
    private readonly DatePicker date = new() { Width = 145 };
    private readonly NumericTextBox hours = new() { Maximum = 23, MinimumDigits = 2, Width = 58 };
    private readonly NumericTextBox clockMinutes = new() { Maximum = 59, MinimumDigits = 2, Width = 58 };
    private readonly NumericTextBox minutes = new() { Maximum = 525600, Minimum = 1, Width = 80 };
    private readonly NumericTextBox relativeMinutes = new() { Maximum = 525600, Minimum = 1, Value = 5, Width = 60 };
    private readonly ComboBox sound = new() { Width = 145 };
    private readonly CheckBox extendedReminder = new() { Margin = new Thickness(0, 7, 0, 1) };
    private readonly StackPanel dateField = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly WrapPanel timeField = new();
    private readonly StackPanel durationField = new();
    private readonly UniformGrid repeatField = new() { Columns = 7, Margin = new Thickness(0, 6, 0, 2) };
    private readonly WrapPanel repeatPresets = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly StackPanel relativeField = new() { Margin = new Thickness(0, 7, 0, 0) };
    private readonly TextBlock durationLabel = new();
    private readonly TextBlock relativeResult = new()
    {
        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 5, 0, 0),
        Visibility = Visibility.Collapsed
    };
    private readonly Button setRelative;
    private readonly CheckBox[] weekdays = new CheckBox[7];
    private readonly TextBlock preview = new()
    {
        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 7, 6, 8)
    };
    private readonly Button back;
    private readonly Button moveOccurrence;
    private readonly Button save;
    private readonly DispatcherTimer actionTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private NoteAlarm? displayedAlarm;
    private NoteAlarmBellState displayedBellState;
    private bool displayedSnooze;
    private bool rescheduling;
    private bool ready;
    private bool positioned;
    private DateTimeOffset? relativeTarget;

    internal static NonActivatingWindow? VisibleNote(string id) =>
        Application.Current?.Windows.OfType<NonActivatingWindow>()
            .FirstOrDefault(w => w.IsVisible && Equals(w.Tag?.ToString(), id));

    internal static void Open(string id, NonActivatingWindow? anchor = null, bool activate = true)
    {
        if (NoteAlarms.FindNote(id) == null) return;
        if (current?.id == id)
        {
            if (activate) current.Activate();
            return;
        }
        if (!activate && current != null) return;
        CloseCurrent();
        current = new NoteAlarmWindow(id, anchor?.IsVisible == true ? anchor : VisibleNote(id))
        {
            ShowActivated = activate
        };
        current.Show();
    }

    internal static void CloseCurrent() => current?.Close();

    internal static void RefreshTheme(string? id, Color color)
    {
        if (current?.id == id) current?.ApplyTheme(color);
    }

    private NoteAlarmWindow(string id, NonActivatingWindow? anchor)
    {
        this.id = id;
        this.anchor = anchor;
        var frame = NoteAlarms.FindNote(id);
        Title = Strings.Get("AlarmWindowTitle", NoteAlarms.FrameSetting(frame, "Title"));
        Width = SetupWidth;
        MaxHeight = MaxPanelHeight;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12;
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/Desktop Frames;component/NoteAlarmInputStyles.xaml", UriKind.Relative)
        });
        ShowInTaskbar = false;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        if (anchor != null) Owner = anchor;

        var root = new DockPanel();
        var top = new DockPanel();
        var close = new Button { Content = "×", Width = 22, Height = 22, Padding = new Thickness(0) };
        close.SetResourceReference(StyleProperty, "AlarmButton");
        AutomationProperties.SetName(close, Strings.DlgClose);
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        top.Children.Add(new TextBlock
        {
            Text = Title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        });
        header.Child = top;
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var bottom = new StackPanel { Margin = new Thickness(12, 0, 12, 8) };
        bottom.Children.Add(editorFooter);
        bottom.Children.Add(message);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        card.Child = root;
        Content = card;

        form.Children.Add(status);
        form.Children.Add(actions);
        form.Children.Add(editor);
        var alarmType = AddGroup(editor, "AlarmType");
        mode.SetResourceReference(StyleProperty, "AlarmComboBox");
        AddField(alarmType, "AlarmType", mode, showLabel: false);
        foreach (var key in new[] { "AlarmOnce", "AlarmRepeat", "AlarmCountdown" })
            mode.Items.Add(Strings.Get(key));
        var schedule = AddGroup(editor, "AlarmMode");
        var scheduleRow = CreateControlColumns();
        schedule.Children.Add(scheduleRow);
        schedule.Children.Add(repeatField);
        schedule.Children.Add(relativeField);
        AddToColumn(scheduleRow, dateField, 0);
        AddToColumn(scheduleRow, repeatPresets, 0);
        AddToColumn(scheduleRow, durationLabel, 0);
        AddToColumn(scheduleRow, timeField, 1);
        AddToColumn(scheduleRow, durationField, 1);
        AddField(dateField, "AlarmDate", date);
        date.Language = System.Windows.Markup.XmlLanguage.GetLanguage(Strings.DisplayCulture.IetfLanguageTag);
        AddField(timeField, "AlarmHour", hours);
        AddField(timeField, "AlarmMinute", clockMinutes);
        FormatRowLabel(durationLabel, "AlarmDuration");
        AddField(durationField, "AlarmDuration", minutes, showLabel: false);

        var relativeColumns = CreateControlColumns();
        var relativeLabel = new TextBlock { TextAlignment = TextAlignment.Center };
        FormatRowLabel(relativeLabel, "AlarmFromNow");
        AddToColumn(relativeColumns, relativeLabel, 0);
        var relativeRow = new WrapPanel();
        AddToColumn(relativeColumns, relativeRow, 1);
        AddField(relativeRow, "AlarmFromNow", relativeMinutes, showLabel: false);
        setRelative = AddButton(relativeRow, "AlarmUseCalculated", ApplyRelativeTime);
        UseInlineButton(setRelative);
        setRelative.ToolTip = Strings.Get("AlarmCalculatedTip");
        relativeField.Children.Add(relativeColumns);
        relativeField.Children.Add(relativeResult);

        UseInlineButton(AddButton(repeatPresets, "AlarmEveryDay", () => SetDays(127)));
        UseInlineButton(AddButton(repeatPresets, "AlarmWeekdays", () => SetDays(62)));
        repeatField.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged)
                repeatField.Columns = e.NewSize.Width >= 315 ? 7 : 4;
        };
        var format = Strings.DisplayCulture.DateTimeFormat;
        for (int i = 0; i < 7; i++)
        {
            var day = (DayOfWeek)(((int)format.FirstDayOfWeek + i) % 7);
            var box = new CheckBox { Content = format.GetAbbreviatedDayName(day), Margin = new Thickness(0, 0, 2, 0) };
            AutomationProperties.SetName(box, format.GetDayName(day));
            box.Checked += (_, _) => UpdatePreview();
            box.Unchecked += (_, _) => UpdatePreview();
            weekdays[(int)day] = box;
            repeatField.Children.Add(box);
        }
        var notification = AddGroup(editor, "AlarmSound");
        sound.SetResourceReference(StyleProperty, "AlarmComboBox");
        var soundRow = CreateControlColumns();
        notification.Children.Add(soundRow);
        extendedReminder.Content = Strings.Get("AlarmExtendedReminder");
        extendedReminder.ToolTip = Strings.Get("AlarmExtendedReminderHint");
        notification.Children.Add(extendedReminder);
        AddField(soundRow, "AlarmSound", sound, showLabel: false);
        foreach (var choice in soundChoices)
            sound.Items.Add(Strings.Get(choice switch
            {
                null => "AlarmSilent",
                NoteAlarmSound.Beep => "AlarmBeep",
                _ => $"AlarmSound{choice}"
            }));
        var previewSound = AddButton(soundRow, "AlarmPreviewSound", () =>
        {
            if (SelectedSound is { } choice) NoteAlarmAudio.PlaySample(choice, preview: true);
        });
        Grid.SetColumn(previewSound, 1);
        previewSound.HorizontalAlignment = HorizontalAlignment.Left;
        UseInlineButton(previewSound);
        sound.SelectionChanged += (_, _) =>
        {
            NoteAlarmAudio.StopPreview();
            previewSound.IsEnabled = SelectedSound != null;
        };
        editorFooter.Children.Add(preview);
        editorFooter.Children.Add(footer);
        editorHint.Margin = new Thickness(0, 8, 0, 0);
        editorFooter.Children.Add(editorHint);
        save = AddButton(footer, "AlarmSaveSchedule", Save);
        save.SetResourceReference(StyleProperty, "AlarmPrimaryButton");
        save.MinWidth = 100;
        moveOccurrence = AddButton(footer, "AlarmMoveOne", BeginMoveOccurrence);
        back = AddButton(footer, "AlarmBack", () =>
        {
            rescheduling = false;
            LoadFields();
        });
        AddButton(footer, "AlarmClose", Close).MinWidth = 100;

        mode.SelectionChanged += (_, _) => ScheduleFieldsChanged();
        date.SelectedDateChanged += (_, _) => ScheduleFieldsChanged();
        hours.StepOverride = direction => StepClock(direction * 60);
        clockMinutes.StepOverride = StepClock;
        hours.InputChanged += (_, _) => ScheduleFieldsChanged();
        clockMinutes.InputChanged += (_, _) => ScheduleFieldsChanged();
        minutes.InputChanged += (_, _) => UpdatePreview();
        relativeMinutes.InputChanged += (_, _) =>
        {
            relativeResult.Visibility = Visibility.Collapsed;
            setRelative.IsEnabled = relativeMinutes.TryGetInput(out _);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (mode.IsDropDownOpen) mode.IsDropDownOpen = false;
            else if (sound.IsDropDownOpen) sound.IsDropDownOpen = false;
            else if (date.IsDropDownOpen) date.IsDropDownOpen = false;
            else Close();
        };
        NoteAlarms.Changed += AlarmChanged;
        actionTimer.Tick += (_, _) => RefreshActions();
        if (anchor != null)
        {
            anchor.LocationChanged += AnchorMoved;
            anchor.SizeChanged += AnchorResized;
        }
        Closed += (_, _) =>
        {
            NoteAlarms.Changed -= AlarmChanged;
            actionTimer.Stop();
            NoteAlarmAudio.StopPreview();
            if (anchor != null)
            {
                anchor.LocationChanged -= AnchorMoved;
                anchor.SizeChanged -= AnchorResized;
            }
            if (current == this)
                current = null;
        };
        SourceInitialized += (_, _) => Place();
        ContentRendered += (_, _) => { positioned = true; Place(); };
        SizeChanged += (_, _) => { if (positioned) Place(); };

        ApplyTheme(Utility.GetFrameThemeColor(NoteAlarms.FrameSetting(frame, "CustomColor")));
        if (NoteAlarms.Get(id) is { } alarm && alarm.GetBellState(DateTimeOffset.UtcNow) != NoteAlarmBellState.Off)
        {
            editor.Visibility = Visibility.Collapsed;
            editorFooter.Visibility = Visibility.Collapsed;
            Width = ActionsWidth;
            RefreshActions();
            actionTimer.Start();
        }
        else
            OpenEditor();
    }

    private void ApplyTheme(Color color)
    {
        color = color.A == 0 ? Colors.DimGray : Color.FromRgb(color.R, color.G, color.B);
        bool dark = Utility.IsDarkThemeColor(color);
        var ink = dark ? Brushes.White : Brushes.Black;
        card.Background = new SolidColorBrush(color);
        card.BorderBrush = new SolidColorBrush(Color.FromArgb(110, ink.Color.R, ink.Color.G, ink.Color.B));
        header.Background = new SolidColorBrush(Color.FromArgb(27, ink.Color.R, ink.Color.G, ink.Color.B));
        Foreground = ink;
        Resources["AlarmGroupOutline"] = card.BorderBrush;
        var inputColor = Mix(Colors.WhiteSmoke, color, .28);
        var inputInk = Utility.IsDarkThemeColor(inputColor) ? Brushes.White : Brushes.Black;
        var inputSurface = new SolidColorBrush(inputColor);
        var inputBorder = new SolidColorBrush(Mix(inputColor, inputInk.Color, .35));
        Resources["AlarmInputSurface"] = inputSurface;
        Resources["AlarmInputInk"] = inputInk;
        Resources["AlarmInputOutline"] = inputBorder;
        Resources["AlarmInputHover"] = new SolidColorBrush(Mix(inputColor, color, .18));
        Resources["AlarmInputSelection"] = new SolidColorBrush(Mix(inputColor, color, .28));
        foreach (var spinner in new[] { hours, clockMinutes, minutes, relativeMinutes })
            spinner.SetInputPalette(inputSurface, inputInk, inputBorder);
        date.Background = inputSurface;
        date.Foreground = inputInk;
        date.BorderBrush = inputBorder;
        date.ApplyTemplate();
        if (date.Template?.FindName("PART_TextBox", date) is DatePickerTextBox dateText)
        {
            dateText.Background = inputSurface;
            dateText.Foreground = inputInk;
            dateText.BorderBrush = inputBorder;
        }
        double radius = SettingsManager.FramesWithNoRoundCorners ? 0 : 6;
        card.CornerRadius = new CornerRadius(radius);
        header.CornerRadius = new CornerRadius(radius, radius, 0, 0);
    }

    private static Color Mix(Color first, Color second, double amount) => Color.FromRgb(
        (byte)Math.Round(first.R + (second.R - first.R) * amount),
        (byte)Math.Round(first.G + (second.G - first.G) * amount),
        (byte)Math.Round(first.B + (second.B - first.B) * amount));

    private static StackPanel AddGroup(Panel parent, string key)
    {
        var content = new StackPanel();
        var group = new GroupBox
        {
            Header = new TextBlock { Text = Strings.Get(key), FontSize = 14, FontWeight = FontWeights.SemiBold },
            Content = content, Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8)
        };
        group.SetResourceReference(BorderBrushProperty, "AlarmGroupOutline");
        parent.Children.Add(group);
        return content;
    }

    private static void AddField(Panel row, string key, Control control, bool showLabel = true)
    {
        string label = Strings.Get(key);
        var field = new StackPanel { Margin = new Thickness(0, 1, 8, 3), VerticalAlignment = VerticalAlignment.Bottom };
        if (showLabel)
            field.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, MaxWidth = control.Width,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 2) });
        control.Height = 24;
        control.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(control, label);
        if (control is NumericTextBox numeric) numeric.SetInputLabel(label);
        field.Children.Add(control);
        row.Children.Add(field);
    }

    private static Grid CreateControlColumns()
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(45, GridUnitType.Star) });
        return row;
    }

    private static void AddToColumn(Grid row, UIElement element, int index)
    {
        Grid.SetColumn(element, index);
        row.Children.Add(element);
    }

    private static void FormatRowLabel(TextBlock label, string key)
    {
        label.Text = Strings.Get(key);
        label.TextWrapping = TextWrapping.Wrap;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(0, 0, 8, 0);
    }

    private static Button AddButton(Panel panel, string key, Action action, params object[] args)
    {
        var button = new Button
        {
            Content = Strings.Get(key, args), Height = 34, MinWidth = 80,
            Margin = new Thickness(0, 4, 6, 0), Padding = new Thickness(10, 0, 10, 0),
            Cursor = Cursors.Hand
        };
        button.SetResourceReference(StyleProperty, "AlarmButton");
        button.Click += (_, _) => action();
        panel.Children.Add(button);
        return button;
    }

    private static void UseInlineButton(Button button)
    {
        button.Height = 24;
        button.MinWidth = 0;
        button.Margin = new Thickness(0, 1, 6, 3);
        button.VerticalAlignment = VerticalAlignment.Bottom;
    }

    private void SetDays(int days)
    {
        for (int i = 0; i < weekdays.Length; i++)
            weekdays[i].IsChecked = (days & (1 << i)) != 0;
    }

    private void LoadFields()
    {
        ready = false;
        var alarm = NoteAlarms.Get(id);
        var existingTime = alarm?.DueUtc ?? alarm?.SnoozeUtc;
        var local = existingTime?.LocalDateTime ?? DateTime.Now.AddHours(1);
        mode.SelectedIndex = (int)(alarm?.Mode ?? NoteAlarmMode.Once);
        date.SelectedDate = local.Date;
        var clock = alarm?.Mode == NoteAlarmMode.Repeat ? alarm.Time : local.TimeOfDay;
        hours.Value = clock.Hours;
        clockMinutes.Value = clock.Minutes;
        minutes.Value = alarm?.Minutes ?? 15;
        relativeTarget = alarm?.Mode == NoteAlarmMode.Once ? existingTime : null;
        relativeResult.Visibility = Visibility.Collapsed;
        sound.SelectedIndex = Array.IndexOf(soundChoices, alarm?.Silent == true ? null : alarm?.Sound ?? NoteAlarm.DefaultSound);
        extendedReminder.IsChecked = alarm?.ExtendedReminder == true;
        SetDays(alarm?.Days ?? 127);
        ready = true;
        UpdatePreview();
    }

    private void OpenEditor()
    {
        actionTimer.Stop();
        actions.Visibility = Visibility.Collapsed;
        status.Visibility = Visibility.Collapsed;
        editor.Visibility = Visibility.Visible;
        editorFooter.Visibility = Visibility.Visible;
        Width = SetupWidth;
        rescheduling = false;
        LoadFields();
    }

    private NoteAlarmSound? SelectedSound =>
        sound.SelectedIndex >= 0 ? soundChoices[sound.SelectedIndex] : null;

    private void BeginMoveOccurrence()
    {
        rescheduling = true;
        var now = DateTimeOffset.UtcNow;
        var state = NoteAlarms.Get(id);
        var next = state?.AlertUtc == null ? state?.Next(now, TimeZoneInfo.Local) : null;
        DateTime local = next is { } occurrence && occurrence > now ? occurrence.LocalDateTime : DateTime.Now.AddHours(1);
        SetClockFields(local);
    }

    private void ScheduleFieldsChanged()
    {
        if (!ready) return;
        relativeTarget = null;
        relativeResult.Visibility = Visibility.Collapsed;
        UpdatePreview();
    }

    private void StepClock(int minutesDelta)
    {
        const int minutesPerDay = 24 * 60;
        int total = hours.Value * 60 + clockMinutes.Value + minutesDelta;
        int dayDelta = total < 0 ? -1 : total >= minutesPerDay ? 1 : 0;
        int clock = total - dayDelta * minutesPerDay;
        var selectedDay = date.SelectedDate;
        if (dayDelta != 0 && dateField.Visibility == Visibility.Visible && selectedDay is { } day)
        {
            if ((dayDelta < 0 && day.Date == DateTime.MinValue.Date) ||
                (dayDelta > 0 && day.Date == DateTime.MaxValue.Date))
                return;
            selectedDay = day.Date.AddDays(dayDelta);
        }

        ready = false;
        date.SelectedDate = selectedDay;
        hours.Value = clock / 60;
        clockMinutes.Value = clock % 60;
        ready = true;
        ScheduleFieldsChanged();
    }

    private void SetClockFields(DateTime local, DateTimeOffset? target = null)
    {
        ready = false;
        date.SelectedDate = local.Date;
        hours.Value = local.Hour;
        clockMinutes.Value = local.Minute;
        relativeTarget = target;
        relativeResult.Visibility = Visibility.Collapsed;
        ready = true;
        UpdatePreview();
    }

    internal static DateTimeOffset CalculateRelativeTime(DateTimeOffset now, int offset, TimeZoneInfo zone)
    {
        var target = now.AddMinutes(offset);
        var ticks = target.UtcTicks;
        var remainder = ticks % TimeSpan.TicksPerMinute;
        if (remainder != 0) ticks += TimeSpan.TicksPerMinute - remainder;
        return TimeZoneInfo.ConvertTime(new DateTimeOffset(ticks, TimeSpan.Zero), zone);
    }

    private void ApplyRelativeTime()
    {
        if (!relativeMinutes.TryGetInput(out int offset)) return;
        var target = CalculateRelativeTime(DateTimeOffset.UtcNow, offset, TimeZoneInfo.Local);
        SetClockFields(target.DateTime, target.ToUniversalTime());
        relativeResult.Text = Strings.Get("AlarmCalculatedTime", target.ToString(
            dateField.Visibility == Visibility.Visible ? "g" : "t", Strings.DisplayCulture));
        relativeResult.Visibility = Visibility.Visible;
    }

    private void UpdatePreview()
    {
        if (!ready) return;
        var selection = rescheduling ? NoteAlarmMode.Once : (NoteAlarmMode)mode.SelectedIndex;
        mode.IsEnabled = !rescheduling;
        dateField.Visibility = selection == NoteAlarmMode.Once ? Visibility.Visible : Visibility.Collapsed;
        timeField.Visibility = selection == NoteAlarmMode.Countdown ? Visibility.Collapsed : Visibility.Visible;
        relativeField.Visibility = timeField.Visibility;
        durationField.Visibility = selection == NoteAlarmMode.Countdown ? Visibility.Visible : Visibility.Collapsed;
        durationLabel.Visibility = durationField.Visibility;
        repeatField.Visibility = selection == NoteAlarmMode.Repeat ? Visibility.Visible : Visibility.Collapsed;
        repeatPresets.Visibility = repeatField.Visibility;
        back.Visibility = rescheduling ? Visibility.Visible : Visibility.Collapsed;
        var state = NoteAlarms.Get(id);
        moveOccurrence.Visibility = !rescheduling && state?.Enabled == true && state.Mode == NoteAlarmMode.Repeat
            ? Visibility.Visible : Visibility.Collapsed;
        moveOccurrence.Content = Strings.Get(state?.AlertUtc != null ? "AlarmMoveActive" : "AlarmMoveOne");
        editorHint.Text = Strings.Get(rescheduling ? "AlarmMoveOneHint"
            : selection == NoteAlarmMode.Repeat && state?.Enabled == true ? "AlarmChangeRepeatHint" : "AlarmProfileOnly");
        if (selection != NoteAlarmMode.Countdown)
            editorHint.Text += Environment.NewLine + Strings.Get("AlarmManualTimeHint");
        save.Content = Strings.Get(selection == NoteAlarmMode.Countdown
            ? NoteAlarms.Get(id)?.Enabled == true ? "AlarmRestart" : "AlarmStart"
            : "AlarmSaveSchedule");
        var draft = Draft(out string error);
        preview.Text = draft != null ? NoteAlarms.Describe(draft, DateTimeOffset.UtcNow) : error;
        save.IsEnabled = draft != null;
        ShowMessage("");
        setRelative.IsEnabled = relativeMinutes.TryGetInput(out _);
    }

    private NoteAlarm? Draft(out string error)
    {
        var now = DateTimeOffset.UtcNow;
        var selection = (NoteAlarmMode)mode.SelectedIndex;
        var alarm = new NoteAlarm
        {
            Mode = selection, Enabled = true, Silent = SelectedSound == null,
            Sound = SelectedSound ?? NoteAlarm.DefaultSound, ExtendedReminder = extendedReminder.IsChecked == true
        };
        error = "";
        if (!rescheduling && selection == NoteAlarmMode.Countdown)
        {
            if (minutes.TryGetInput(out int duration))
                return alarm with { Minutes = duration, DueUtc = now.AddMinutes(duration) };
            error = Strings.Get("AlarmInvalidDuration");
            return null;
        }
        if (!hours.TryGetInput(out int selectedHour) || !clockMinutes.TryGetInput(out int selectedMinute))
        {
            error = Strings.Get("AlarmEmptyClock");
            return null;
        }
        var hour = new TimeSpan(selectedHour, selectedMinute, 0);
        if (!rescheduling && selection == NoteAlarmMode.Repeat)
        {
            int days = 0;
            for (int i = 0; i < weekdays.Length; i++)
                if (weekdays[i].IsChecked == true) days |= 1 << i;
            if (days != 0)
                return alarm with { Days = days, Time = hour, RepeatSinceUtc = now };
            error = Strings.Get("AlarmInvalidDays");
            return null;
        }
        if (date.SelectedDate is { } day && day.Year is > 1 and < 9999)
        {
            var due = relativeTarget ?? NoteAlarm.AsUtc(day.Date + hour, TimeZoneInfo.Local);
            if (due > now)
            {
                var existing = NoteAlarms.Get(id);
                if (rescheduling && existing?.Mode == NoteAlarmMode.Repeat)
                {
                    var skip = existing.SkipRepeatDay;
                    if (existing.AlertUtc == null && existing.SnoozeUtc == null && existing.OverrideUtc == null)
                    {
                        var zone = TimeZoneInfo.Local;
                        if (existing.NextRepeat(now, zone) is { } next)
                            skip = TimeZoneInfo.ConvertTime(next, zone).Date;
                    }
                    return existing with
                    {
                        Enabled = true, Silent = alarm.Silent, Sound = alarm.Sound,
                        ExtendedReminder = alarm.ExtendedReminder, OverrideUtc = due, SkipRepeatDay = skip,
                        AlertUtc = null, AcknowledgedUtc = null, SnoozeUtc = null
                    };
                }
                return (rescheduling && existing != null ? existing : alarm) with
                {
                    Enabled = true, Silent = alarm.Silent, Sound = alarm.Sound, DueUtc = due, ConfiguredDueUtc = due,
                    ExtendedReminder = alarm.ExtendedReminder,
                    AlertUtc = null, AcknowledgedUtc = null, SnoozeUtc = null
                };
            }
        }
        error = Strings.Get("AlarmInvalidDate");
        return null;
    }

    private void Save()
    {
        var draft = Draft(out string error);
        if (draft == null)
            ShowMessage(error);
        else if (Store(draft, settingSchedule: true))
            Close();
    }

    private bool Store(NoteAlarm state, bool settingSchedule = false)
    {
        if (settingSchedule ? NoteAlarms.SetSchedule(id, state) : NoteAlarms.Set(id, state)) return true;
        ShowMessage(Strings.Get("AlarmSaveFailed"));
        return false;
    }

    private void ShowMessage(string text)
    {
        message.Text = text;
        message.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AlarmChanged(string changed)
    {
        if (id != changed) return;
        if (editor.Visibility != Visibility.Visible)
            RefreshActions();
    }

    private void RefreshActions()
    {
        var state = NoteAlarms.Get(id);
        var now = DateTimeOffset.UtcNow;
        var zone = TimeZoneInfo.Local;
        bool canSnooze = state?.CanSnooze(now, zone) == true;
        var bellState = state?.GetBellState(now) ?? NoteAlarmBellState.Off;
        if (ReferenceEquals(state, displayedAlarm) && canSnooze == displayedSnooze && bellState == displayedBellState) return;
        displayedAlarm = state;
        displayedSnooze = canSnooze;
        displayedBellState = bellState;
        actions.Children.Clear();
        if (state == null)
        {
            status.Text = Strings.Get("AlarmOff");
            return;
        }
        status.Text = NoteAlarms.Describe(state, now, includeAcknowledged: true);
        if (canSnooze)
        {
            var snoozeRow = new UniformGrid { Columns = 3 };
            AddGroup(actions, "AlarmSnoozeGroup").Children.Add(snoozeRow);
            foreach (int duration in new[] { 5, 10, 30 })
            {
                var button = AddButton(snoozeRow, "AlarmSnoozeDuration", () =>
                {
                    var snoozed = state.Snooze(DateTimeOffset.UtcNow, TimeZoneInfo.Local, duration);
                    if (!ReferenceEquals(snoozed, state) && Store(snoozed)) Close();
                }, duration);
                button.MinWidth = 0;
                button.Margin = new Thickness(3, 0, 3, 0);
                button.Padding = new Thickness(4, 0, 4, 0);
                AutomationProperties.SetName(button, Strings.Get("AlarmSnooze", duration));
            }
        }
        if (state.AlertUtc == null && !state.Enabled) return;
        var commands = new WrapPanel();
        AddGroup(actions, "AlarmActionsGroup").Children.Add(commands);
        if (state.AlertUtc != null)
        {
            var dismiss = AddButton(commands, "AlarmDismiss", () =>
            {
                if (Store(state.Dismiss(DateTimeOffset.UtcNow))) Close();
            });
            dismiss.SetResourceReference(StyleProperty, "AlarmPrimaryButton");
            if (state.Mode == NoteAlarmMode.Repeat)
                dismiss.ToolTip = Strings.Get("AlarmDismissRepeatHint");
        }
        if (state.Enabled)
        {
            AddButton(commands, "AlarmReschedule", OpenEditor);
            var turnOff = AddButton(commands, "AlarmTurnOff", () =>
            {
                if (Store(state.Disable()))
                    Close();
            });
            turnOff.SetResourceReference(StyleProperty, "AlarmOffButton");
            turnOff.ToolTip = Strings.Get("AlarmTurnOffHint");
        }
    }

    private void AnchorMoved(object? sender, EventArgs e) => Place();
    private void AnchorResized(object? sender, SizeChangedEventArgs e) => Place();

    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var ownerHandle = anchor == null ? IntPtr.Zero : new WindowInteropHelper(anchor).Handle;
        var screen = ownerHandle == IntPtr.Zero ? Screen.FromPoint(System.Windows.Forms.Cursor.Position) : Screen.FromHandle(ownerHandle);
        Rect work = screen.WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(anchor ?? (Visual)this);
        Width = Math.Min(editor.Visibility == Visibility.Visible ? SetupWidth : ActionsWidth, work.Width / dpi.DpiScaleX);
        MaxHeight = Math.Min(MaxPanelHeight, work.Height / dpi.DpiScaleY);
        if (!LayoutDisplays.GetWindowRect(hwnd, out var panel)) return;
        int width = Math.Clamp(panel.Right - panel.Left, 1, work.Width);
        int height = Math.Clamp(panel.Bottom - panel.Top, 1, work.Height);
        if (!LayoutDisplays.GetWindowRect(ownerHandle, out var note))
            note = new LayoutDisplays.NativeRect { Left = work.Left + work.Width / 2, Right = work.Left + work.Width / 2,
                Top = work.Top + work.Height / 2 - height / 2, Bottom = work.Top + work.Height / 2 - height / 2 };
        const int gap = 4;
        int x = Math.Clamp(note.Left, work.Left, work.Right - width);
        int y = Math.Clamp(note.Top, work.Top, work.Bottom - height);
        var candidates = new[]
        {
            new Rect(x, note.Bottom + gap, width, height),
            new Rect(note.Right + gap, y, width, height),
            new Rect(note.Left - width - gap, y, width, height),
            new Rect(x, note.Top - height - gap, width, height)
        };
        var occupied = Application.Current.Windows.OfType<NonActivatingWindow>()
            .Where(window => window != anchor && window.IsVisible)
            .Select(window => LayoutDisplays.GetWindowRect(new WindowInteropHelper(window).Handle, out var bounds)
                ? Rect.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom) : Rect.Empty)
            .Where(bounds => !bounds.IsEmpty).ToArray();
        var fitting = candidates.Where(candidate => work.Contains(candidate)).ToArray();
        var target = fitting.FirstOrDefault(candidate => !occupied.Any(candidate.IntersectsWith));
        if (target.IsEmpty)
        {
            var available = fitting.Length > 0 ? fitting : candidates.Select(candidate =>
                new Rect(Math.Clamp(candidate.X, work.Left, work.Right - width),
                    Math.Clamp(candidate.Y, work.Top, work.Bottom - height), width, height)).ToArray();
            var anchorBounds = Rect.FromLTRB(note.Left, note.Top, note.Right, note.Bottom);
            target = available.OrderBy(candidate => Overlap(candidate, anchorBounds))
                .ThenBy(candidate => occupied.Sum(bounds => Overlap(candidate, bounds))).First();
        }
        Topmost = anchor?.Topmost == true || occupied.Any(target.IntersectsWith);
        // Preserve the current size, stacking order and keyboard focus.
        if (panel.Left != target.X || panel.Top != target.Y)
            LayoutDisplays.SetWindowPos(hwnd, IntPtr.Zero, target.X, target.Y, 0, 0, 0x0015);
    }

    private static long Overlap(Rect first, Rect second)
    {
        var shared = Rect.Intersect(first, second);
        return (long)shared.Width * shared.Height;
    }
}

internal sealed class NoteAlarmBell : Button
{
    private readonly NonActivatingWindow window;
    private readonly string id;
    private readonly TextBlock heart;
    private readonly System.Windows.Shapes.Path glyph;
    private readonly ToolTip hint = new();
    private DispatcherTimer? phaseTimer;
    private NoteAlarmBellState animatedState;
    private bool animatingBell;
    private bool followsHeart;
    private DateTimeOffset? lastAlert;
    private DateTimeOffset? lastOutlinePulse;
    private NoteAlarmOutline? outline;
    private NoteAlarmOutline? missedOutline;

    internal NoteAlarmBell(NonActivatingWindow window, string id, TextBlock heart)
    {
        this.window = window;
        this.id = id;
        this.heart = heart;
        Width = 25;
        Height = 24;
        VerticalAlignment = VerticalAlignment.Center;
        Cursor = Cursors.Hand;
        Background = Brushes.Transparent;
        glyph = new System.Windows.Shapes.Path
        {
            Width = 13, Height = 15, Stretch = Stretch.Uniform, Fill = Brushes.White,
            Data = Geometry.Parse("M 8,0 C 5,0 3,2 3,5 L 3,8 L 1,11 L 15,11 L 13,8 L 13,5 C 13,2 11,0 8,0 Z M 5,12 C 6,16 10,16 11,12 Z"),
            RenderTransformOrigin = new Point(.5, .15), RenderTransform = new RotateTransform()
        };
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        Content = glyph;
        ToolTip = hint;
        AutomationProperties.SetName(this, Strings.Get("AlarmMenu"));
        Click += (_, _) =>
        {
            NoteAlarms.Acknowledge(id);
            NoteAlarmWindow.Open(id, window);
        };
        ToolTipOpening += (_, _) => Refresh();
        window.Loaded += (_, _) => Refresh();
        window.IsVisibleChanged += (_, _) => Refresh();
        NoteAlarms.Changed += Changed;
        window.Closed += (_, _) =>
        {
            NoteAlarms.Changed -= Changed;
            phaseTimer?.Stop();
            outline?.Remove();
            missedOutline?.Remove();
        };
        Refresh();
    }

    private void Changed(string changed)
    {
        if (id == changed) Refresh();
    }

    private void Refresh()
    {
        var alarm = NoteAlarms.Get(id);
        var now = DateTimeOffset.UtcNow;
        var state = alarm?.GetBellState(now) ?? NoteAlarmBellState.Off;
        if (window.IsVisible && state == NoteAlarmBellState.Missed && window.Content is Border missedFrame)
            missedOutline ??= NoteAlarmOutline.Show(missedFrame, steady: true);
        else
        {
            missedOutline?.Remove();
            missedOutline = null;
        }
        if (!window.IsVisible || alarm?.AwaitingAcknowledgement != true)
        {
            outline?.Remove();
            outline = null;
        }
        else if (alarm.CurrentOutlinePulse(now) is { } pulse && pulse != lastOutlinePulse &&
            window.Content is Border frame)
        {
            outline?.Remove();
            outline = NoteAlarmOutline.Show(frame);
            if (outline != null) lastOutlinePulse = pulse;
        }
        Visibility = state == NoteAlarmBellState.Off ? Visibility.Collapsed : Visibility.Visible;
        var zone = TimeZoneInfo.Local;
        UpdateOpacity(state == NoteAlarmBellState.Ready && alarm?.ShowReadyBell(now, zone) != true);
        if (alarm != null && state != NoteAlarmBellState.Off)
        {
            string description = NoteAlarms.Describe(alarm, now);
            if (alarm.Mode == NoteAlarmMode.Countdown && state == NoteAlarmBellState.Ready &&
                alarm.Next(now, zone) is { } end && end > now)
            {
                var remaining = end - now;
                description = Strings.Get("AlarmRemaining", $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}", description);
            }
            hint.Content = description;
            AutomationProperties.SetHelpText(this, description);
        }
        glyph.Fill = state switch
        {
            NoteAlarmBellState.Ringing or NoteAlarmBellState.Waiting => Brushes.Gold,
            NoteAlarmBellState.Missed => Brushes.OrangeRed,
            NoteAlarmBellState.Caught => Brushes.LimeGreen,
            _ => Brushes.White
        };

        phaseTimer?.Stop();
        if (window.IsVisible && alarm?.BellTransition(state, now, zone) is { } transition)
        {
            if (phaseTimer == null)
            {
                phaseTimer = new DispatcherTimer(DispatcherPriority.Background);
                phaseTimer.Tick += (_, _) => Refresh();
            }
            phaseTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp((transition - now).TotalMilliseconds, 1, 300000));
            phaseTimer.Start();
        }

        var motionState = window.IsVisible ? state : NoteAlarmBellState.Off;
        bool animate = SystemParameters.ClientAreaAnimation &&
            (motionState == NoteAlarmBellState.Ringing ||
                motionState == NoteAlarmBellState.Missed &&
                (alarm?.ExtendedReminder != true || now - alarm.AlertUtc < NoteAlarm.ExtendedReminderDuration));
        if (animatedState == motionState && lastAlert == alarm?.AlertUtc && animatingBell == animate) return;
        animatedState = motionState;
        animatingBell = animate;
        lastAlert = alarm?.AlertUtc;
        var motion = (RotateTransform)glyph.RenderTransform;
        motion.BeginAnimation(RotateTransform.AngleProperty, null);
        if (animate && lastAlert is { } occurrence)
        {
            var duration = occurrence + NoteAlarm.RingDuration - now;
            var ring = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(2),
                RepeatBehavior = motionState == NoteAlarmBellState.Missed
                    ? RepeatBehavior.Forever : new RepeatBehavior(duration),
                FillBehavior = FillBehavior.Stop
            };
            foreach (var (milliseconds, angle) in new[] { (0, 0), (170, 24), (350, -24), (530, 19), (710, -14), (880, 7), (1000, 0), (2000, 0) })
                ring.KeyFrames.Add(new LinearDoubleKeyFrame(angle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds))));
            motion.BeginAnimation(RotateTransform.AngleProperty, ring);
        }
    }

    private void UpdateOpacity(bool useHeart)
    {
        if (useHeart == followsHeart) return;
        followsHeart = useHeart;
        if (useHeart)
        {
            SetBinding(OpacityProperty, new Binding(nameof(Opacity)) { Source = heart, Mode = BindingMode.OneWay });
            SetBinding(IsHitTestVisibleProperty, new Binding(nameof(IsHitTestVisible)) { Source = heart, Mode = BindingMode.OneWay });
        }
        else
        {
            ClearValue(OpacityProperty);
            ClearValue(IsHitTestVisibleProperty);
        }
    }
}
