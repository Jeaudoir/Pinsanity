// ============================================================================
// GUI_GuiManager.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Public entry point and shared state for the mod's GUI settings window.
//   Orchestrates the four partial class files that together implement the GUI.
//   All fields and properties live here so the other partial files can access them.
//
//   GUI_GuiManager is the classic manager: it owns all the state, holds all the
//   fields, delegates all the work, and spends most of its time worrying about
//   things that haven't happened yet.
//
//   Is the window open? Is it resizing? Did WE pause the game, or was
//   Valheim already paused?
//
//   Wait -- has the window EVER opened before (in its entire existence)?!
//
//   The question matters more than it seems. Both close-timestamps default to
//   zero, so on startup, before the window has ever opened, the suppression
//   logic would fire immediately and block inputs for no reason.
//
//   One boolean, standing guard over nothing, just in case.
//
// GUI_GuiManager is a partial class, distributed across four files:
//   GUI_GuiManager.cs      - shared state, fields, and initialization
//   GUI_WindowLifecycle.cs - open/close/toggle logic and config mutations
//   GUI_DrawWindow.cs      - all IMGUI rendering
//   GUI_StyleBuilder.cs    - GUIStyle construction
//
// Supporting classes (not partials):
//   GUI_StyleManager.cs - builds and owns the GUISkin; accessed via BepInExPlugin.StyleManager
//   GUI_Layout.cs       - all visual constants; read by StyleManager and GuiManager
//   GUI_TextureUtils.cs - static texture generation utilities
//
// ============================================================================

using System.Collections.Generic;
using UnityEngine;

namespace Pinsanity
{
    public partial class GUI_GuiManager
    {
        // ============================================================================
        // CONSTANTS
        // ============================================================================

        // Timestamps are taken when the window closes. Used to suppress input events
        // so when the user clicks the "Close" button, it doesn't simultaneously cause
        // an action in the game (such as creating a custom pin on the minimap).
        private float _windowCloseTime    = 0f;
        private float _windowEscCloseTime = 0f;
        
        // Guards against suppression firing before the GUI window has actually opened,
        // since both timestamps default to 0 and would otherwise suppress on startup.
        private bool  _hasWindowEverOpened   = false;

        // ============================================================================
        // STATE
        // ============================================================================

        private bool    _isWindowOpen         = false;
        private Rect    _windowRect         = new Rect(0, Layout.WindowStartY, Layout.WindowWidth, Layout.WindowStartHeight);
        private Vector2 _resourceScroll      = Vector2.zero;
        private string  _selectedCategoryId = null;
        
        // Tracks whether we paused the game when the window opened,
        // so we don't unpause it if Valheim was already paused independently.
        private bool _weDidPause = false;
        
        // Set when any resource toggle, category toggle, or label changes while
        // the window is open. Triggers a scanner rebuild and immediate rescan
        // once the window closes, so changes take effect without delay.
        private bool _isRebuildPending = false;

        // Resize handle state
        private bool    _isResizing          = false;
        private Vector2 _resizeStartMouse  = Vector2.zero;
        private float   _resizeStartHeight = 0f;
        
        // Force-close retry state and error display strings.
        // _forceCloseCount and _isReopenPending track the auto-reopen cycle.
        // _errorMessage shows a transient per-open error; _permanentErrorMsg
        // disables the window entirely after too many failures.
        private int     _forceCloseCount     = 0;
        private string  _errorMessage        = null;
        private bool    _isReopenPending     = false;
        private string  _permanentErrorMsg   = null;

        public bool IsWindowOpen => _isWindowOpen;

        /// <summary>
        /// Returns true if a mouse click should be suppressed after the window
        /// closes. This looks suspicious: two timestamps, read every frame.
        /// It isn't. If you closed via ESC, Valheim's own ESC handler fires in
        /// the same frame. The anxious manager does not trust the exact moment
        /// the window closes.
        /// </summary>
        public bool IsPostCloseSuppressing
        {
            get
            {
                if (!_hasWindowEverOpened) return false;
                float elapsed = (Time.realtimeSinceStartup - _windowCloseTime) * Constants.GUI.MsPerSecond;
                if (elapsed < Layout.PostCloseClickSuppressionMs)
                {
                    DebugLogger.DebugMessage($"Map click suppressed: {elapsed:F0}ms since window close (suppression window: {Layout.PostCloseClickSuppressionMs}ms)");
                    return true;
                }
                return false;
            }
        }
        
        public bool IsPostCloseEscSuppressing
        {
            get
            {
                if (!_hasWindowEverOpened) return false;
                float elapsed = (Time.realtimeSinceStartup - _windowEscCloseTime) * Constants.GUI.MsPerSecond;
                if (elapsed < Layout.PostCloseEscSuppressionMs)
                {
                    return true;
                }
                return false;
            }
        }

        // Label field editing state
        private string _editingEntryId        = null;
        private string _editingFieldValue     = "";
        private string _focusedLabelFieldId   = null;

        // Settings panel int field buffers
        private readonly System.Collections.Generic.Dictionary<string, string> _settingsFieldBuffers
            = new System.Collections.Generic.Dictionary<string, string>();

        // Cached GUIContent for the label prefix: avoids a per-frame allocation in DrawEntryRows
        private static readonly GUIContent _labelPrefixContent = new GUIContent("Label:");

        // ============================================================================
        // CACHED GUISTYLES
        // Built once when the window first opens.
        // ============================================================================

        private GUIStyle _windowStyle;
        private GUIStyle _h1Style;
        private GUIStyle _h2Style;
        private GUIStyle _h2WarningStyle;
        private GUIStyle _h3Style;
        private GUIStyle _bodyStyle;
        private GUIStyle _h4Style;
        private GUIStyle _noteStyle;
        private GUIStyle _textFieldStyle;
        private GUIStyle _actionButtonStyle;
        private GUIStyle _navButtonStyle;
        private GUIStyle _navButtonActiveStyle;
        private GUIStyle _hideActiveStyle;
        private GUIStyle _hiddenPlaceholderStyle;
        // Styles are built once on first OnGUI call and never rebuilt.
        // This assumes fonts and skin do not change during a session, which
        // is safe here since the window is only available while in-game.
        private bool     _areStylesBuilt = false;

        // Nav button textures are created alongside the derived styles and must be
        // tracked and destroyed here, since they are not owned by StyleManager.
        private readonly List<Texture2D> _navTextures = new List<Texture2D>();

        // ============================================================================
        // TOGGLE TEXTURES
        // Generated once at GenerateToggleTextures(). Four states.
        // ============================================================================

        private Texture2D _texToggleOn;
        private Texture2D _texToggleOff;
        private Texture2D _texToggleOnHover;
        private Texture2D _texToggleOffHover;
        private Texture2D _texResizeGrip;

        // ============================================================================
        // INITIALIZATION
        // ============================================================================

        public void GenerateToggleTextures()
        {
            // Clean up any existing textures before regenerating to prevent leaks
            // if this is ever called more than once.
            Cleanup();

            DebugLogger.Trace("Generating toggle textures...");
            int texSize        = Mathf.RoundToInt(Layout.ToggleSize) * Layout.ToggleTextureScale;
            _texToggleOn       = GUI_TextureUtils.MakeCircleTexture(texSize, Layout.ToggleOnFill,       Layout.ToggleOnBorder,       Layout.ToggleBorderSize);
            _texToggleOff      = GUI_TextureUtils.MakeCircleTexture(texSize, Layout.ToggleOffFill,      Layout.ToggleOffBorder,      Layout.ToggleBorderSize);
            _texToggleOnHover  = GUI_TextureUtils.MakeCircleTexture(texSize, Layout.ToggleOnHoverFill,  Layout.ToggleOnHoverBorder,  Layout.ToggleBorderSize);
            _texToggleOffHover = GUI_TextureUtils.MakeCircleTexture(texSize, Layout.ToggleOffHoverFill, Layout.ToggleOffHoverBorder, Layout.ToggleBorderSize);
            
            _texResizeGrip = GUI_TextureUtils.MakeResizeGripTexture(
                Layout.ResizeHandleTexSize,
                Layout.ResizeHandleDotSize,
                Layout.ResizeHandleDotGap,
                Color.white);
            
            DebugLogger.Trace("Toggle textures generated");
        }

        public void Initialize()
        {
            var cfg = BepInExPlugin.ConfigManager;
            if (cfg.General.WindowHeight >= Layout.MinWindowHeight)
            {
                _windowRect.height = cfg.General.WindowHeight;
                DebugLogger.DebugMessage($"Restored window height: {_windowRect.height:F0}");
            }
            else
            {
                DebugLogger.DebugMessage("No saved window height or too small, using default");
            }

            // Default to the first category on initialization.
            if (cfg.Categories.Count > 0)
                _selectedCategoryId = cfg.Categories[0].Id;

            DebugLogger.Trace("GUI_GuiManager initialized");
            DebugLogger.Trace($"Press {BepInExPlugin.ConfigManager.General.HotkeyString} in-game to open the settings window");
        }
    }
}
