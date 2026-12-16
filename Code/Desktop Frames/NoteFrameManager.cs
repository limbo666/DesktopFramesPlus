using Desktop_Frames.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Desktop_Frames
{
	/// <summary>
	/// Manages Note frame specific functionality including content management, context menus, and formatting
	/// Dedicated class for Note frame operations to maintain separation from Data/Portal frame logic
	/// Used by: Framemanager.CreateFrame() for Note type frames
	/// Category: Note frames Management
	/// </summary>
	public static partial class NoteFramemanager
    {
        private const double MinimumTextContrast = 4.5;

        private static readonly Dictionary<string, TextBox> pendingNotes = new Dictionary<string, TextBox>();
        private static DispatcherTimer autoSaveTimer;

        private static readonly ControlTemplate NoteTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"
            <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                             xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                             TargetType='{x:Type TextBox}'>
                <Grid>
                    <Border x:Name='ReadingSurface' IsHitTestVisible='False' SnapsToDevicePixels='True'/>
                    <Border x:Name='EditorSurface' Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}'
                            BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='3'
                            SnapsToDevicePixels='True'>
                        <Grid>
                            <ScrollViewer x:Name='PART_ContentHost' Focusable='False'/>
                            <Decorator x:Name='MarkdownHost'/>
                        </Grid>
                    </Border>
                </Grid>
            </ControlTemplate>");

		#region Note Content Creation - Used by: Framemanager.CreateFrame()

		/// <summary>
		/// Creates the note content area (TextBox) for Note frames
		/// Used by: Framemanager.CreateFrame() when ItemsType == "Note"
		/// Category: UI Creation
		/// </summary>
		/// <param name="frame">The frame data object</param>
		/// <param name="dockPanel">The parent DockPanel to add content to</param>
        /// <param name="owner">The frame window that owns the note</param>
		/// <returns>The created TextBox for note content</returns>
		public static TextBox CreateNoteContent(dynamic frame, DockPanel dockPanel, Window owner)
        {
            string noteContent = GetSafeNoteProperty(frame, "NoteContent", "");
            try
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Notes,
                    $"Creating note content for frame '{frame.Title}'");

                TextBox noteTextBox = new TextBox
                {
                    Text = noteContent,
                    AcceptsReturn = true,
                    AcceptsTab = true,
                    Template = NoteTemplate,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8),
                    VerticalScrollBarVisibility = SettingsManager.DisableFrameScrollbars
                        ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                    Cursor = Cursors.IBeam
                };

                // Add to DockPanel (fills remaining space after title)
                dockPanel.Children.Add(noteTextBox);
                try
                {
                    ApplyTextFormat((object)frame, noteTextBox);
                    SetupNoteEditingBehavior(noteTextBox, frame, owner);
                }
                catch
                {
                    dockPanel.Children.Remove(noteTextBox);
                    throw;
                }

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                    $"Successfully created note content for frame '{frame.Title}' with {noteContent.Length} characters");

                return noteTextBox;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error creating note content: {ex.Message}");

                // Return a basic TextBox as fallback - but make it functional
                var fallbackTextBox = new TextBox
                {
                    Text = noteContent,
                    AcceptsReturn = true,
                    AcceptsTab = true,
                    Background = Brushes.White,
                    Foreground = Brushes.Black,
                    Margin = Framemanager.ContentInset,
                    Padding = new Thickness(8)
                };

                // Add to DockPanel
                dockPanel.Children.Add(fallbackTextBox);

                SetupNoteEditingBehavior(fallbackTextBox, frame, owner);

                return fallbackTextBox;
            }
        }


		/// <summary>
		/// Safely gets Note frame properties with fallback values
		/// </summary>
		public static string GetSafeNoteProperty(dynamic frame, string propertyName, string fallbackValue)
        {
            try
            {
                // Method 1: Direct property access
                try
                {
                    var value = frame.GetType().GetProperty(propertyName)?.GetValue(frame);
                    if (value != null) return value.ToString();
                }
                catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }

                // Method 2: Dictionary access  
                try
                {
                    var frameDict = frame as IDictionary<string, object>;
                    if (frameDict != null && frameDict.ContainsKey(propertyName))
                    {
                        var value = frameDict[propertyName]?.ToString();
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Notes,
                            $"GetSafeNoteProperty: Found {propertyName} = '{value}' in dictionary");
                        return value ?? fallbackValue;
                    }
                }
                catch { }

				// Method 3: JObject access (for JSON loaded frames)
				try
				{
                    var jObject = frame as Newtonsoft.Json.Linq.JObject;
                    if (jObject != null && jObject.ContainsKey(propertyName))
                    {
                        var value = jObject[propertyName]?.ToString();
                        LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Notes,
                            $"GetSafeNoteProperty: Found {propertyName} = '{value}' in JObject");
                        return value ?? fallbackValue;
                    }
                }
                catch { }

                return fallbackValue;
            }
            catch
            {
                return fallbackValue;
            }
        }
        #endregion

        #region Note Editing and Autosave

        private static void SetupNoteEditingBehavior(TextBox noteTextBox, dynamic frame, Window owner)
        {
            string frameId = frame.Id?.ToString();
            noteAppearances.TryGetValue(noteTextBox, out var appearance);

            noteTextBox.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (appearance?.IsMarkdownReading == true)
                {
                    if (appearance.IsReadingScrollbar() || NoteMarkdown.IsLinkSource(e.OriginalSource)) return;
                    EditMarkdownSource(noteTextBox);
                    e.Handled = true;
                }
                else
                    appearance?.Edit();
            };
            noteTextBox.PreviewKeyDown += (_, e) =>
            {
                if (appearance?.IsMarkdownReading == true && e.Key is not (Key.Apps or Key.F10 or Key.Tab or Key.Escape) &&
                    (e.Key != Key.Enter || !NoteMarkdown.IsLinkSource(e.OriginalSource)))
                    appearance.Edit();
            };
            noteTextBox.PreviewMouseWheel += (_, e) =>
            {
                if (appearance?.ScrollMarkdown(e.Delta) == true) e.Handled = true;
            };
            noteTextBox.PreviewTextInput += (s, e) => appearance?.Edit();
            owner.Closed += (s, e) => appearance?.Stop();

            if (autoSaveTimer == null)
            {
                autoSaveTimer = new DispatcherTimer(DispatcherPriority.Background, owner.Dispatcher)
                {
                    Interval = TimeSpan.FromSeconds(1)
                };
                autoSaveTimer.Tick += (s, e) => TryFlushPendingNotes();
            }

            noteTextBox.TextChanged += (s, e) =>
            {
                if (applyingSavedText)
                {
                    appearance?.RefreshMarkdown();
                    return;
                }
                if (string.IsNullOrEmpty(frameId)) return;

                appearance?.Edit();
                if (UsageStatistics.Collect && noteTextBox.IsKeyboardFocusWithin)
                    UsageStatistics.RecordFrame(ProfileManager.CurrentProfileName, frameId, "Note");
                pendingNotes[frameId] = noteTextBox;
                // Keep the first tick scheduled during continuous typing.
                autoSaveTimer.Start();
            };

            noteTextBox.GotFocus += (s, e) =>
            {
                // Closing the Markdown menu restores focus to its editor. Keep an explicit
                // preview visible until the user actually clicks or types in the note.
                if (appearance?.IsMarkdownReading != true) appearance?.Edit();
                var liveFrame = Framemanager.GetFrameData().FirstOrDefault(f => f.Id?.ToString() == frameId) ?? frame;
                RefreshNoteVisuals(liveFrame, noteTextBox);
                if (owner is NonActivatingWindow window)
                    window.EnableFocusPrevention(false);
            };

            noteTextBox.LostFocus += (s, e) =>
            {
                var liveFrame = Framemanager.GetFrameData().FirstOrDefault(f => f.Id?.ToString() == frameId) ?? frame;
                RefreshNoteVisuals(liveFrame, noteTextBox);
                if (owner is NonActivatingWindow window)
                    window.EnableFocusPrevention(true);
            };

            noteTextBox.LostKeyboardFocus += (s, e) => FlushNoteIfPending();
            owner.Deactivated += (s, e) => FlushNoteIfPending();
            noteTextBox.IsVisibleChanged += (s, e) =>
            {
                if (!noteTextBox.IsVisible)
                {
                    appearance?.Stop();
                    FlushNoteIfPending();
                }
            };
            owner.Closing += (s, e) =>
            {
                if (pendingNotes.ContainsKey(frameId) && !TryFlushPendingNotes(showError: true))
                    e.Cancel = true;
            };

            void FlushNoteIfPending()
            {
                if (pendingNotes.ContainsKey(frameId))
                    TryFlushPendingNotes();
            }

            noteTextBox.ToolTip = Strings.NoteClickEdit;
        }

        private static bool applyingSavedText;

        internal static TextBox? FindEditor(string id)
        {
            var window = Application.Current.Windows.OfType<NonActivatingWindow>()
                .FirstOrDefault(frame => frame.Tag?.ToString() == id);
            return (window?.Content as Border)?.Child is DockPanel host
                ? host.Children.OfType<TextBox>().FirstOrDefault()
                : null;
        }

        internal static void ApplySavedText(TextBox? editor, string text)
        {
            if (editor == null) return;
            applyingSavedText = true;
            try { editor.Text = text; }
            finally { applyingSavedText = false; }
        }

        internal static bool TryFlushPendingNotes(bool showError = false)
        {
            if (pendingNotes.Count == 0) return true;

            try
            {
                foreach (dynamic frame in Framemanager.GetFrameData())
                {
                    string id = frame.Id?.ToString();
                    if (id != null && pendingNotes.TryGetValue(id, out var editor))
                    {
                        if (frame is JObject json)
                            json["NoteContent"] = editor.Text;
                        else
                            ((IDictionary<string, object>)frame)["NoteContent"] = editor.Text;
                    }
                }

                // SaveFrameData atomically replaces frames.json. Keep the editors pending until it succeeds.
                FrameDataManager.SaveFrameData();
                foreach (var editor in pendingNotes.Values)
                    editor.ToolTip = Strings.NoteClickEdit;

                pendingNotes.Clear();
                autoSaveTimer.Stop();
                autoSaveTimer.Interval = TimeSpan.FromSeconds(1);
                return true;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error autosaving notes: {ex.Message}");
                string message = Strings.Get("MsgSaveChangesFailed", ex.Message);
                foreach (var editor in pendingNotes.Values)
                    editor.ToolTip = message;
                autoSaveTimer.Interval = TimeSpan.FromSeconds(3);
                if (showError)
                    MessageBox.Show(message, Strings.DlgSaveError, MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }
		#endregion

		#region Context Menu Creation - Used by: Framemanager context menu logic

		/// <summary>
		/// Creates Note frame specific context menu items
		/// Used by: Framemanager context menu creation for Note frames
		/// Category: UI Context Menu
		/// </summary>
		public static void AddNoteContextMenuItems(ContextMenu menu, dynamic frame, TextBox noteTextBox)
        {
            try
            {
                
            

 

                // Text Format form (new unified approach)
                MenuItem textFormatFormItem = new MenuItem { Header = Strings.NoteTextFormat };
                textFormatFormItem.Click += (s, e) =>
                {
                    try
                    {
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                            $"Opening Text Format form for frame '{frame.Title}'");
                        TextFormatFormManager.ShowTextFormatForm(frame, noteTextBox);
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                            $"Error opening Text Format form: {ex.Message}");
                        MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgOpenTextFormatFailed", ex.Message), Strings.DlgFormError);
                    }
                };
                menu.Items.Add(textFormatFormItem);

                var alarmItem = new MenuItem { Header = Strings.Get("AlarmMenu") };
                alarmItem.Click += (_, _) =>
                {
                    if (Window.GetWindow(noteTextBox) is NonActivatingWindow owner && owner.Tag?.ToString() is { } id)
                        NoteAlarmWindow.Open(id, owner);
                };
                menu.Items.Add(alarmItem);
                menu.Items.Add(CreateMarkdownToggle(menu, noteTextBox));

                // A seperator to commnds to note-specific commands
                menu.Items.Add(new Separator());

                MenuItem copyAllItem = new MenuItem { Header = Strings.NoteCopyAll };
                copyAllItem.Click += (s, e) => CopyAllNoteText(noteTextBox);
                menu.Items.Add(copyAllItem);

                MenuItem clearAllItem = new MenuItem { Header = Strings.NoteClearAll };
                clearAllItem.Click += (s, e) => ClearAllNoteText(frame, noteTextBox);
                menu.Items.Add(clearAllItem);

           //     textOpsMenu.Items.Add(new Separator());

                MenuItem wordWrapItem = new MenuItem
                {
                    Header = GetWordWrapMenuText(frame.WordWrap?.ToString())
                };
                wordWrapItem.Click += (s, e) => ToggleWordWrap(frame, noteTextBox);
         //       textOpsMenu.Items.Add(wordWrapItem);

                MenuItem spellCheckItem = new MenuItem
                {
                    Header = GetSpellCheckMenuText(frame.SpellCheck?.ToString())
                };
                spellCheckItem.Click += (s, e) => ToggleSpellCheck(frame, noteTextBox);
             //   textOpsMenu.Items.Add(spellCheckItem);

             //   menu.Items.Add(textOpsMenu);

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Notes,
					"Added Note frame context menu items");

                // Keep existing individual submenu for backwards compatibility



            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error creating note context menu: {ex.Message}");
            }
        }
        #endregion


        #region Text Formatting Methods - Used by: Context menu actions

        /// <summary>
        /// Changes the font size of the note content
        /// </summary>
        private static void ChangeNoteFontSize(dynamic frame, TextBox noteTextBox, string size)
        {
            try
            {
                double fontSize = GetNoteFontSizeValue(size);
                noteTextBox.FontSize = fontSize;

				// Save to frame data
				string frameId = frame.Id?.ToString();
                if (!string.IsNullOrEmpty(frameId))
                {
                    Framemanager.UpdateFrameProperty(frame, "NoteFontSize", size,
                        $"Changed font size to {size}");
                }

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                    $"Changed note font size to {size} for frame '{frame.Title}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error changing font size: {ex.Message}");
            }
        }

        /// <summary>
        /// Changes the font family of the note content
        /// </summary>
        private static void ChangeNoteFontFamily(dynamic frame, TextBox noteTextBox, string family)
        {
            try
            {
                noteTextBox.FontFamily = new FontFamily(family);

				// Save to frame data
				string frameId = frame.Id?.ToString();
                if (!string.IsNullOrEmpty(frameId))
                {
                    Framemanager.UpdateFrameProperty(frame, "NoteFontFamily", family,
                        $"Changed font family to {family}");
                }

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                    $"Changed note font family to {family} for frame '{frame.Title}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error changing font family: {ex.Message}");
            }
        }

		/// <summary>
		/// Changes the text color of the note content (uses frame TextColor property)
		/// </summary>
		private static void ChangeNoteTextColor(dynamic frame, TextBox noteTextBox, string colorName)
        {
            try
            {
				// Update the frame TextColor property (same as icons use)
				string frameId = frame.Id?.ToString();
                if (!string.IsNullOrEmpty(frameId))
                {
                    Framemanager.UpdateFrameProperty(frame, "TextColor", colorName,
                        $"Changed text color to {colorName}");
                }

                RefreshNoteVisuals(frame, noteTextBox, colorName ?? "Default");

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                    $"Changed note text color to {colorName} for frame '{frame.Title}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error changing text color: {ex.Message}");
            }
        }

        /// <summary>
        /// Copies all text from the note to clipboard
        /// </summary>
        private static void CopyAllNoteText(TextBox noteTextBox)
        {
            try
            {
                if (!string.IsNullOrEmpty(noteTextBox.Text))
                {
                    Clipboard.SetText(noteTextBox.Text);
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                        "Copied all note text to clipboard");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error copying note text: {ex.Message}");
            }
        }

        /// <summary>
        /// Clears all text from the note
        /// </summary>
        private static void ClearAllNoteText(dynamic frame, TextBox noteTextBox)
        {
            try
            {
                if (MessageBox.Show(Strings.MsgClearNoteConfirm,
                    Strings.DlgClearNote, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    noteTextBox.Text = "";
                    TryFlushPendingNotes(showError: true);

                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                        $"Cleared all text from note frame '{frame.Title}'");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error clearing note text: {ex.Message}");
            }
        }

        /// <summary>
        /// Toggles word wrap setting for the note
        /// </summary>
        private static void ToggleWordWrap(dynamic frame, TextBox noteTextBox)
        {
            try
            {
                bool currentWrap = noteTextBox.TextWrapping == TextWrapping.Wrap;
                bool newWrap = !currentWrap;

                noteTextBox.TextWrapping = newWrap ? TextWrapping.Wrap : TextWrapping.NoWrap;

				// Save to frame data
				string frameId = frame.Id?.ToString();
                if (!string.IsNullOrEmpty(frameId))
                {
                    Framemanager.UpdateFrameProperty(frame, "WordWrap", newWrap.ToString().ToLower(),
                        $"Toggled word wrap to {newWrap}");
                }

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                    $"Toggled word wrap to {newWrap} for frame '{frame.Title}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error toggling word wrap: {ex.Message}");
            }
        }

        /// <summary>
        /// Toggles spell check setting for the note
        /// </summary>
        private static void ToggleSpellCheck(dynamic frame, TextBox noteTextBox)
        {
            try
            {
                bool currentSpellCheck = noteTextBox.SpellCheck.IsEnabled;
                bool newSpellCheck = !currentSpellCheck;

                noteTextBox.SpellCheck.IsEnabled = newSpellCheck;

				// Save to frame data
				string frameId = frame.Id?.ToString();
                if (!string.IsNullOrEmpty(frameId))
                {
                    Framemanager.UpdateFrameProperty(frame, "SpellCheck", newSpellCheck.ToString().ToLower(),
                        $"Toggled spell check to {newSpellCheck}");
                }

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.Notes,
                    $"Toggled spell check to {newSpellCheck} for frame '{frame.Title}'");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error toggling spell check: {ex.Message}");
            }
        }
        #endregion

        #region Helper Methods - Internal formatting and utility functions

        /// <summary>
        /// Gets TextWrapping enum from string value
        /// </summary>
        private static TextWrapping GetTextWrapping(string wordWrap)
        {
            return wordWrap?.ToLower() == "false" ? TextWrapping.NoWrap : TextWrapping.Wrap;
        }

        /// <summary>
        /// Calculates contrast ratio between two colors (WCAG standard)
        /// </summary>
        private static double CalculateContrastRatio(Color foreground, Color background)
        {
            double fgLuminance = GetRelativeLuminance(foreground);
            double bgLuminance = GetRelativeLuminance(background);

            double lighter = Math.Max(fgLuminance, bgLuminance);
            double darker = Math.Min(fgLuminance, bgLuminance);

            return (lighter + 0.05) / (darker + 0.05);
        }

        /// <summary>
        /// Gets relative luminance of a color (WCAG standard)
        /// </summary>
        private static double GetRelativeLuminance(Color color)
        {
            double r = color.R / 255.0;
            double g = color.G / 255.0;
            double b = color.B / 255.0;

            r = r <= 0.03928 ? r / 12.92 : Math.Pow((r + 0.055) / 1.055, 2.4);
            g = g <= 0.03928 ? g / 12.92 : Math.Pow((g + 0.055) / 1.055, 2.4);
            b = b <= 0.03928 ? b / 12.92 : Math.Pow((b + 0.055) / 1.055, 2.4);

            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }



        /// <summary>
        /// Gets font size value from string
        /// </summary>
        private static double GetNoteFontSize(string fontSize)
        {
            double result;
            switch (fontSize?.ToLower())
            {
                case "small": return 11;
                case "large": return 16;
                case "extra large": return 20;
                default: return 14; // Medium

                    LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Notes,
        $"GetNoteFontSize: '{fontSize}' -> {result}");
                    return result;

            }
        }

        /// <summary>
        /// Gets font size value for setting changes
        /// </summary>
        public static double GetNoteFontSizeValue(string size)
        {
            return GetNoteFontSize(size);
        }

        /// <summary>
        /// Gets FontFamily from string
        /// </summary>
        private static FontFamily GetNoteFontFamily(string fontFamily)
        {
            try
            {
                return new FontFamily(string.IsNullOrWhiteSpace(fontFamily) ? "Segoe UI" : fontFamily);
            }
            catch
            {
                return new FontFamily("Segoe UI"); // Fallback
            }
        }

        internal static void ApplyTextFormat(object frame, TextBox editor)
        {
            editor.FontSize = GetNoteFontSize(GetSafeNoteProperty(frame, "NoteFontSize", "Medium"));
            editor.FontFamily = GetNoteFontFamily(GetSafeNoteProperty(frame, "NoteFontFamily", "Segoe UI"));
            editor.TextWrapping = GetTextWrapping(GetSafeNoteProperty(frame, "WordWrap", "true"));
            editor.SpellCheck.IsEnabled = !string.Equals(
                GetSafeNoteProperty(frame, "SpellCheck", "true"), "false", StringComparison.OrdinalIgnoreCase);
            RefreshNoteVisuals(frame, editor);
        }

        public static void RefreshNoteVisuals(dynamic frame, TextBox noteTextBox)
        {
            RefreshNoteVisuals(frame, noteTextBox, GetSafeNoteProperty(frame, "TextColor", "Default"));
        }

        internal static void RefreshNoteVisuals(dynamic frame, TextBox noteTextBox, string textColorName)
        {
            if (noteTextBox == null) return;

            string customColor = GetSafeNoteProperty(frame, "CustomColor", null);
            Color theme = Utility.GetFrameThemeColor(customColor);
            if (theme.A == 0)
                theme = Utility.GetColorFromName("Gray");
            Color preferred = string.IsNullOrWhiteSpace(textColorName) ||
                string.Equals(textColorName, "Default", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(textColorName, "null", StringComparison.OrdinalIgnoreCase)
                ? Colors.Transparent : Utility.GetColorFromName(textColorName);

            var appearance = noteAppearances.GetValue(noteTextBox, editor => new NoteAppearance(editor));
            appearance.SetPalette(theme, preferred);
            appearance.SetMarkdown(IsMarkdown((object)frame));
        }

        private static Color Blend(Color background, Color tint, double amount)
        {
            return Color.FromRgb(
                (byte)Math.Round(background.R + (tint.R - background.R) * amount),
                (byte)Math.Round(background.G + (tint.G - background.G) * amount),
                (byte)Math.Round(background.B + (tint.B - background.B) * amount));
        }

        /// <summary>
        /// Gets word wrap menu text based on current state
        /// </summary>
        private static string GetWordWrapMenuText(string currentState)
        {
            bool isEnabled = currentState?.ToLower() != "false";
            return isEnabled ? "✓ Word Wrap" : "Word Wrap";
        }

        /// <summary>
        /// Gets spell check menu text based on current state
        /// </summary>
        private static string GetSpellCheckMenuText(string currentState)
        {
            bool isEnabled = currentState?.ToLower() != "false";
            return isEnabled ? "✓ Spell Check" : "Spell Check";
        }
		#endregion

		#region Note frame Validation - Used by: Data validation

		/// <summary>
		/// Validates if a frame is a Note type frame
		/// Used by: Various frame operations to check frame type
		/// Category: Validation
		/// </summary>
		public static bool IsnoteFrame(dynamic frame)
        {
            return frame?.ItemsType?.ToString() == "Note";
        }

		/// <summary>
		/// Gets default Note frame properties for new frame creation
			/// Category: Default Values
		/// </summary>
		public static void ApplyNoteDefaults(IDictionary<string, object> frameDict)
        {
            try
            {
                frameDict["NoteContent"] = "";
                frameDict[MarkdownProperty] = MarkdownMode;
                frameDict["NoteFontSize"] = "Medium";
                frameDict["NoteFontFamily"] = "Segoe UI";
                frameDict["WordWrap"] = "true";
                frameDict["SpellCheck"] = "true";

                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.Notes,
					"Applied default properties for Note frame");
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.Notes,
                    $"Error applying note defaults: {ex.Message}");
            }
        }
        #endregion
    }
}
