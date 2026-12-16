using Desktop_Frames.Localization;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Desktop_Frames
{
    public static partial class OptionsFormManager
    {
        private static int _lastSelectedTabIndex = 0;
        private const int AppearanceTabIndex = 2;
        private const double SearchOutlineGutter = 4;
        private static TabControl _tabControl;
        private static StackPanel _categoryButtons;
        private static Window _optionsWindow;
        internal static bool IsOptionsOpen => _optionsWindow?.IsVisible == true;
        private static Color _userAccentColor;

        // Colors for tabs
        private static readonly Color ColorInterface = Color.FromRgb(218, 165, 32); // Dark Yellow (Goldenrod)
        private static readonly Color ColorAppearance = Color.FromRgb(128, 0, 128); // Purple
        private static readonly Color ColorIdleBehaviors = Color.FromRgb(0, 191, 255); // Electric Light Blue
        private static readonly Color ColorTools = Color.FromRgb(34, 139, 34); // Green
        private static readonly Color ColorLookDeeper = Color.FromRgb(220, 53, 69); // Red
        private static readonly Color ColorProfiles = Color.FromRgb(255, 20, 147); // Deep Pink
        private static readonly Color ColorHotkeys = Color.FromRgb(139, 69, 19); // SaddleBrown
        private static readonly Color ColorSmartDesktop = Color.FromRgb(41, 74, 122); // Semi Dark Blue
        private static readonly Color ColorEffects = ColorSmartDesktop;

        public static void ShowOptionsForm() => ShowOptionsFormFromMenu(showDeveloperTools: false);

        internal static void ShowAppearanceOptions() => ShowOptionsFormFromMenu(showDeveloperTools: false, initialTab: AppearanceTabIndex);

        internal static void ShowOptionsFormFromMenu(bool showDeveloperTools, int? initialTab = null)
        {
            if (IsOptionsOpen)
            {
                if (initialTab is int page && _categoryButtons.Children[page] is Button button)
                    SelectTab(page, button);
                _optionsWindow.Activate();
                return;
            }
            try
            {
                BeginOptionsEdit();
                _userAccentColor = Utility.GetColorFromName(SettingsManager.SelectedColor);

                _optionsWindow = new Window
                {
                    Title = Strings.OptionsTitle,
                    Width = 800,
                    Height = 850,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    ResizeMode = ResizeMode.NoResize,
                    WindowStyle = WindowStyle.None,
                    Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)),
                    AllowsTransparency = true
                };

                try
                {
                    _optionsWindow.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName).Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                }
                catch { }

                Border mainBorder = new Border
                {
                    Background = Brushes.White,
                    Margin = new Thickness(8),
                    Effect = new DropShadowEffect { Color = Colors.Black, Direction = 270, ShadowDepth = 2, BlurRadius = 10, Opacity = 0.2 }
                };

                Grid mainGrid = new Grid();
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) }); // Header
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) }); // Footer
                mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(80) }); // Donation

                // Header
                Border headerBorder = new Border { Background = new SolidColorBrush(_userAccentColor), Height = 40 };
                Grid.SetRow(headerBorder, 0);

                Grid headerGrid = new Grid();
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

                TextBlock titleBlock = new TextBlock
                {
                    Text = Strings.OptionsHeading,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(20, 0, 0, 0)
                };

                Button closeButton = new Button
                {
                    Content = "✕",
                    Width = 32,
                    Height = 32,
                    Foreground = Brushes.White,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };
                closeButton.Click += (s, e) => _optionsWindow.Close();

                Grid.SetColumn(titleBlock, 0); headerGrid.Children.Add(titleBlock);
                Grid.SetColumn(closeButton, 1); headerGrid.Children.Add(closeButton);
                headerBorder.Child = headerGrid;
                headerBorder.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) _optionsWindow.DragMove(); };

                if (initialTab is int startingPage) _lastSelectedTabIndex = startingPage;
                _categoryButtons = CreateTabContent(mainGrid, showDeveloperTools);
                AddSettingsSearch(headerGrid, _categoryButtons, _optionsWindow);
                CreateFooter(mainGrid);
                CreateDonationSection(mainGrid);

                mainGrid.Children.Add(headerBorder);
                mainBorder.Child = mainGrid;
                _optionsWindow.Content = mainBorder;
                _optionsWindow.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Escape && !_savingOptions) _optionsWindow.Close();
                };
                AutoOrganizeManager.Pause();
                try { _optionsWindow.ShowDialog(); }
                finally { AutoOrganizeManager.Resume(); }
                OfferRestartAfterLanguageChange();

            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Error showing Options: {ex.Message}");
            }
        }

        private static StackPanel CreateTabContent(Grid mainGrid, bool showDeveloperTools)
        {
            Grid contentGrid = new Grid();
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(contentGrid, 1);

            StackPanel tabPanel = new StackPanel { Background = new SolidColorBrush(Color.FromRgb(240, 240, 240)), Margin = new Thickness(0, 20, 0, 0) };
            Border contentBorder = new Border { Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(20 - SearchOutlineGutter, 20, 20, 20), Margin = new Thickness(0, 20, 0, 0) };

            _tabControl = new TabControl { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            var template = new ControlTemplate(typeof(TabControl));
            template.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
            ((FrameworkElementFactory)template.VisualTree).SetValue(ContentPresenter.ContentSourceProperty, "SelectedContent");
            _tabControl.Template = template;

            CreateGeneralTab();
            CreateDesktopLayoutTab();
            var surfacePicker = CreateAppearanceTab(showDeveloperTools);
            CreateEffectsTab(surfacePicker);
            CreateFrameBehaviorTab();
            CreateProfilesTab();
            CreateHotkeysTab();
            var integration = new StackPanel();
            AddIntegrationSection(integration);
            AddUsageSection(integration);
            AddOptionsPage(integration);
            CreateToolsTab();
            CreateLookDeeperTab(showDeveloperTools);

            // Keep the gutter inside each scrolling viewport so it can contain the search outline.
            foreach (TabItem page in _tabControl.Items)
            {
                if (page.Content is ScrollViewer { Content: FrameworkElement body })
                {
                    var margin = body.Margin;
                    margin.Left += SearchOutlineGutter;
                    body.Margin = margin;
                }
            }

            _tabControl.SelectedIndex = _lastSelectedTabIndex;
            var pages = new (string Title, Color Accent)[]
            {
                (Strings.TabGeneral, _userAccentColor),
                (Strings.Get("OptionsDesktopLayout"), ColorInterface),
                (Strings.TabAppearance, ColorAppearance),
                (Strings.Get("OptionsEffects"), ColorEffects),
                (Strings.Get("OptionsFrameBehavior"), ColorIdleBehaviors),
                (Strings.Get("OptionsProfilesRules"), ColorProfiles),
                (Strings.TabHotkeys, ColorHotkeys),
                (Strings.Get("OptionsIntegrationPrivacy"), _userAccentColor),
                (Strings.Get("OptionsBackupsTools"), ColorTools),
                (Strings.Get("OptionsDiagnostics"), ColorLookDeeper)
            };
            for (int index = 0; index < pages.Length; index++)
                CreateTabButton(tabPanel, pages[index].Title, index, pages[index].Accent);

            contentBorder.Child = _tabControl;
            Grid.SetColumn(tabPanel, 0); contentGrid.Children.Add(tabPanel);
            Grid.SetColumn(contentBorder, 1); contentGrid.Children.Add(contentBorder);
            mainGrid.Children.Add(contentGrid);
            return tabPanel;
        }

        private static void AddOptionsPage(StackPanel content) =>
            _tabControl.Items.Add(new TabItem
            {
                Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            });

        private static void CreateTabButton(StackPanel parent, string title, int tabIndex, Color accent)
        {
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding());
            label.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            Button tabButton = new Button
            {
                Content = title,
                ContentTemplate = new DataTemplate { VisualTree = label },
                Tag = accent,
                Height = 40,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(20, 0, 4, 0),
                Margin = new Thickness(0, 0, 0, 2)
            };
            SetTabButtonColors(tabButton, _lastSelectedTabIndex == tabIndex);
            tabButton.Click += (s, e) => SelectTab(tabIndex, tabButton);
            tabButton.MouseEnter += (s, e) => { if (_tabControl.SelectedIndex != tabIndex) SetTabButtonColors(tabButton, false, true); };
            tabButton.MouseLeave += (s, e) => { if (_tabControl.SelectedIndex != tabIndex) SetTabButtonColors(tabButton, false); };
            parent.Children.Add(tabButton);
        }

        private static void SetTabButtonColors(Button button, bool isSelected, bool isHover = false)
        {
            var activeColor = (Color)button.Tag;
            if (isSelected) { button.Background = new SolidColorBrush(activeColor); button.Foreground = Brushes.White; }
            else if (isHover) { button.Background = new SolidColorBrush(Color.FromRgb((byte)(activeColor.R + 40), (byte)(activeColor.G + 40), (byte)(activeColor.B + 40))); button.Foreground = Brushes.White; }
            else { button.Background = new SolidColorBrush(Color.FromRgb(200, 200, 200)); button.Foreground = new SolidColorBrush(Color.FromRgb(60, 60, 60)); }
        }

        private static void SelectTab(int tabIndex, Button selectedButton)
        {
            _lastSelectedTabIndex = tabIndex;
            _tabControl.SelectedIndex = tabIndex;
            StackPanel tabPanel = (StackPanel)selectedButton.Parent;
            for (int i = 0; i < tabPanel.Children.Count; i++) if (tabPanel.Children[i] is Button btn) SetTabButtonColors(btn, i == tabIndex);
        }

        // --- Tabs ---

        /// <summary>
        /// Language picker plus the two buttons that make hand-installed packs
        /// usable: one to import a .resx, one to open the folder they live in.
        /// The combo stores the culture name in the item's Tag — the label is
        /// what the language calls itself, and that must never be saved.
        /// </summary>
        /// <summary>
        /// The language selector, remembered when the row is built.
        ///
        /// Saving used to look for it by name among the direct children of each Grid on the
        /// tab, the way the other dropdowns are found. This one sits inside a StackPanel
        /// inside that Grid, so the search never reached it: the chosen language was applied
        /// on the spot but never written to options.json, and came back as it was on the next
        /// start. Holding the reference cannot go wrong when the layout changes.
        /// </summary>
        private static ComboBox _languageCombo;

        /// <summary>Set when the saved options carry a different language than before.</summary>
        private static bool _languageChanged;

        //private static void CreateStyleTab()
        //{
        //    TabItem t = new TabItem();
        //    StackPanel c = new StackPanel();

        //    CreateSectionHeader(c, Strings.SecAppearance, ColorStyle);

        //    // --- CHAMELEON TOGGLE ---
        //    var chamCb = CreateCheckBoxReturn(c, Strings.OptChameleon, "EnableChameleon", SettingsManager.EnableChameleonMode);
        //    chamCb.ToolTip = Strings.TooltipChameleon;

        //    CreateSliderControl(c, Strings.SldFrameTint, "TintSlider", SettingsManager.TintValue);
        //    CreateSliderControl(c, Strings.SldMenuTint, "MenuTintSlider", SettingsManager.MenuTintValue);

        //    // Pass the chamCb reference so we can wire up the toggle event
        //    CreateColorAndEffectComboBoxes(c, chamCb);

        //    CreateCheckBox(c, Strings.OptFrameTint, "ApplyTintToIcons", SettingsManager.ApplyTintToIcons);

        //    // --- Moved from General Tab (Auto-Hide Options) ---
        //    CreateSectionHeader(c, Strings.SecAutoHideFrames, ColorStyle);
        //    CreateCheckBox(c, Strings.OptAutoHideFrames, "AutoHideFrames", SettingsManager.AutoHideFrames);
        //    CreateSliderControl(c, Strings.SldAutoHideTime, "AutoHideTimeSlider", SettingsManager.AutoHideTime, 300);

        //    // --- Moved from General Tab (Idle Fade-Out Options) ---
        //    CreateSectionHeader(c, Strings.SecIdleFadeOut, ColorStyle);
        //    CreateCheckBox(c, Strings.OptIdleFadeOut, "FramesFadeOutFx", SettingsManager.FramesFadeOutFx);
        //    CreateSliderControl(c, Strings.SldIdleTime, "FadeOutTimeSlider", SettingsManager.FadeOutTime, 300);
        //    CreateSliderControl(c, Strings.SldFadeTargetOpacity, "FadeOutAlphaSlider", (int)(SettingsManager.FadeOutFxTargetAlpha * 100), 100);

        //    // --- Moved from General Tab (Idle Auto-Roll Options) ---
        //    CreateSectionHeader(c, Strings.SecIdleAutoRoll, ColorStyle);

        //    // --- NEW: Contextual Help Text ---
        //    c.Children.Add(new TextBlock
        //    {
        //        Text = Strings.NoteAutoRoll,
        //        FontStyle = FontStyles.Italic,
        //        Foreground = Brushes.Gray,
        //        FontSize = 12,
        //        Margin = new Thickness(15, -10, 0, 10), // Negative top margin pulls it closer to the header
        //        TextWrapping = TextWrapping.Wrap
        //    });

        //    CreateSliderControl(c, Strings.SldIdleTime, "AutoRollTimeSlider", SettingsManager.AutoRollTime, 300);


        //    // --- NEW: Desktop Icon Visibility ---
        //    CreateSectionHeader(c, Strings.SecDesktopIconVisibility, ColorStyle);
        //    CreateCheckBox(c, Strings.OptHideIconsRunning, "HideDesktopElementsOnStart", SettingsManager.HideDesktopElementsOnStart);
        //    CreateCheckBox(c, Strings.OptHideIconsWhenHidden, "HideDesktopElementsOnAllFramesHide", SettingsManager.HideDesktopElementsOnAllFramesHide);



        //    // --- Icons Section ---
        //    CreateSectionHeader(c, Strings.SecIcons, ColorStyle);
        //    Grid iconGrid = new Grid { Margin = new Thickness(15, 5, 0, 15) };
        //    iconGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        //    iconGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        //    StackPanel menuIconPanel = new StackPanel();
        //    menuIconPanel.Children.Add(new TextBlock { Text = Strings.LblMenuIcon, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 0) });
        //    CreateIconRadioButtonGroup(menuIconPanel, "MenuIconGroup", new Dictionary<string, int> { { "♥", 0 }, { "☰", 1 }, { "≣", 2 }, { "𓃑", 3 } }, SettingsManager.MenuIcon);

        //    StackPanel lockIconPanel = new StackPanel();
        //    lockIconPanel.Children.Add(new TextBlock { Text = Strings.LblLockIcon, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 0) });
        //    CreateIconRadioButtonGroup(lockIconPanel, "LockIconGroup", new Dictionary<string, int> { { "🛡️", 0 }, { "🔑", 1 }, { "🔐", 2 }, { "🔒", 3 } }, SettingsManager.LockIcon);

        //    Grid.SetColumn(menuIconPanel, 0);
        //    Grid.SetColumn(lockIconPanel, 1);
        //    iconGrid.Children.Add(menuIconPanel);
        //    iconGrid.Children.Add(lockIconPanel);
        //    c.Children.Add(iconGrid);

        //    t.Content = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        //    _tabControl.Items.Add(t);
        //}

        private static readonly Dictionary<string, int> AvailableKeys = new Dictionary<string, int>
        {
            {"A", 0x41}, {"B", 0x42}, {"C", 0x43}, {"D", 0x44}, {"E", 0x45}, {"F", 0x46}, {"G", 0x47}, {"H", 0x48}, {"I", 0x49}, {"J", 0x4A}, {"K", 0x4B}, {"L", 0x4C}, {"M", 0x4D}, {"N", 0x4E}, {"O", 0x4F}, {"P", 0x50}, {"Q", 0x51}, {"R", 0x52}, {"S", 0x53}, {"T", 0x54}, {"U", 0x55}, {"V", 0x56}, {"W", 0x57}, {"X", 0x58}, {"Y", 0x59}, {"Z", 0x5A},
            {"0", 0x30}, {"1", 0x31}, {"2", 0x32}, {"3", 0x33}, {"4", 0x34}, {"5", 0x35}, {"6", 0x36}, {"7", 0x37}, {"8", 0x38}, {"9", 0x39},
            {"F1", 0x70}, {"F2", 0x71}, {"F3", 0x72}, {"F4", 0x73}, {"F5", 0x74}, {"F6", 0x75}, {"F7", 0x76}, {"F8", 0x77}, {"F9", 0x78}, {"F10", 0x79}, {"F11", 0x7A}, {"F12", 0x7B},
            {"Comma (,)", 0xBC}, {"Period (.)", 0xBE}, {"Tilde (~)", 192}, {"Space", 32}, {"Tab", 9}, {"Enter", 13}, {"Escape", 27}
        };

        // --- Helpers ---
        private static void CreateSectionHeader(StackPanel p, string t, Color c) => p.Children.Add(new TextBlock { Tag = OptionsHeading, Text = t, FontFamily = new FontFamily("Segoe UI"), FontSize = 16, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(c), Margin = new Thickness(0, 10, 0, 15) });
        private static CheckBox CreateCheckBox(StackPanel p, string t, string n, bool c)
        {
            var checkBox = new CheckBox { Name = n, Content = t, IsChecked = c, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, Margin = new Thickness(15, 8, 0, 8) };
            p.Children.Add(checkBox);
            return checkBox;
        }
        private static CheckBox CreateCheckBoxReturn(StackPanel p, string t, string n, bool c) { var cb = new CheckBox { Name = n, Content = t, IsChecked = c, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, Margin = new Thickness(15, 8, 0, 8) }; p.Children.Add(cb); return cb; }

        // FIX: Added 'max' parameter (defaulting to 100) to fix the Tint sliders while supporting AutoHideTime
        private static Grid CreateSliderControl(StackPanel p, string l, string n, int v, int max = 100, int min = 1)
        {
            Grid g = new Grid { Margin = new Thickness(15, 5, 0, 5) };

            // --- UI FIX: Increased to 205px to bump the sliders and "Effect" label to the right, adding a nice gap ---
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            // Slightly widened the third column from 50 to 65 to comfortably fit the NumericTextBox without clipping
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65) });

            // UI FIX: Changed HorizontalAlignment to Left so labels sit flush on the left margin
            TextBlock lbl = new TextBlock { Text = l, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 10, 0) };
            Slider sl = new Slider { Name = n, Minimum = min, Maximum = max, Value = v, TickFrequency = 1, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };

            // --- TRIAL: Replaced TextBlock with interconnected NumericTextBox for micro-adjustments ---
            NumericTextBox nud = new NumericTextBox
            {
                Minimum = min,
                Maximum = max,
                Value = v,
                Width = 55, // Exactly half of the standard width used in CustomizeFrameForm, plus a tiny bit for 3-digit numbers
                Height = 20, // Strict compact height to preserve the original line spacing and avoid blowing up vertical space
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };

            // Two-way binding between Slider and NumericTextBox
            sl.ValueChanged += (s, e) => { if (nud.Value != (int)e.NewValue) nud.Value = (int)e.NewValue; };
            nud.ValueChanged += (s, e) => { if (sl.Value != nud.Value) sl.Value = nud.Value; };

            Grid.SetColumn(lbl, 0); Grid.SetColumn(sl, 1); Grid.SetColumn(nud, 2);
            g.Children.Add(lbl); g.Children.Add(sl); g.Children.Add(nud);
            p.Children.Add(g);
            return g;
        }

        private static Button CreateStyledButton(string t, Color c) => new Button { Content = t, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, FontWeight = FontWeights.Bold, Background = new SolidColorBrush(c), Foreground = Brushes.White, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };

        private const double OptionsActionWidth = 120;
        private const double OptionsActionHeight = 45;

        private static Button CreateOptionsActionButton(string text, Color color)
        {
            const double horizontalPadding = 6;
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding());
            label.SetValue(FrameworkElement.WidthProperty, OptionsActionWidth - horizontalPadding * 2);
            label.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            label.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
            var fit = new FrameworkElementFactory(typeof(Viewbox));
            fit.SetValue(Viewbox.StretchDirectionProperty, StretchDirection.DownOnly);
            fit.AppendChild(label);

            var button = CreateStyledButton(text.Trim(), color);
            button.ContentTemplate = new DataTemplate { VisualTree = fit };
            button.Width = OptionsActionWidth;
            button.Height = OptionsActionHeight;
            button.HorizontalAlignment = HorizontalAlignment.Left;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.VerticalContentAlignment = VerticalAlignment.Stretch;
            button.Padding = new Thickness(horizontalPadding, 3, horizontalPadding, 3);
            return button;
        }

        private static void CreateFooter(Grid mainGrid)
        {
            Border f = new Border { Background = new SolidColorBrush(Color.FromRgb(248, 249, 250)), BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(20, 8, 20, 8) };
            Grid.SetRow(f, 2);
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            Button c = new Button { Content = Strings.BtnCancel, Width = 100, Height = 34, FontWeight = FontWeights.Bold, Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 224)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand };
            c.Click += (s, e) => _optionsWindow.Close();

            Button apply = new Button { Name = "ApplyOptionsButton", Content = Strings.BtnApply, Width = 100, Height = 34, FontWeight = FontWeights.Bold, Background = Brushes.White, BorderBrush = c.BorderBrush, Margin = c.Margin, Cursor = Cursors.Hand };
            apply.Click += (s, e) => SaveOptions(closeAfterSave: false);
            Button sv = new Button { Name = "SaveOptionsButton", Content = Strings.BtnSave, Width = 100, Height = 34, FontWeight = FontWeights.Bold, Background = new SolidColorBrush(_userAccentColor), Foreground = Brushes.White, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, IsDefault = true };
            sv.Click += (s, e) => SaveOptions(closeAfterSave: true);

            var footer = new DockPanel();
            DockPanel.SetDock(sp, Dock.Right);
            sp.Children.Add(c);
            sp.Children.Add(apply);
            sp.Children.Add(sv);
            footer.Children.Add(sp);
            _optionsStatus = new TextBlock { Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            System.Windows.Automation.AutomationProperties.SetLiveSetting(_optionsStatus, System.Windows.Automation.AutomationLiveSetting.Polite);
            footer.Children.Add(_optionsStatus);
            f.Child = footer;
            mainGrid.Children.Add(f);
        }

        private static void CreateDonationSection(Grid mainGrid)
        {
            Border d = new Border { Background = new SolidColorBrush(Color.FromRgb(255, 248, 225)), BorderBrush = new SolidColorBrush(Color.FromRgb(255, 193, 7)), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(20) };
            Grid.SetRow(d, 3);
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = Strings.LblDonate, FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(102, 77, 3)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 15, 0) });
            Button b = new Button { Content = Strings.BtnDonate, FontSize = 14, Background = new SolidColorBrush(Color.FromRgb(255, 193, 7)), Foreground = Brushes.White, BorderThickness = new Thickness(0), Padding = new Thickness(15, 6, 15, 6), Cursor = Cursors.Hand };
            b.Click += (s, e) => { try { Process.Start(new ProcessStartInfo { FileName = "https://www.paypal.com/donate/?hosted_button_id=PPLWC66UC8Q42", UseShellExecute = true }); } catch { } };
            sp.Children.Add(b); d.Child = sp; mainGrid.Children.Add(d);
        }

        private static void RestoreBackup()
        {
            try
            {
                string profile = ProfileManager.CurrentProfileDir;
                using (var d = new System.Windows.Forms.FolderBrowserDialog())
                {
                    // FIX: Use the Profile-Aware path helper
                    d.SelectedPath = BackupManager.GetBackupsFolderPath();
                    d.Description = "Select a backup folder to restore from";

                    if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        if (!ProfileBackupStorage.SameDirectory(profile, ProfileManager.CurrentProfileDir))
                            throw new InvalidOperationException("The active profile changed while Restore was open. Try again in the intended profile.");
                        if (!BackupManager.TryRestoreFromBackup(d.SelectedPath)) return;
                        _optionsWindow.Close();
                        TrayManager.reloadallFrames();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgRestoreFailed", ex.Message), Strings.DlgError);
            }
        }
        private static void OpenBackupsFolder()
        {
            // Use the centralized BackupManager helper
            BackupManager.OpenBackupsFolder();
        }

        private static void PerformFullFactoryReset()
        {
            if (MessageBoxesManager.ShowCustomYesNoMessageBox(Strings.MsgConfirmFactoryReset, Strings.DlgFactoryReset))
            {
                if (!NoteFramemanager.TryFlushPendingNotes(showError: true)) return;

                // KISS: Hijack cursor to show processing
                System.Windows.Application.Current?.Dispatcher.Invoke(() => System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait);
                try
                {
                    // 1. Create a safety backup before wiping
                    string ts = DateTime.Now.ToString("yyMMddHHmm");
                    if (!BackupManager.TryCreateBackup($"{ts}_backup_reset", silent: false, showSuccess: false)) return;

                    // 2. Wipe Profile-Specific Folders
                    foreach (string f in new[] { "Temp Shortcuts", "Shortcuts", "Last Frame Deleted", "CopiedItem" })
                    {
                        string p = ProfileManager.GetProfileFilePath(f);
                        if (System.IO.Directory.Exists(p))
                        {
                            try
                            {
                                System.IO.Directory.Delete(p, true);
                                System.IO.Directory.CreateDirectory(p); // Recreate empty folder
                            }
                            catch { }
                        }
                    }

                    // 3. Wipe Profile-Specific Config Files (OVERWRITE INSTEAD OF DELETE)
                    // FIX: Pointed to frames.json and wrote empty array to prevent read crashes
                    string fj = ProfileManager.GetProfileFilePath("frames.json");
                    System.IO.File.WriteAllText(fj, "[]");

                    string oj = ProfileManager.GetProfileFilePath("options.json");
                    System.IO.File.WriteAllText(oj, "{}");

                    // 4. Force a clean OS-level restart (Guarantees all UI clears properly)
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.MsgFactoryResetDone, Strings.DlgResetSuccessful);

                    string appPath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c ping 127.0.0.1 -n 3 > nul & start \"\" \"{appPath}\"",
                        WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });

                    // Instantly kill current process
                    System.Diagnostics.Process.GetCurrentProcess().Kill();
                }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Settings, $"Factory reset failed: {ex.Message}");
                    MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgResetFailed", ex.Message), Strings.DlgError);
                }
                finally
                {
                    System.Windows.Application.Current?.Dispatcher.Invoke(() => System.Windows.Input.Mouse.OverrideCursor = null);
                }
            }
        }
    }
}
