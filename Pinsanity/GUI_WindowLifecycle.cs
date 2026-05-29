// ============================================================================
// GUI_WindowLifecycle.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Runtime lifecycle and config mutation for the in-game settings window.
//   Partial class: compiles as part of GUI_GuiManager alongside GUI_DrawWindow.cs
//   and GUI_StyleBuilder.cs. Config mutation helpers live here alongside the
//   lifecycle methods that call them: they're state changes, not draw code.
//
//   UnlockPlayerInput() locks the cursor. LockPlayerInput() releases it.
//   Not a typo: the names describe what's being done to the game's normal input
//   state, not to the player's ability to interact. It's intentional, but a
//   little counterintuitive.
//
// CONTENTS:
//   Update                    - hotkey, ESC, reopen-after-force-close, resize
//   OnGUI                     - skin setup, style init, overlay, GUI.Window call
//   ToggleWindow              - guard checks + orchestrator
//   OpenWindow                - window-open path (pause, lock, flags)
//   CloseWindow               - window-close path (commit, flush, rebuild, timestamps)
//   ForceCloseWindow          - error-state close with retry / permanent shutdown
//   PauseGame / UnpauseGame   - Valheim pause wrappers
//   LockPlayerInput / UnlockPlayerInput - cursor management
//   SetResourceEnabled         - sets entry enabled state, marks rebuild, saves
//   SetResourceLabel           - sets entry label, marks rebuild, saves
//   SetCategoryEnabled        - sets category enabled state, marks rebuild, saves
//   ApplyToEntries            - bulk action helper
//   CommitLabelEdit           - trims and saves the active label field edit
//   FlushSettingsFieldBuffers - commits buffered int fields on window close
//   FlushNumericSetting       - shared parse/clamp/apply helper
//   ...and a pile of bulk-action helpers (on, off, reset, etc.) at the bottom.
//
// ============================================================================

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Pinsanity
{
    public partial class GUI_GuiManager
    {

        // Unity calls Update() every frame; here we check for hotkey input and window resize.
        public void Update()
        {
            var hotkey = BepInExPlugin.ConfigManager.General.HotkeyCode;
            if (Input.GetKeyDown(hotkey))
            {
                DebugLogger.Trace($"{hotkey} pressed");
                ToggleWindow();
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_isWindowOpen)
                {
                    DebugLogger.DebugMessage("ESC pressed: closing window");
                    ToggleWindow(true);
                }
                else if (IsPostCloseEscSuppressing)
                {
                    float elapsed = (Time.realtimeSinceStartup - _windowEscCloseTime) * Constants.GUI.MsPerSecond;
                    DebugLogger.DebugMessage($"ESC suppressed: {elapsed:F0}ms since window close (suppression window: {Layout.PostCloseEscSuppressionMs}ms)");
                }
            }

            // Reopen after force-close (maximum of Layout.MaxForceCloseRetries attempts before giving up).
            // Reopen is deferred to Update() rather than called directly from ForceCloseWindow():
            // IMGUI needs a full frame gap between close and reopen to clear internal state cleanly.
            if (_isReopenPending)
            {
                _isReopenPending = false;
                _isWindowOpen    = true;
                PauseGame();
                LockPlayerInput();
                BepInExPlugin.ResetPatchSuppressionFlags();
                DebugLogger.Warning($"Window reopened after force-close (attempt {_forceCloseCount})");
            }

            if (_isResizing)
            {
                if (Input.GetMouseButton(0))
                {
                    float mouseY = Screen.height - Input.mousePosition.y;
                    float delta  = mouseY - _resizeStartMouse.y;
                    _windowRect.height = Mathf.Max(Layout.MinWindowHeight, _resizeStartHeight + delta);
                }
                else
                {
                    _isResizing = false;
                    DebugLogger.DebugMessage($"Window resized to height: {_windowRect.height:F0}");
                }
            }
        }

        // Unity calls OnGUI() every frame for GUI rendering; the following is skipped entirely when the window is closed.
        public void OnGUI()
        {
            if (_permanentErrorMsg != null)
            {
                GUIStyle errorStyle  = new GUIStyle(GUI.skin.label);
                errorStyle.fontSize  = Layout.PermanentErrorFontSize;
                errorStyle.fontStyle = FontStyle.Bold;
                errorStyle.normal.textColor = Color.red;
                GUI.Label(new Rect(
                    (Screen.width  - Layout.PermanentErrorWidth)  * 0.5f,
                    (Screen.height - Layout.PermanentErrorHeight) * 0.5f,
                    Layout.PermanentErrorWidth, Layout.PermanentErrorHeight),
                    _permanentErrorMsg, errorStyle);
                return;
            }

            if (!_isWindowOpen) return;

            try
            {
                var sm = BepInExPlugin.StyleManager;
                sm.EnsureSkinBuilt();

                if (sm.BuiltSkin == null)
                {
                    DebugLogger.Error("OnGUI: BuiltSkin is null after EnsureSkinBuilt(), skipping frame");
                    return;
                }
                GUI.skin = sm.BuiltSkin;

                if (!_areStylesBuilt)
                {
                    BuildDerivedStyles(sm.BuiltSkin);
                    _areStylesBuilt = true;
                }

                // Intercept Enter while editing a label field
                if (_editingEntryId != null &&
                    Event.current.type == EventType.KeyDown &&
                    (Event.current.keyCode == KeyCode.Return ||
                     Event.current.keyCode == KeyCode.KeypadEnter))
                {
                    DebugLogger.Trace("Enter pressed in label field: committing");
                    CommitLabelEdit();
                    Event.current.Use();
                }

                // Full-screen black overlay at configured opacity
                GUI.color = new Color(0f, 0f, 0f, Layout.OverlayOpacity);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white; // reset tint so subsequent drawing is unaffected

                GL.sRGBWrite = false;
                _windowRect = GUI.Window(Constants.GUI.WindowId, _windowRect, DrawWindowContents, "", _windowStyle);
                GL.sRGBWrite = true;
            }
            catch (System.Exception ex)
            {
                DebugLogger.Error("OnGUI exception, closing window to prevent log spam", ex);
                ForceCloseWindow();
            }
        }

        // ============================================================================
        // WINDOW TOGGLE
        // Guard checks that previously gated the open path remain in ToggleWindow
        // since they must run before _isWindowOpen is flipped.
        // ============================================================================

        /// <summary>
        /// Orchestrator: validates open guards, flips window state, and delegates
        /// to OpenWindow or CloseWindow.
        /// </summary>
        private void ToggleWindow(bool closedViaEsc = false)
        {
            if (_permanentErrorMsg != null) return;

            // Only allow opening while in-game (not from the main menu or character select screen)
            if (!_isWindowOpen && Game.instance == null)
            {
                DebugLogger.DebugMessage("Ignoring request for opening settings window (not in-game)");
                return;
            }

            // Don't allow opening while the ESC menu is open to prevent cursor and input conflicts
            if (!_isWindowOpen && Menu.IsActive())
            {
                DebugLogger.DebugMessage("Ignoring request for opening settings window (ESC menu is open)");
                return;
            }

            // Only allow opening once the player object is fully loaded; Game.instance
            // can be non-null during the loading screen transition before the player exists.
            if (!_isWindowOpen && Player.m_localPlayer == null)
            {
                DebugLogger.DebugMessage("Ignoring request for opening settings window (character not loaded)");
                return;
            }

            _isWindowOpen = !_isWindowOpen;

            // Delegates to OpenWindow() or CloseWindow() depending on current state
            if (_isWindowOpen) OpenWindow();
            else               CloseWindow(closedViaEsc);
        }

        /// <summary>
        /// Centers and opens the settings window, pauses the game, and locks player input.
        /// If pausing succeeds but locking throws, the catch block unpauses before bailing;
        /// order matters here to avoid leaving the game in a paused state with no way out.
        /// </summary>
        private void OpenWindow()
        {
            _hasWindowEverOpened = true;
            _windowRect.x     = (Screen.width - Layout.WindowWidth) * 0.5f;
            _windowRect.width = Layout.WindowWidth;

            // Only select the first category on first open; preserve the last
            // visited page across subsequent opens within the same session.
            if (_selectedCategoryId == null)
                _selectedCategoryId = BepInExPlugin.ConfigManager.Categories[0].Id; // index 0 is the default selected category on window open
            DebugLogger.DebugMessage($"Settings window OPENED, height: {_windowRect.height:F0}");
            _editingEntryId = null;

            try
            {
                PauseGame();
                LockPlayerInput();
            }
            catch (System.Exception ex)
            {
                DebugLogger.Error("ToggleWindow: exception during open, restoring state", ex);
                UnpauseGame();
                UnlockPlayerInput();
                _isWindowOpen = false;
                return;
            }

            // Reset patch suppression flags so each open/close cycle logs once.
            BepInExPlugin.ResetPatchSuppressionFlags();
        }

        /// <summary>
        /// Commits edits, flushes field buffers, conditionally rebuilds the scanner,
        /// resets the scan timer, saves window height, and records suppression timestamps.
        /// UnpauseGame/UnlockPlayerInput are in a finally block so they always fire.
        /// _windowCloseTime is recorded before _windowEscCloseTime: IsPostCloseEscSuppressing
        /// reads both, so stale values from a previous cycle must be overwritten in the right order.
        /// </summary>
        private void CloseWindow(bool closedViaEsc)
        {
            try
            {
                CommitLabelEdit();
                FlushSettingsFieldBuffers();
                _settingsFieldBuffers.Clear();
                DebugLogger.DebugMessage("Settings window CLOSED");
                if (_isRebuildPending)
                {
                    DebugLogger.DebugMessage("Pending rebuild: clearing pins, reinitializing scanner");
                    BepInExPlugin.ClearAllResourcePins();
                    BepInExPlugin.Scanner.Initialize();
                    _isRebuildPending = false;
                }
                BepInExPlugin.ResetScanTimer();
                var cfg = BepInExPlugin.ConfigManager;
                if (_windowRect.height != cfg.General.WindowHeight)
                {
                    cfg.General.WindowHeight = Mathf.RoundToInt(_windowRect.height);
                    cfg.SaveConfig();
                    DebugLogger.DebugMessage($"Window height saved: {_windowRect.height:F0}");
                }
                else
                {
                    DebugLogger.Trace("Window height unchanged, skipping save");
                }
                _errorMessage    = null;
                _forceCloseCount = 0;

                // Milliseconds to suppress map clicks after the settings window closes,
                // preventing the close button click from registering as a map pin placement.
                // Always record close time so IsPostCloseSuppressing never reads a stale
                // timestamp from a previous close cycle. The minimap check gates whether
                // suppression is actually active, not whether the timestamp is recorded.
                _windowCloseTime = Time.realtimeSinceStartup;
                if (Minimap.IsOpen())
                    DebugLogger.DebugMessage($"Window closed, map click suppression active for {Layout.PostCloseClickSuppressionMs}ms");

                // Milliseconds to suppress ESC key after the settings window closes,
                // preventing the close-by-ESC from also triggering Valheim's ESC handling.
                // Recorded after _windowCloseTime; order is significant.
                if (closedViaEsc)
                {
                    _windowEscCloseTime = Time.realtimeSinceStartup;
                    DebugLogger.DebugMessage($"Window closed, ESC suppression active for {Layout.PostCloseEscSuppressionMs}ms");
                }
            }
            finally
            {
                UnpauseGame();
                UnlockPlayerInput();
            }
        }

        // ============================================================================
        // FORCE CLOSE (when closing from an error state)
        // ============================================================================

        // Built with care, hopefully never actually used
        private void ForceCloseWindow()
        {
            try
            {
                CommitLabelEdit();
                FlushSettingsFieldBuffers();
                _settingsFieldBuffers.Clear();
                _editingEntryId = null;
            }
            finally
            {
                _isWindowOpen    = false;
                _windowCloseTime = Time.realtimeSinceStartup;
                UnpauseGame();
                UnlockPlayerInput();
            }

            _forceCloseCount++;
            DebugLogger.Warning($"ForceCloseWindow called (attempt {_forceCloseCount})");

            if (_forceCloseCount <= Layout.MaxForceCloseRetries)
            {
                _errorMessage    = $"Pinsanity: window was restarted after an internal error (#{_forceCloseCount}).";
                _isReopenPending = true;
            }
            else
            {
                _permanentErrorMsg = Layout.PermanentErrorMessage;
                DebugLogger.Error($"ForceCloseWindow: permanent shutdown after {Layout.MaxForceCloseRetries + 1} failures. Window disabled for this session; displaying big ugly error message");
            }
        }

        // ============================================================================
        // PAUSE / CURSOR
        // ============================================================================

        private void PauseGame()
        {
            if (Game.instance != null)
            {
                if (!Game.IsPaused())
                {
                    DebugLogger.Trace("Pausing game");
                    Game.Pause();
                    _weDidPause = true;
                }
                else
                {
                    DebugLogger.Trace("Game already paused, not pausing again");
                    _weDidPause = false;
                }
            }
            else
            {
                DebugLogger.Trace("Game.instance null, skipping pause");
                _weDidPause = false;
            }
        }

        private void UnpauseGame()
        {
            if (Game.instance != null && _weDidPause)
            {
                DebugLogger.Trace("Unpausing game");
                Game.Unpause();
            }
            else
            {
                DebugLogger.Trace("Skipping unpause (we did not pause the game)");
            }
            _weDidPause = false;
        }

        private void LockPlayerInput()
        {
            DebugLogger.Trace("Releasing cursor");
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible   = true;
        }

        private void UnlockPlayerInput()
        {
            DebugLogger.Trace("Re-locking cursor");
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible   = false;
        }

        // ============================================================================
        // FEATURE STATE HELPERS
        // Config mutations triggered by user actions. All state-writing logic lives here.
        // ============================================================================

        /// <summary>
        /// Updates a ResourceEntry's enabled state, sets the pending rebuild flag,
        /// and saves config.
        /// All resource toggle call sites should go through this method.
        /// </summary>
        private void SetResourceEnabled(ConfigManager.ResourceEntry entry, bool val, ConfigManager cfg)
        {
            entry.Enabled = val;
            _isRebuildPending = true;
            cfg.SaveConfig();
        }

        /// <summary>
        /// Updates a ResourceEntry's label, sets the pending rebuild flag,
        /// and saves config.
        /// All label change call sites should go through this method.
        /// </summary>
        private void SetResourceLabel(ConfigManager.ResourceEntry entry, string label, ConfigManager cfg)
        {
            entry.UserLabel = label;
            _isRebuildPending = true;
            cfg.SaveConfig();
        }

        /// <summary>
        /// Updates a ResourceCategory's enabled state and saves config.
        /// All category toggle call sites should go through this method.
        /// </summary>
        private void SetCategoryEnabled(ConfigManager.ResourceCategory cat, bool val, ConfigManager cfg)
        {
            cat.Enabled = val;
            _isRebuildPending = true;
            cfg.SaveConfig();
        }

        /// <summary>
        /// Applies an action to a set of entries, sets the pending rebuild flag,
        /// and saves config. Used by all bulk-action buttons (Check All, Check None,
        /// Reset Labels, Reset All Labels).
        /// </summary>
        private void ApplyToEntries(
            IEnumerable<ConfigManager.ResourceEntry> entries,
            string logMessage,
            System.Action<ConfigManager.ResourceEntry> entryAction,
            ConfigManager cfg,
            bool andSave = true)
        {
            DebugLogger.DebugMessage(logMessage);
            foreach (var entry in entries)
            {
                DebugLogger.Trace($"  {logMessage}: '{entry.Id}'");
                entryAction(entry);
            }
            _isRebuildPending = true;
            if (andSave) cfg.SaveConfig();
        }
        
        /// <summary>
        /// Applies an action to all categories, sets the pending rebuild flag,
        /// and saves config. Used by all category bulk-action buttons (Enable All,
        /// Disable All).
        /// </summary>
        private void ApplyToCategories(ConfigManager cfg, string logMessage,
            System.Action<ConfigManager.ResourceCategory> action, bool andSave = true)
        {
            DebugLogger.DebugMessage(logMessage);
            foreach (var cat in cfg.Categories)
            {
                DebugLogger.Trace($"  {logMessage}: '{cat.Id}'");
                action(cat);
            }
            _isRebuildPending = true;
            if (andSave) cfg.SaveConfig();
        }

        // ============================================================================
        // ITEM LABEL EDIT COMMIT
        // ============================================================================

        private void CommitLabelEdit()
        {
            if (_editingEntryId == null) return;
            var entry = BepInExPlugin.ConfigManager.FindEntry(_editingEntryId);
            if (entry != null)
            {
                string trimmed = _editingFieldValue.Trim();

                if (trimmed != entry.UserLabel)
                {
                    DebugLogger.DebugMessage($"Label committed: {entry.Id} = \"{trimmed}\"");
                    SetResourceLabel(entry, trimmed, BepInExPlugin.ConfigManager);
                }
                else DebugLogger.Trace($"Label unchanged after trim: {entry.Id} (no save)");
            }
            _editingEntryId = null;
        }

        // ============================================================================
        // SETTINGS FIELD FLUSH
        // ============================================================================

        /// <summary>
        /// Commits any values that may be pending for ScanRadius and ScanInterval
        /// before the window closes. The normal commit path requires focus loss,
        /// which doesn't fire reliably in the same frame as the close button click.
        /// </summary>
        private void FlushSettingsFieldBuffers()
        {
            var cfg = BepInExPlugin.ConfigManager;

            FlushNumericSetting(cfg, "ScanRadius",
                ConfigManager.MIN_SCAN_RADIUS, ConfigManager.MAX_SCAN_RADIUS,
                val => cfg.General.ScanRadius = val);

            FlushNumericSetting(cfg, "ScanInterval",
                ConfigManager.MIN_SCAN_INTERVAL_MS, ConfigManager.MAX_SCAN_INTERVAL_MS,
                val => cfg.General.ScanInterval = val);
        }

        /// <summary>
        /// Parses, clamps, assigns, logs, and saves a single buffered numeric settings field.
        /// The field key is built from Constants.GUI.SettingsFieldPrefix + fieldSuffix,
        /// matching the control name assigned in DrawSettingsIntField: they must stay in sync.
        /// Does nothing if the field has no buffered value or the value cannot be parsed.
        /// </summary>
        private void FlushNumericSetting(ConfigManager cfg, string fieldSuffix, float min, float max,
            System.Action<int> apply)
        {
            string key = Constants.GUI.SettingsFieldPrefix + fieldSuffix;
            if (!_settingsFieldBuffers.TryGetValue(key, out string buffer)) return;
            if (!int.TryParse(buffer, out int parsed)) return;

            apply((int)Mathf.Clamp(parsed, min, max));
            DebugLogger.DebugMessage($"Flushed {fieldSuffix}: {parsed} -> clamped [{min},{max}]");
            cfg.SaveConfig();
        }

        // ============================================================================
        // BULK ACTION METHODS
        // ============================================================================

        private void EnableAllItems(ConfigManager cfg, bool andSave = true)
            => ApplyToEntries(cfg.Categories.SelectMany(c => c.Entries), "Enable All Items",  e => e.Enabled = true,               cfg, andSave);

        private void DisableAllItems(ConfigManager cfg, bool andSave = true)
            => ApplyToEntries(cfg.Categories.SelectMany(c => c.Entries), "Disable All Items", e => e.Enabled = false,              cfg, andSave);

        private void ResetAllItems(ConfigManager cfg, bool andSave = true)
            => ApplyToEntries(cfg.Categories.SelectMany(c => c.Entries), "Reset All Items",   e => e.Enabled = e.EnabledByDefault, cfg, andSave);

        private void ClearAllLabels(ConfigManager cfg, bool andSave = true)
            => ApplyToEntries(cfg.Categories.SelectMany(c => c.Entries), "Clear All Labels",  e => e.UserLabel = "",               cfg, andSave);

        private void ResetAllLabels(ConfigManager cfg, bool andSave = true)
            => ApplyToEntries(cfg.Categories.SelectMany(c => c.Entries), "Reset All Labels",  e => e.UserLabel = e.DefaultLabel,   cfg, andSave);

        private void EnableAllCategories(ConfigManager cfg, bool andSave = true)
            => ApplyToCategories(cfg, "Enable All Categories",  c => c.Enabled = true,  andSave);

        private void DisableAllCategories(ConfigManager cfg, bool andSave = true)
            => ApplyToCategories(cfg, "Disable All Categories", c => c.Enabled = false, andSave);

        private void ResetGeneralSettings(ConfigManager cfg, bool andSave = true)
        {
            cfg.General.Enabled      = true;
            cfg.General.ShowLabels   = true;
            cfg.General.IsDebug      = false;
            cfg.General.IsTrace      = false;
            cfg.General.IsBenchmark  = false;
            cfg.General.ScanRadius   = (int)ConfigManager.DEFAULT_SCAN_RADIUS;
            cfg.General.ScanInterval = (int)ConfigManager.DEFAULT_SCAN_INTERVAL_MS;
            DebugLogger.DebugMessage("Reset General Settings");
            if (andSave) cfg.SaveConfig();
        }

        // ============================================================================
        // NUCLEAR OPTION
        // Four reset operations, one file write. Your config is safe.
        // ============================================================================

        private void ResetEverything(ConfigManager cfg)
        {
            DebugLogger.Info("Reset everything (all resources, categories, labels, mod settings) to factory defaults");
            ResetGeneralSettings(cfg,     andSave: false);
            EnableAllCategories(cfg,     andSave: false);
            ResetAllItems(cfg,           andSave: false);
            ResetAllLabels(cfg,          andSave: false);
            cfg.SaveConfig();
        }
    }
}
