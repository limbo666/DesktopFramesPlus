using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Desktop_Frames.Localization;

namespace Desktop_Frames;

internal sealed class CustomFrameCommandWindow : Window
{
    private enum FrameScope { Single, Selection }

    private readonly ComboBox actions = new() { DisplayMemberPath = "Label", MinHeight = 28, MaxDropDownHeight = 370 };
    private readonly ComboBox targets = new() { DisplayMemberPath = "Label", SelectedValuePath = "Id", MinHeight = 28 };
    private readonly ComboBox frameScope = new() { MinHeight = 28 };
    private readonly ListBox frameSelection = new() { SelectionMode = SelectionMode.Multiple, MinHeight = 55, MaxHeight = 136 };
    private readonly TextBox name = new() { MaxLength = 120, Padding = new Thickness(6, 4, 6, 4) };
    private readonly CheckBox showWebResult = new() { Margin = new Thickness(0, 0, 0, 5) };
    private readonly CheckBox confirmWebRequest = new();
    private readonly TextBox address = new() { MaxLength = FrameWebCommands.MaxAddressLength, Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBox body = new()
    {
        MaxLength = FrameWebCommands.MaxBodyLength, MinHeight = 64, MaxHeight = 90, AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6, 4, 6, 4)
    };
    private readonly TextBlock webError = new()
    {
        TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(157, 36, 44)),
        Margin = new Thickness(0, 0, 0, 6)
    };
    private readonly ComboBox category = new() { DisplayMemberPath = "Label", SelectedValuePath = "Id", MinHeight = 26 };
    private readonly ListBox gallery = new() { MinHeight = 136, MaxHeight = 250, BorderThickness = new Thickness(0) };
    private readonly StackPanel targetField;
    private readonly StackPanel frameScopeField;
    private readonly StackPanel frameSelectionField;
    private readonly StackPanel nameField;
    private readonly StackPanel addressField;
    private readonly StackPanel bodyField;
    private readonly StackPanel webOptions;
    private readonly GroupBox iconGroup;
    private readonly FrameIconImage meterPreview = new() { Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox meterStyle = new() { SelectedValuePath = "Tag", MinHeight = 26 };
    private readonly StackPanel meterStyleField;
    private readonly Button save;
    private bool updating;
    private bool iconChosen;
    private string? selectedIcon;

    internal FrameCommandItem? Result { get; private set; }

    internal CustomFrameCommandWindow(NonActivatingWindow parent, FrameCommandItem? existing)
    {
        Title = Strings.Get(existing == null ? "MenuAddCustomCommand" : "CommandEdit");
        if (parent.IsVisible) Owner = parent;
        WindowStartupLocation = Owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 498;
        MaxHeight = 620;
        FontFamily = new FontFamily("Segoe UI");
        Background = new SolidColorBrush(Color.FromRgb(245, 246, 248));

        Color accent = Utility.GetColorFromName(SettingsManager.SelectedColor);
        if (accent.A == 0) accent = Colors.DimGray;
        var accentBrush = new SolidColorBrush(accent);
        Brush accentInk = Utility.IsDarkThemeColor(accent) ? Brushes.White : Brushes.Black;
        var shell = new DockPanel();
        Content = new Border { Padding = new Thickness(8), Child = shell };
        var header = new DockPanel { Background = accentBrush, Height = 46, LastChildFill = true };
        var close = new Button
        {
            Content = "✕", Width = 32, Height = 30, Foreground = accentInk, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand
        };
        AutomationProperties.SetName(close, Strings.BtnCancel);
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(new TextBlock
        {
            Text = Title, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = accentInk,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(15, 0, 0, 0)
        });
        header.MouseLeftButtonDown += (_, e) => { if (!e.Handled && e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        DockPanel.SetDock(header, Dock.Top);
        shell.Children.Add(header);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12, 12, 14, 8)
        };
        var cancel = new Button
        {
            Content = Strings.BtnCancel, IsCancel = true, MinWidth = 94, Height = 33,
            Margin = new Thickness(0, 0, 8, 0), Background = Brushes.White
        };
        save = new Button
        {
            Content = Strings.BtnSave, IsDefault = true, MinWidth = 94, Height = 33, Background = accentBrush,
            Foreground = accentInk, BorderThickness = new Thickness(0), Cursor = Cursors.Hand
        };
        save.Click += (_, _) => Commit();
        footer.Children.Add(cancel);
        footer.Children.Add(save);
        DockPanel.SetDock(footer, Dock.Bottom);
        shell.Children.Add(footer);

        var fields = new StackPanel { Margin = new Thickness(15, 12, 15, 0) };
        fields.Children.Add(Field(Strings.Get("CommandAction"), actions));
        frameScope.Items.Add(new ComboBoxItem { Content = Strings.Get("CommandTargetSingleFrame"), Tag = FrameScope.Single });
        frameScope.Items.Add(new ComboBoxItem { Content = Strings.Get("CommandTargetSelectedFrames"), Tag = FrameScope.Selection });
        foreach (var type in Enum.GetValues<FrameCommandTargetType>())
            frameScope.Items.Add(new ComboBoxItem { Content = Strings.Get("CommandTargetAll" + type), Tag = type });
        frameScope.SelectedValuePath = "Tag";
        frameScopeField = Field(Strings.Get("CommandTarget"), frameScope);
        fields.Children.Add(frameScopeField);
        targetField = Field(Strings.Get("CommandTarget"), targets);
        fields.Children.Add(targetField);
        var check = new FrameworkElementFactory(typeof(CheckBox));
        check.SetBinding(ContentControl.ContentProperty, new Binding("Label"));
        check.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding("IsSelected")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1),
            Mode = BindingMode.OneWay
        });
        check.SetValue(IsHitTestVisibleProperty, false);
        check.SetValue(FocusableProperty, false);
        frameSelection.ItemTemplate = new DataTemplate { VisualTree = check };
        TextSearch.SetTextPath(frameSelection, "Label");
        ScrollViewer.SetHorizontalScrollBarVisibility(frameSelection, ScrollBarVisibility.Disabled);
        frameSelectionField = Field(Strings.Get("CommandTargetSelectedFrames"), frameSelection);
        fields.Children.Add(frameSelectionField);
        addressField = Field(Strings.Get("CommandWebUrl"), address);
        fields.Children.Add(addressField);
        bodyField = Field(Strings.Get("CommandWebBody"), body);
        fields.Children.Add(bodyField);
        fields.Children.Add(webError);
        showWebResult.Content = new TextBlock { Text = Strings.Get("CommandWebShowResult"), TextWrapping = TextWrapping.Wrap };
        confirmWebRequest.Content = new TextBlock { Text = Strings.Get("CommandWebConfirmOption"), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(showWebResult, Strings.Get("CommandWebShowResult"));
        AutomationProperties.SetName(confirmWebRequest, Strings.Get("CommandWebConfirmOption"));
        webOptions = new StackPanel { Margin = new Thickness(0, 1, 0, 10) };
        webOptions.Children.Add(showWebResult);
        webOptions.Children.Add(confirmWebRequest);
        fields.Children.Add(webOptions);
        nameField = Field(Strings.LblDisplayName, name);
        fields.Children.Add(nameField);
        meterStyleField = Field(Strings.Get("MeterStyle"), meterStyle);
        fields.Children.Add(meterStyleField);
        fields.Children.Add(meterPreview);

        var icons = new DockPanel { Margin = new Thickness(8) };
        category.Margin = new Thickness(0, 0, 0, 6);
        AutomationProperties.SetName(category, Strings.LblIcon);
        DockPanel.SetDock(category, Dock.Top);
        icons.Children.Add(category);
        icons.Children.Add(gallery);
        iconGroup = new GroupBox { Header = Strings.LblIcon, Content = icons, Margin = new Thickness(0, 4, 0, 0) };
        fields.Children.Add(iconGroup);
        shell.Children.Add(new ScrollViewer { Background = Brushes.White, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = fields });

        gallery.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        ScrollViewer.SetHorizontalScrollBarVisibility(gallery, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(gallery, ScrollBarVisibility.Auto);
        category.ItemsSource = new FrameCommandTarget[]
        {
            new("general", Strings.Get("CommandIconsGeneral")),
            new("utilities", Strings.Get("CommandIconsUtilities")),
            new("devices", Strings.Get("CommandIconsDevices")),
            new("states", Strings.Get("CommandIconsStates"))
        };
        gallery.SelectionChanged += (_, _) =>
        {
            if (!updating && gallery.SelectedItem is ListBoxItem { Tag: string id })
            {
                selectedIcon = id;
                iconChosen = true;
            }
            UpdateSave();
        };
        category.SelectionChanged += (_, _) => { if (!updating) FillGallery(); };
        targets.SelectionChanged += (_, _) => UpdateSave();
        meterStyle.SelectionChanged += (_, _) => ShowMeterPreview();
        frameSelection.SelectionChanged += (_, _) => UpdateSave();
        frameScope.SelectionChanged += (_, _) => UpdateFrameScope();
        address.TextChanged += (_, _) => UpdateSave();
        body.TextChanged += (_, _) => UpdateSave();
        actions.SelectionChanged += (_, _) =>
        {
            if (updating) return;
            var action = actions.SelectedItem as FrameCommandDefinition;
            bool keepFrameChoices = action?.Visibility != null && frameScopeField.Visibility == Visibility.Visible;
            SetAction(action?.Web != null ? address.Text : keepFrameChoices ? targets.SelectedValue as string : null,
                iconChosen ? selectedIcon : null, body.Text, frameTargets: keepFrameChoices && IsFrameSelection
                    ? SelectedFrameIds() : null, frameType: keepFrameChoices ? SelectedFrameType : null);
        };
        updating = true;
        var commands = new ListCollectionView(CustomFrameCommands.Available.ToList());
        commands.GroupDescriptions.Add(new PropertyGroupDescription("Group"));
        var groupHeader = new FrameworkElementFactory(typeof(TextBlock));
        groupHeader.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        groupHeader.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        groupHeader.SetValue(TextBlock.MarginProperty, new Thickness(6, 5, 6, 2));
        actions.GroupStyle.Add(new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = groupHeader } });
        actions.ItemsSource = commands;
        actions.SelectedItem = existing == null ? CustomFrameCommands.Find("spot-search") : CustomFrameCommands.Find(existing.Action);
        name.Text = existing?.Label ?? "";
        iconChosen = existing != null && BuiltInActionIcons.Choices.ContainsKey(existing.Icon);
        updating = false;
        SetAction(existing?.Target, existing?.Icon, existing?.Body, existing?.ShowResult, existing?.ConfirmBeforeSending,
            existing?.FrameTargets, existing?.FrameType, existing?.MeterStyle ?? SystemMeterStyle.Auto);

        Loaded += (_, _) => actions.Focus();
    }

    private void SetAction(string? target, string? icon, string? requestBody,
        bool? showResult = null, bool? confirmBeforeSending = null, string[]? frameTargets = null,
        FrameCommandTargetType? frameType = null, SystemMeterStyle style = SystemMeterStyle.Auto)
    {
        var action = actions.SelectedItem as FrameCommandDefinition;
        var choices = action?.Targets?.Invoke();
        if (action?.Meter is { } targetMeter &&
            (SystemMeterSampler.IsDisk(targetMeter) && SystemMeterSampler.IsDriveRoot(target) ||
             SystemMeterSampler.IsNetwork(targetMeter) && Guid.TryParse(target, out _)) &&
            choices != null && !choices.Any(choice => choice.Id == target))
            choices = choices.Append(new FrameCommandTarget(target!, SystemMeterSampler.IsDisk(targetMeter)
                ? target![..2] : Strings.Get("MeterAdapterUnavailable"))).ToArray();
        targets.ItemsSource = choices;
        targets.SelectedValue = target;
        if (target == null && choices?.Count > 0) targets.SelectedIndex = 0;
        bool frameAction = action?.Visibility != null;
        frameScopeField.Visibility = frameAction ? Visibility.Visible : Visibility.Collapsed;
        frameSelection.ItemsSource = frameAction ? choices : null;
        frameSelection.UnselectAll();
        if (frameAction && frameTargets != null && choices != null)
        {
            var ids = frameTargets.ToHashSet(StringComparer.Ordinal);
            foreach (var choice in choices.Where(choice => ids.Contains(choice.Id)))
                frameSelection.SelectedItems.Add(choice);
        }
        frameScope.SelectedValue = frameType is { } type ? type : frameTargets != null ? FrameScope.Selection : FrameScope.Single;
        UpdateFrameScope();
        addressField.Visibility = action?.Web != null ? Visibility.Visible : Visibility.Collapsed;
        bodyField.Visibility = action?.Web == FrameWebAction.Post ? Visibility.Visible : Visibility.Collapsed;
        webOptions.Visibility = FrameWebCommands.IsRequest(action?.Web) ? Visibility.Visible : Visibility.Collapsed;
        if (action?.Web is { } web && FrameWebCommands.IsRequest(web))
        {
            showWebResult.IsChecked = showResult ?? true;
            confirmWebRequest.IsChecked = FrameWebCommands.NeedsConfirmation(web, confirmBeforeSending);
        }
        if (action?.Web != null)
        {
            address.Text = target ?? "";
            body.Text = requestBody ?? "";
        }
        bool showArtwork = action is { IsSpacer: false };
        nameField.Visibility = showArtwork ? Visibility.Visible : Visibility.Collapsed;
        iconGroup.Visibility = showArtwork && action?.Meter == null ? Visibility.Visible : Visibility.Collapsed;
        meterStyleField.Visibility = meterPreview.Visibility = action?.Meter != null ? Visibility.Visible : Visibility.Collapsed;
        if (action?.Meter is { } meter)
        {
            meterStyle.Items.Clear();
            foreach (var choice in Enum.GetValues<SystemMeterStyle>())
                if (SystemMeterSampler.IsPercentage(meter) || choice is not (SystemMeterStyle.Bar or SystemMeterStyle.Ring))
                    meterStyle.Items.Add(new ComboBoxItem { Content = Strings.Get("MeterStyle" + choice), Tag = choice });
            meterStyle.SelectedValue = SystemMeterSampler.ResolveStyle(meter, style) == style ? style : SystemMeterStyle.Auto;
            ShowMeterPreview();
        }
        if (iconGroup.Visibility == Visibility.Visible)
        {
            selectedIcon = icon != null && BuiltInActionIcons.Choices.ContainsKey(icon) ? icon : action!.DefaultIcon;
            updating = true;
            category.SelectedValue = BuiltInActionIcons.Choices[selectedIcon].Category;
            updating = false;
            FillGallery();
        }
        UpdateSave();
    }

    private void ShowMeterPreview()
    {
        if (actions.SelectedItem is not FrameCommandDefinition { Meter: { } meter }) return;
        double value = SystemMeterSampler.IsPercentage(meter) ? 62 : 1258291;
        meterPreview.Source = SystemMeterArtwork.Draw(meter, 48, true, false, value,
            [value * .53, value * .69, value * .64, value * .94, value * .84, value], SelectedMeterStyle);
    }

    private SystemMeterStyle SelectedMeterStyle => meterStyle.SelectedValue is SystemMeterStyle style
        ? style : SystemMeterStyle.Auto;

    private void FillGallery()
    {
        updating = true;
        gallery.Items.Clear();
        foreach (var choice in BuiltInActionIcons.Choices.Values.Where(icon => icon.Category == category.SelectedValue as string))
        {
            var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2) };
            pair.Children.Add(Preview(choice.Id, true));
            if (choice.HasStates) pair.Children.Add(Preview(choice.Id, false));
            string label = choice.Label;
            var item = new ListBoxItem { Tag = choice.Id, ToolTip = label, Content = pair, Padding = new Thickness(2) };
            AutomationProperties.SetName(item, label);
            gallery.Items.Add(item);
            if (choice.Id == selectedIcon) gallery.SelectedItem = item;
        }
        updating = false;
        UpdateSave();
    }

    private void UpdateSave()
    {
        var action = actions.SelectedItem as FrameCommandDefinition;
        bool validTarget = action?.Targets == null || (action.Visibility == null ? targets.SelectedValue is string :
            SelectedFrameType != null || (IsFrameSelection ? frameSelection.SelectedItems.Count > 0 : targets.SelectedValue is string));
        string? error = null;
        if (action?.Web is { } web)
        {
            validTarget = FrameWebCommands.Address(address.Text, web) != null;
            if (!validTarget && address.Text.Length > 0) error = Strings.Get("CommandWebInvalidUrl");
            else if (web == FrameWebAction.Post && !FrameWebCommands.IsValidBody(body.Text))
            {
                validTarget = false;
                error = Strings.Get("CommandWebInvalidBody");
            }
        }
        webError.Text = error ?? "";
        webError.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
        save.IsEnabled = action != null && validTarget && (action.IsSpacer || action.Meter != null || gallery.SelectedItem != null);
    }

    private void Commit()
    {
        if (!save.IsEnabled || actions.SelectedItem is not FrameCommandDefinition action) return;
        string? target = action.Web is { } web ? FrameWebCommands.Address(address.Text, web)?.AbsoluteUri : targets.SelectedValue as string;
        var frameType = action.Visibility != null ? SelectedFrameType : null;
        var frameTargets = action.Visibility != null && IsFrameSelection ? SelectedFrameIds() : null;
        bool request = FrameWebCommands.IsRequest(action.Web);
        Result = new FrameCommandItem(action.Id, action.IsSpacer || action.Meter != null ? "" : selectedIcon!,
            frameType != null || frameTargets != null ? null : target, action.IsSpacer ? "" : name.Text.Trim(),
            action.Web == FrameWebAction.Post && !string.IsNullOrWhiteSpace(body.Text) ? body.Text.Trim() : null,
            request ? showWebResult.IsChecked : null, request ? confirmWebRequest.IsChecked : null,
            frameTargets, frameType, action.Meter != null ? SelectedMeterStyle : SystemMeterStyle.Auto);
        DialogResult = true;
    }

    private bool IsFrameSelection => Equals(frameScope.SelectedValue, FrameScope.Selection);
    private FrameCommandTargetType? SelectedFrameType => frameScope.SelectedValue is FrameCommandTargetType type ? type : null;

    private string[] SelectedFrameIds() => frameSelection.SelectedItems.Cast<FrameCommandTarget>()
        .Select(frame => frame.Id).ToArray();

    private void UpdateFrameScope()
    {
        var action = actions.SelectedItem as FrameCommandDefinition;
        bool frameAction = action?.Visibility != null;
        if (targetField.Children[0] is Label label)
            label.Content = Strings.Get(action?.Meter is { } meter && SystemMeterSampler.IsDisk(meter) ? "MeterDrive"
                : action?.Meter is { } network && SystemMeterSampler.IsNetwork(network) ? "MeterAdapter" : "CommandTarget");
        targetField.Visibility = action?.Targets != null && (!frameAction || (!IsFrameSelection && SelectedFrameType == null))
            ? Visibility.Visible : Visibility.Collapsed;
        frameSelectionField.Visibility = frameAction && IsFrameSelection ? Visibility.Visible : Visibility.Collapsed;
        UpdateSave();
    }

    private static Image Preview(string id, bool on) => new()
    {
        Width = 32, Height = 32, Source = BuiltInActionIcons.GetImage(id, on),
        Margin = new Thickness(2)
    };

    private static StackPanel Field(string title, Control input)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var label = new Label { Content = title, Target = input, Padding = new Thickness(0, 0, 0, 3) };
        AutomationProperties.SetLabeledBy(input, label);
        panel.Children.Add(label);
        panel.Children.Add(input);
        return panel;
    }
}
