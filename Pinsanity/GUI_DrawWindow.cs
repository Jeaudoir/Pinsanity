// ============================================================================
// GUI_DrawWindow.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   All IMGUI draw code for the in-game settings window.
//   Declared as a partial class so this file compiles as part of GUI_GuiManager
//   with no change to the public surface.
//
// CONTENTS:
//   DrawWindowContents    - root draw callback passed to GUI.Window
//   DrawNavColumn         - left-side category nav buttons
//   DrawContentColumn     - right-side scrollable content area
//   DrawCategoryHeader    - category toggle + label row
//   DrawResizeHandle      - drag handle in the bottom-right corner
//   DrawModSettingsPanel  - Settings page (toggles + int fields + bulk buttons)
//   DrawSettingsToggle    - single toggle row with note
//   DrawSettingsIntField  - single int field row with note
//   DrawEntryRows         - three-line row per resource entry
//   HandleLabelFieldInput - focus tracking and edit-state lifecycle for label fields
//   DrawCustomToggle      - antialiased circle toggle (four texture states)
//   DrawDebugBorder       - optional debug border overlay
//   Cleanup               - destroys all owned textures
//
// ============================================================================

using UnityEngine;
using System.Linq;

namespace Pinsanity
{
    public partial class GUI_GuiManager
    {
        // ============================================================================
        // WINDOW CONTENT AND LAYOUT
        // ============================================================================

        private void DrawWindowContents(int windowId)
        {
            var cfg = BepInExPlugin.ConfigManager;

            // Title row
            GUILayout.BeginHorizontal();
            GUILayout.Label("Pinsanity:  Settings", _h1Style);
            GUILayout.EndHorizontal();

            GUILayout.Space(Layout.TitleSpacing);
            if (!BepInExPlugin.ConfigManager.ModEnabled)
                GUILayout.Label("Note: mod is TURNED OFF. Re-enable it in Settings", _h2WarningStyle);
            else
                GUILayout.Label("Turn resources on/off and customize labels. Changes save to the cfg file immediately.", _h2Style);
            GUILayout.Space(Layout.SubtitleSpacing);
            
            if (_errorMessage != null)
            {
                GUILayout.Label(_errorMessage, _h2WarningStyle);
                GUILayout.Space(Layout.RowSpacing);
            }

            // Two-column layout: nav left, content right
            GUILayout.BeginHorizontal();

            DrawNavColumn(cfg);
            DrawContentColumn(cfg);

            GUILayout.EndHorizontal();

            GUILayout.Space(Layout.PreCloseButtonSpacing);

            // Close button
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button($"Close  [{BepInExPlugin.ConfigManager.General.HotkeyString} or ESC]", _actionButtonStyle,
                GUILayout.Width(_windowRect.width * Layout.CloseButtonWidthFraction)))
            {
                DebugLogger.Trace("Close button clicked");
                ToggleWindow();
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            DrawResizeHandle();
        }

        // ============================================================================
        // NAV COLUMN
        // ============================================================================

        private void DrawNavColumn(ConfigManager cfg)
        {
            GUILayout.BeginVertical(GUILayout.Width(Layout.NavColumnWidth));

            foreach (var cat in cfg.Categories)
            {
                bool isSelected = cat.Id == _selectedCategoryId;
                GUIStyle style  = isSelected ? _navButtonActiveStyle : _navButtonStyle;

                // Dim the left-column nav button for a category when it's disabled
                Color prevNav = GUI.color;
                if (!cat.Enabled)
                    GUI.color = new Color(1f, 1f, 1f, Layout.DisabledOpacity);
                if (GUILayout.Button(cat.DefaultLabel, style,
                    GUILayout.Width(Layout.NavColumnWidth)))
                {
                    if (!isSelected)
                    {
                        DebugLogger.Trace($"Nav: selected category {cat.Id}");
                        CommitLabelEdit();
                        _settingsFieldBuffers.Clear();
                        GUI.FocusControl("");
                        _selectedCategoryId = cat.Id;
                        _resourceScroll      = Vector2.zero;
                    }
                }
                GUI.color = prevNav;
            }

            GUILayout.EndVertical();
        }

        // ============================================================================
        // CONTENT COLUMN
        // ============================================================================

        private void DrawContentColumn(ConfigManager cfg)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(Layout.ContentPaddingLeft);
            GUILayout.BeginVertical(GUILayout.Width(Layout.ContentColumnWidth - Layout.ContentPaddingLeft));

            var cat = cfg.FindCategory(_selectedCategoryId);
            if (cat == null)
            {
                // This should never be reached: Initialize() always selects the first
                // category, and the only way to change _selectedCategoryId is via the
                // nav column which only sets valid ids.
                // If it does fire, it's a programmer error.
                DebugLogger.Error($"DrawContentColumn: unknown category id '{_selectedCategoryId}'. This is a bug. Quit and reload your game to recover. If this persists, please report it!");
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
                return;
            }

            if (cat.Id == Cat.ModSettings)
            {
                DrawModSettingsPanel(cfg);
            }
            else
            {
                // Category header with toggle: always full opacity
                DrawCategoryHeader(cat);

                // Dim everything below the header when category is disabled
                Color prevCat = GUI.color;
                if (!cat.Enabled)
                    GUI.color = new Color(1f, 1f, 1f, Layout.DisabledOpacity);

                // Scrollable entry list
                _resourceScroll = GUILayout.BeginScrollView(_resourceScroll);

                // Category note (if present)
                if (!string.IsNullOrEmpty(cat.Note))
                {
                    GUILayout.Space(Layout.RowSpacing);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(cat.Note, _noteStyle);
                    GUILayout.EndHorizontal();
                    GUILayout.Space(Layout.RowSpacing);
                }

                // Category action buttons (top of scroll)
                GUILayout.Space(Layout.RowSpacing);
                GUILayout.BeginHorizontal();
                float catBtnWidth = Layout.BodyFontSize * Layout.CategoryButtonWidthMultiplier;

                if (GUILayout.Button("All On", _actionButtonStyle, GUILayout.Width(catBtnWidth)))
                    ApplyToEntries(cat.Entries, $"All On: {cat.Id}", e => e.Enabled = true, cfg);

                GUILayout.Space(Layout.BodyFontSize * Layout.EntryGapMultiplier);

                if (GUILayout.Button("All Off", _actionButtonStyle, GUILayout.Width(catBtnWidth)))
                    ApplyToEntries(cat.Entries, $"All Off: {cat.Id}", e => e.Enabled = false, cfg);

                GUILayout.Space(Layout.BodyFontSize * Layout.EntryGapMultiplier);

                if (GUILayout.Button("Reset Labels", _actionButtonStyle, GUILayout.Width(catBtnWidth)))
                    ApplyToEntries(cat.Entries, $"Reset Labels: {cat.Id}", e => e.UserLabel = e.DefaultLabel, cfg);

                GUILayout.EndHorizontal();
                GUILayout.Space(Layout.CategorySpacing);

                // Entry list
                foreach (var entry in cat.Entries)
                    DrawEntryRows(entry, cfg);

                GUILayout.EndScrollView();
                GUI.color = prevCat;
            }

            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        // ============================================================================
        // CATEGORY HEADER
        // ============================================================================

        private void DrawCategoryHeader(ConfigManager.ResourceCategory cat)
        {
            float gap       = Layout.BodyFontSize * Layout.EntryGapMultiplier;
            float rowHeight = Mathf.Max(Layout.ToggleSize, Layout.H3FontSize + Layout.RowHeightPadding);
            GUILayout.BeginHorizontal(GUILayout.Height(rowHeight));
            DrawCustomToggle(cat.Enabled, val =>
            {
                DebugLogger.DebugMessage($"Category toggle: {cat.Id} = {val}");
                SetCategoryEnabled(cat, val, BepInExPlugin.ConfigManager);
            });
            GUILayout.Space(gap);
            GUILayout.Label(cat.DefaultLabel, _h3Style);
            GUILayout.EndHorizontal();
            GUILayout.Space(Layout.CategorySpacing);
        }

        // ============================================================================
        // RESIZE HANDLE
        // ============================================================================

        private void DrawResizeHandle()
        {
            float sz     = Layout.ResizeHandleSize;
            Rect  handle = new Rect(
                _windowRect.width  - sz - Layout.ResizeHandleInset,
                _windowRect.height - sz - Layout.ResizeHandleInset,
                sz, sz);

            bool hover = false;
            if (Event.current.type == EventType.Repaint)
                hover = handle.Contains(Event.current.mousePosition);

            Color prev = GUI.color;
            if (hover)
            {
                GUI.color = Layout.ResizeHandleHoverColor;
                GUI.DrawTexture(handle, Texture2D.whiteTexture);
            }

            GUI.color = hover ? Layout.ResizeHandleTextHover : Layout.ResizeHandleTextNormal;
            GUI.DrawTexture(handle, _texResizeGrip, ScaleMode.ScaleToFit);

            GUI.color = prev;

            if (Event.current.type == EventType.MouseDown &&
                handle.Contains(Event.current.mousePosition) &&
                !_isResizing)
            {
                _isResizing          = true;
                _resizeStartMouse  = new Vector2(
                    Input.mousePosition.x,
                    Screen.height - Input.mousePosition.y);
                _resizeStartHeight = _windowRect.height;
                Event.current.Use();
                DebugLogger.Trace("Resize started");
            }
        }
        
        // ============================================================================
        // SEPARATOR
        // ============================================================================

        private void DrawSeparator()
        {
            GUILayout.Space(Layout.SeparatorPadding);
            Color prev = GUI.color;
            GUI.color  = Layout.SeparatorColor;
            GUI.DrawTexture(
                new Rect(0, GUILayoutUtility.GetLastRect().yMax, Layout.WindowWidth - (Layout.WindowPadding * 2) + Layout.SeparatorWidthOffset, 1),
                Texture2D.whiteTexture);
            GUI.color = prev;
            GUILayout.Space(Layout.SeparatorPadding);
        }

        // ============================================================================
        // MOD SETTINGS PANEL
        // ============================================================================

        private void DrawModSettingsPanel(ConfigManager cfg)
        {
            _resourceScroll = GUILayout.BeginScrollView(_resourceScroll);

            GUILayout.Space(Layout.RowSpacing);

            DrawSettingsToggle("Enabled",
                cfg.General.Enabled, Layout.NoteSettingsEnabled,
                val =>
                {
                    cfg.General.Enabled = val;
                    if (val)
                    {
                        BepInExPlugin.Scanner.Initialize();
                        BepInExPlugin.ResetScanTimer();
                    }
                    else
                    {
                        BepInExPlugin.ClearAllResourcePins();
                    }
                    cfg.SaveConfig();
                });

            DrawSettingsToggle("Show Labels",
                cfg.General.ShowLabels, Layout.NoteSettingsShowLabels,
                val => { cfg.General.ShowLabels = val; _isRebuildPending = true; cfg.SaveConfig(); });

            DrawSettingsIntField("Scan Radius",
                cfg.General.ScanRadius, Layout.NoteSettingsScanRadius,
                val =>
                {
                    cfg.General.ScanRadius = (int)Mathf.Clamp(val, ConfigManager.MIN_SCAN_RADIUS, ConfigManager.MAX_SCAN_RADIUS);
                    DebugLogger.DebugMessage($"ScanRadius set to {cfg.General.ScanRadius} (input was {val})");
                    cfg.SaveConfig();
                });

            DrawSettingsIntField("Scan Interval",
                cfg.General.ScanInterval, Layout.NoteSettingsScanInterval,
                val =>
                {
                    cfg.General.ScanInterval = (int)Mathf.Clamp(val, ConfigManager.MIN_SCAN_INTERVAL_MS, ConfigManager.MAX_SCAN_INTERVAL_MS);
                    DebugLogger.DebugMessage($"ScanInterval set to {cfg.General.ScanInterval} (input was {val})");
                    cfg.SaveConfig();
                });

            DrawSeparator();

            // All Items
            GUILayout.Label("All Items", _bodyStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("On",    _actionButtonStyle)) EnableAllItems(cfg);
            GUILayout.Space(Layout.BodyFontSize * Layout.EntryGapMultiplier);
            if (GUILayout.Button("Off",   _actionButtonStyle)) DisableAllItems(cfg);
            GUILayout.Space(Layout.BodyFontSize * Layout.EntryGapMultiplier);
            if (GUILayout.Button("Reset", _actionButtonStyle)) ResetAllItems(cfg);
            GUILayout.EndHorizontal();
            GUILayout.Label(Layout.NoteSettingsAllItems, _noteStyle);

            GUILayout.Space(Layout.RowSpacing * Layout.SectionBreakSpacingMultiplier);

            // All Categories
            GUILayout.Label("All Categories", _bodyStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("On (Default)", _actionButtonStyle)) EnableAllCategories(cfg);
            GUILayout.Space(Layout.BodyFontSize * Layout.EntryGapMultiplier);
            if (GUILayout.Button("Off",          _actionButtonStyle)) DisableAllCategories(cfg);
            GUILayout.EndHorizontal();
            GUILayout.Label(Layout.NoteSettingsAllCategories, _noteStyle);

            GUILayout.Space(Layout.RowSpacing * Layout.SectionBreakSpacingMultiplier);

            // All Labels
            GUILayout.Label("All Labels", _bodyStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Clear All", _actionButtonStyle)) ClearAllLabels(cfg);
            GUILayout.Space(Layout.BodyFontSize * Layout.EntryGapMultiplier);
            if (GUILayout.Button("Reset All", _actionButtonStyle)) ResetAllLabels(cfg);
            GUILayout.EndHorizontal();
            GUILayout.Label(Layout.NoteSettingsAllLabels, _noteStyle);

            GUILayout.Space(Layout.RowSpacing * Layout.SectionBreakSpacingMultiplier);

            // Reset Everything
            if (GUILayout.Button("Reset Everything", _actionButtonStyle))
                ResetEverything(cfg);
            GUILayout.Label(Layout.NoteSettingsResetEverything, _noteStyle);

            DrawSeparator();

            DrawSettingsToggle("Benchmarking",
                cfg.General.IsBenchmark, Layout.NoteSettingsIsBenchmark,
                val => { cfg.General.IsBenchmark = val; cfg.SaveConfig(); });

            DrawSettingsToggle("Debug Logging",
                cfg.General.IsDebug, Layout.NoteSettingsIsDebug,
                val => { cfg.General.IsDebug = val; cfg.SaveConfig(); });

            // Trace dimmed when IsDebug is off
            Color prevColor = GUI.color;
            if (!cfg.General.IsDebug)
                GUI.color = new Color(1f, 1f, 1f, Layout.DisabledOpacity);
            DrawSettingsToggle("Trace Logging",
                cfg.General.IsTrace, Layout.NoteSettingsIsTrace,
                val => { cfg.General.IsTrace = val; cfg.SaveConfig(); });
            GUI.color = prevColor;

            GUILayout.EndScrollView();
        }

        private void DrawSettingsToggle(string label, bool current, string note, System.Action<bool> onChange)
        {
            float gap       = Layout.BodyFontSize * Layout.EntryGapMultiplier;
            float rowHeight = Mathf.Max(Layout.ToggleSize, Layout.BodyFontSize + Layout.RowHeightPadding);

            GUILayout.BeginVertical();
            GUILayout.Space(Layout.RowSpacing);

            GUILayout.BeginHorizontal(GUILayout.Height(rowHeight));
            DrawCustomToggle(current, onChange);
            GUILayout.Space(gap);
            GUILayout.Label(label, _bodyStyle);
            if (Layout.DebugBorders) DrawDebugBorder(GUILayoutUtility.GetLastRect(), Color.yellow);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Space(Layout.ToggleSize + gap + Layout.SettingsNotePaddingLeft);
            GUILayout.Label(note, _noteStyle);
            GUILayout.EndHorizontal();

            GUILayout.Space(Layout.RowSpacing);
            GUILayout.EndVertical();
        }

        private void DrawSettingsIntField(string label, int current, string note, System.Action<int> onChange)
        {
            float gap      = Layout.BodyFontSize * Layout.EntryGapMultiplier;
            float lblWidth = Layout.BodyFontSize * Layout.SettingsLabelWidthMultiplier;
            float fldWidth = Layout.BodyFontSize * Layout.SettingsFieldWidthMultiplier;
            string fieldId = Constants.GUI.SettingsFieldPrefix + label.Replace(" ", "");

            GUILayout.BeginVertical();
            GUILayout.Space(Layout.RowSpacing);

            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _bodyStyle, GUILayout.Width(lblWidth));
            if (Layout.DebugBorders) DrawDebugBorder(GUILayoutUtility.GetLastRect(), Color.red);
            GUILayout.Space(gap);

            bool hasBuffer = _settingsFieldBuffers.TryGetValue(fieldId, out string buffer);
            string display = hasBuffer ? buffer : current.ToString();

            GUI.SetNextControlName(fieldId);
            string newVal = GUILayout.TextField(display, _textFieldStyle, GUILayout.Width(fldWidth)); // No keystroke filtering; invalid input is rejected silently at commit
            if (Layout.DebugBorders) DrawDebugBorder(GUILayoutUtility.GetLastRect(), Color.cyan);

            bool fieldHasFocus = GUI.GetNameOfFocusedControl() == fieldId;

            if (newVal != display)
            {
                // User is typing: update the buffer
                _settingsFieldBuffers[fieldId] = newVal;
            }
            // Commit is gated on Repaint rather than a focus-loss event.
            // IMGUI doesn't guarantee a focus-loss event fires in the same
            // frame as a button click, so Repaint is a more reliable trigger
            // for catching the "field abandoned mid-edit" case.
            else if (hasBuffer && !fieldHasFocus && Event.current.type == EventType.Repaint)
            {
                // Field lost focus with a buffered value: commit it
                _settingsFieldBuffers.Remove(fieldId);
                if (int.TryParse(buffer, out int parsed))
                {
                    onChange(parsed);
                }
                else
                {
                    DebugLogger.DebugMessage($"Settings field rejected: {fieldId} could not parse '{buffer}'");
                }
            }

            GUILayout.EndHorizontal();

            // Note indent aligns with the left edge of the label above it
            GUILayout.BeginHorizontal();
            GUILayout.Label(note, _noteStyle);
            GUILayout.EndHorizontal();

            GUILayout.Space(Layout.RowSpacing);
            GUILayout.EndVertical();
        }

        // ============================================================================
        // ENTRY ROWS  (three lines per entry: toggle+label, label field, optional note)
        // ============================================================================

        private void DrawEntryRows(ConfigManager.ResourceEntry entry, ConfigManager cfg)
        {
            float gap          = Layout.BodyFontSize * Layout.EntryGapMultiplier;
            float resetWidth   = Layout.BodyFontSize * Layout.ResetButtonWidthMultiplier;
            float resetSpacing = resetWidth + gap;

            GUILayout.BeginVertical();
            GUILayout.Space(Layout.RowSpacing);

            // Line 1: [toggle] defaultLabel
            float rowHeight = Mathf.Max(Layout.ToggleSize, Layout.BodyFontSize + Layout.RowHeightPadding);
            GUILayout.BeginHorizontal(GUILayout.Height(rowHeight));
            GUILayout.Space(Layout.EntryIndent);

            DrawCustomToggle(entry.Enabled, val =>
            {
                DebugLogger.Trace($"Resource toggle: {entry.Id} = {val}");
                SetResourceEnabled(entry, val, cfg);
            });

            Color prevColor = GUI.color;
            if (!entry.Enabled) GUI.color = new Color(1f, 1f, 1f, Layout.DisabledOpacity);
            GUILayout.Space(gap);
            GUILayout.Label(entry.DefaultLabel, _bodyStyle);
            GUILayout.EndHorizontal();

            // Keep dimming active for label row and note, restore after
            if (entry.Enabled) prevColor = GUI.color;

            // Line 2: (indent) Label: [field] [Hide] [Reset]: omitted for read-only labels (dungeon loot)
            if (entry.LabelIsReadOnly)
            {
                if (!string.IsNullOrEmpty(entry.Note))
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Space(Layout.EntryIndent + Layout.ToggleSize + Layout.BodyFontSize * Layout.EntryGapMultiplier + Layout.LabelRowIndentOffset);
                    GUILayout.Label(entry.Note, _noteStyle);
                    GUILayout.EndHorizontal();
                }
                GUI.color = prevColor;
                GUILayout.Space(Layout.RowSpacing);
                GUILayout.EndVertical();
                return;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Space(Layout.EntryIndent + Layout.ToggleSize + gap + Layout.LabelRowIndentOffset);

            float labelPrefixWidth = _h4Style.CalcSize(_labelPrefixContent).x + gap;
            GUILayout.Label("Label:", _h4Style, GUILayout.Width(labelPrefixWidth));
            if (Layout.DebugBorders) DrawDebugBorder(GUILayoutUtility.GetLastRect(), Color.red);
            GUILayout.Space(gap + Layout.LabelFieldOffsetX);

            string controlName    = "LabelField_" + entry.Id;
            string focusedNow     = GUI.GetNameOfFocusedControl();
            GUI.SetNextControlName(controlName);

            string currentFieldValue = (_editingEntryId == entry.Id)
                ? _editingFieldValue
                : entry.UserLabel;

            // Show placeholder when label is empty, not being edited, and not focused
            bool isHidden = string.IsNullOrEmpty(entry.UserLabel) &&
                            !(_editingEntryId == entry.Id) &&
                            focusedNow != controlName;

            if (isHidden)
            {
                GUILayout.TextField(Constants.GUI.HiddenLabelPlaceholder, _hiddenPlaceholderStyle,
                    GUILayout.Width(Layout.LabelFieldWidth));
                if (Layout.DebugBorders) DrawDebugBorder(GUILayoutUtility.GetLastRect(), Color.cyan);
            }
            else
            {
                string newFieldValue = GUILayout.TextField(
                    currentFieldValue, _textFieldStyle,
                    GUILayout.Width(Layout.LabelFieldWidth));
                if (Layout.DebugBorders) DrawDebugBorder(GUILayoutUtility.GetLastRect(), Color.cyan);

                // Delegated to HandleLabelFieldInput(): must be called within OnGUI
                // since it reads GUI.GetNameOfFocusedControl() and Event.current.type.
                HandleLabelFieldInput(entry, controlName, currentFieldValue, newFieldValue, focusedNow);
            }

            GUILayout.Space(gap);

            // Hide button
            bool labelIsEmpty = string.IsNullOrEmpty(
                _editingEntryId == entry.Id ? _editingFieldValue : entry.UserLabel);
            GUI.enabled = !labelIsEmpty;
            if (GUILayout.Button("None", labelIsEmpty ? _hideActiveStyle : _actionButtonStyle,
                    GUILayout.Width(Layout.BodyFontSize * Layout.HideButtonWidthMultiplier)))
                {
                    DebugLogger.DebugMessage($"Label hidden: {entry.Id}");
                    _editingEntryId = null;
                    SetResourceLabel(entry, "", cfg);
                }

            GUI.enabled = true;

            GUILayout.Space(gap);

            // Reset button: only appears when changes exist
            bool showReset = entry.UserLabel != entry.DefaultLabel ||
                             (_editingEntryId == entry.Id && _editingFieldValue != entry.DefaultLabel);
            if (showReset)
            {
                if (GUILayout.Button("Reset", _actionButtonStyle, GUILayout.Width(resetWidth)))
                {
                    DebugLogger.DebugMessage($"Label reset: {entry.Id}");
                    _editingEntryId = null;
                    SetResourceLabel(entry, entry.DefaultLabel, cfg);
                }
            }
            else { GUILayout.Space(resetSpacing); }

            GUILayout.EndHorizontal();
            if (Layout.DebugBorders) DrawDebugBorder(GUILayoutUtility.GetLastRect(), Color.yellow);

            // Line 3: extra note below items (only if one exists in the present)
            if (!string.IsNullOrEmpty(entry.Note))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(Layout.EntryIndent + Layout.ToggleSize + gap + Layout.LabelRowIndentOffset);
                GUILayout.Label(entry.Note, _noteStyle);
                GUILayout.EndHorizontal();
            }

            GUI.color = prevColor;
            GUILayout.Space(Layout.RowSpacing);
            GUILayout.EndVertical();
        }

        /// <summary>
        /// Manages label field focus tracking and edit-state lifecycle for a single entry.
        /// Called directly within DrawEntryRows (and therefore within OnGUI) so that
        /// IMGUI state reads (GUI.GetNameOfFocusedControl() and Event.current.type)
        /// remain valid. Must not be deferred or called outside the draw pass.
        ///
        /// Responsibilities:
        ///   - Records when this field gains focus (_focusedLabelFieldId).
        ///   - Clears _focusedLabelFieldId when focus moves away.
        ///   - On value change: commits any prior edit, starts a new edit session.
        ///   - On focus loss while editing: commits the pending edit.
        ///
        /// </summary>
        private void HandleLabelFieldInput(ConfigManager.ResourceEntry entry, string controlName,
            string currentFieldValue, string newFieldValue, string focusedControl)
        {
            // Track focus gain
            if (focusedControl == controlName && _focusedLabelFieldId != controlName)
            {
                _focusedLabelFieldId = controlName;
                if (Event.current.type == EventType.Repaint)
                    DebugLogger.Trace($"Label field focused: {controlName}");
            }
            // Track focus loss
            else if (focusedControl != controlName && _focusedLabelFieldId == controlName)
            {
                _focusedLabelFieldId = null;
            }

            // Value changed: start or continue an edit session
            if (newFieldValue != currentFieldValue)
            {
                if (_editingEntryId != entry.Id) { CommitLabelEdit(); _editingEntryId = entry.Id; }
                _editingFieldValue = newFieldValue;
            }

            // Focus lost while editing: commit
            if (_editingEntryId == entry.Id &&
                focusedControl != controlName &&
                Event.current.type == EventType.Repaint)
                CommitLabelEdit();
        }

        // ============================================================================
        // TOGGLE GRAPHIC (antialiased circle, four texture states)
        // ============================================================================

        private void DrawCustomToggle(bool current, System.Action<bool> onChange)
        {
            float size = Layout.ToggleSize;

            Rect r = GUILayoutUtility.GetRect(size, size,
                         GUILayout.Width(size), GUILayout.Height(size));

            r.y += Layout.ToggleVerticalOffset;

            bool hover = r.Contains(Event.current.mousePosition);

            Texture2D tex = current
                ? (hover ? _texToggleOnHover  : _texToggleOn)
                : (hover ? _texToggleOffHover : _texToggleOff);

            GUI.DrawTexture(r, tex, ScaleMode.ScaleToFit);

            if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
            {
                DebugLogger.Trace($"Toggle clicked: {current} -> {!current}");
                onChange(!current);
                Event.current.Use();
            }
        }

        // ============================================================================
        // UGLY DEBUG BORDERS
        // ============================================================================

        private void DrawDebugBorder(Rect r, Color color)
        {
            if (!Layout.DebugBorders) return;
            Color prev = GUI.color;
            GUI.color  = color;
            float t    = Layout.DebugBorderThickness;
            GUI.DrawTexture(new Rect(r.x,           r.y,            r.width, t),        Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x,           r.y + r.height, r.width, t),        Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x,           r.y,            t,       r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x + r.width, r.y,            t,       r.height), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        // ============================================================================
        // RESOURCE CLEANUP
        // ============================================================================

        public void Cleanup()
        {
            _areStylesBuilt = false;
            if (_texToggleOn       != null) { Object.Destroy(_texToggleOn);       _texToggleOn       = null; }
            if (_texToggleOff      != null) { Object.Destroy(_texToggleOff);      _texToggleOff      = null; }
            if (_texToggleOnHover  != null) { Object.Destroy(_texToggleOnHover);  _texToggleOnHover  = null; }
            if (_texToggleOffHover != null) { Object.Destroy(_texToggleOffHover); _texToggleOffHover = null; }
            if (_texResizeGrip     != null) { Object.Destroy(_texResizeGrip);     _texResizeGrip     = null; }

            foreach (var t in _navTextures)
                if (t != null) Object.Destroy(t);
            _navTextures.Clear();
        }
    }
}
