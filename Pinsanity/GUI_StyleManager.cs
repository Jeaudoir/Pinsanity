// ============================================================================
// GUI_StyleManager.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Builds and owns the GUISkin used by the entire GUI.
//
// ARCHITECTURE:
//   - GUI_Layout.cs holds all constants (colors, sizes, spacing)
//   - BuildSkin() reads those constants once and produces a GUISkin
//   - GuiManager sets GUI.skin = StyleManager.BuiltSkin at the top of OnGUI()
//     and never touches GUI.skin again
//
// SKIN BUILD:
//   EnsureSkinBuilt() is called from GuiManager.OnGUI() on the first frame.
//   BuildSkin() is never called during event processing.
//
// ============================================================================

using System.Collections.Generic;
using UnityEngine;

namespace Pinsanity
{
    public class GUI_StyleManager
    {
        // ============================================================================
        // SKIN AND FONTS
        // ============================================================================

        /// <summary>
        /// The built GUISkin. Assigned to GUI.skin at the top of each OnGUI() call.
        /// </summary>
        public GUISkin BuiltSkin { get; private set; }

        // Fonts discovered at runtime from loaded Unity resources.
        internal Font FontBody  => _fontBody;
        internal Font FontTitle => _fontTitle;

        private readonly List<Texture2D> _skinTextures = new List<Texture2D>();
        private Font _fontBody  = null;  // AveriaSerifLibre-Bold
        private Font _fontTitle = null;  // Norsebold

        // ============================================================================
        // INITIALIZATION
        // ============================================================================

        public void Initialize()
        {
            DebugLogger.Trace("GUI_StyleManager initialized");
        }

        // ============================================================================
        // ENSURE SKIN BUILT  (called from GuiManager.OnGUI; safe inside GUI context)
        // ============================================================================

        public void EnsureSkinBuilt()
        {
            if (_fontBody == null || _fontTitle == null)
                FindFonts();

            // Single null check is safe here: OnGUI() is always called on Unity's
            // main thread, so EnsureSkinBuilt() can never be entered concurrently.
            if (BuiltSkin == null)
            {
                DebugLogger.Trace("GUI_StyleManager: EnsureSkinBuilt(): first OnGUI call");
                BuildSkin();
            }
        }

        // ============================================================================
        // FONT DISCOVERY
        // ============================================================================

        private void FindFonts()
        {
            foreach (var f in Resources.FindObjectsOfTypeAll<Font>())
            {
                if (f.name == "AveriaSerifLibre-Bold") _fontBody  = f;
                if (f.name == "Norsebold")             _fontTitle = f;
            }

            if (_fontBody  == null) DebugLogger.Error("Font not found: AveriaSerifLibre-Bold");
            else                    DebugLogger.Trace("Font found: AveriaSerifLibre-Bold");

            if (_fontTitle == null) DebugLogger.Error("Font not found: Norsebold");
            else                    DebugLogger.Trace("Font found: Norsebold");
        }

        // ============================================================================
        // SKIN BUILD
        // ============================================================================

        private void BuildSkin()
        {
            DebugLogger.Trace("GUI_StyleManager: BuildSkin()");

            // Destroy textures from any previous skin
            foreach (var t in _skinTextures)
                if (t != null) Object.Destroy(t);
            _skinTextures.Clear();

            // Destroy the previous skin before replacing it.
            // Object.Destroy is deferred to end-of-frame, so the old skin
            // remains valid until this method returns.
            if (BuiltSkin != null) Object.Destroy(BuiltSkin);

            var skin = Object.Instantiate(GUI.skin);
            skin.label.font     = _fontBody;
            skin.textField.font = _fontTitle;
            skin.button.font    = _fontBody;
            // The skin and every texture it owns survive scene transitions:
            // the whole wardrobe travels with the player between worlds.
            Object.DontDestroyOnLoad(skin);

            BuildWindowStyle(skin);
            BuildTextFieldStyle(skin);
            BuildButtonStyle(skin);
            BuildScrollbarStyle(skin);

            BuiltSkin = skin;
            DebugLogger.Trace("GUI_StyleManager: BuildSkin() complete");
        }

        private void BuildWindowStyle(GUISkin skin)
        {
            var windowBg = MakeTexture(Layout.WindowBgColor);
            skin.window.normal.background   = windowBg;
            skin.window.onNormal.background = windowBg;
            skin.window.padding = new RectOffset(
                Layout.WindowPadding, Layout.WindowPadding,
                Layout.WindowPadding, Layout.WindowPadding);
        }

        private void BuildTextFieldStyle(GUISkin skin)
        {
            skin.textField.fontSize = Layout.FieldFontSize;
            skin.textField.padding  = Layout.FieldPadding;

            var fieldBg        = MakeTexture(Layout.FieldBgColor);
            var fieldHoverBg   = MakeTexture(Layout.FieldHoverBgColor);
            var fieldFocusedBg = MakeTexture(Layout.FieldFocusedBgColor);
            var fieldActiveBg  = MakeTexture(Layout.FieldActiveBgColor);

            // Unity reverts unset states to ugly defaults.
            // Yes, all sixteen. Welcome to IMGUI.
            skin.textField.normal.background    = fieldBg;
            skin.textField.normal.textColor     = Layout.FieldTextColor;
            skin.textField.hover.background     = fieldHoverBg;
            skin.textField.hover.textColor      = Layout.FieldTextColor;
            skin.textField.focused.background   = fieldFocusedBg;
            skin.textField.focused.textColor    = Layout.FieldTextColor;
            skin.textField.active.background    = fieldActiveBg;
            skin.textField.active.textColor     = Layout.FieldTextColor;
            skin.textField.onNormal.background  = fieldBg;
            skin.textField.onNormal.textColor   = Layout.FieldTextColor;
            skin.textField.onHover.background   = fieldHoverBg;
            skin.textField.onHover.textColor    = Layout.FieldTextColor;
            skin.textField.onFocused.background = fieldFocusedBg;
            skin.textField.onFocused.textColor  = Layout.FieldTextColor;
            skin.textField.onActive.background  = fieldActiveBg;
            skin.textField.onActive.textColor   = Layout.FieldTextColor;
            skin.settings.cursorColor           = Layout.FieldTextColor;
        }

        private void BuildButtonStyle(GUISkin skin)
        {
            var btnBg     = MakeTexture(Layout.ButtonBgColor);
            var btnHover  = MakeTexture(Layout.ButtonHoverColor);
            var btnActive = MakeTexture(Layout.ButtonActiveColor);
            var btnPad    = new RectOffset(
                Layout.ButtonPadding, Layout.ButtonPadding,
                Layout.ButtonPadding, Layout.ButtonPadding);

            skin.button.fontSize            = Layout.H4FontSize;
            skin.button.padding             = btnPad;
            skin.button.border              = Layout.ZeroBorder;
            skin.button.normal.background   = btnBg;
            skin.button.normal.textColor    = Layout.ButtonTextColor;
            skin.button.hover.background    = btnHover;
            skin.button.hover.textColor     = Layout.ButtonTextColor;
            skin.button.active.background   = btnActive;
            skin.button.active.textColor    = Layout.ButtonTextColor;
            skin.button.onNormal.background = btnBg;
            skin.button.onNormal.textColor  = Layout.ButtonTextColor;
            skin.button.onHover.background  = btnHover;
            skin.button.onHover.textColor   = Layout.ButtonTextColor;
            skin.button.onActive.background = btnActive;
            skin.button.onActive.textColor  = Layout.ButtonTextColor;
        }

        private void BuildScrollbarStyle(GUISkin skin)
        {
            var scrollBg    = MakeTexture(Layout.ScrollBgColor);
            var scrollThumb = MakeTexture(Layout.ScrollThumbColor);
            var scrollHover = MakeTexture(Layout.ScrollThumbHover);

            skin.verticalScrollbar.normal.background        = scrollBg;
            skin.verticalScrollbar.hover.background         = scrollBg;
            skin.verticalScrollbarThumb.normal.background   = scrollThumb;
            skin.verticalScrollbarThumb.hover.background    = scrollHover;
            skin.verticalScrollbarThumb.active.background   = scrollHover;
            skin.horizontalScrollbar.normal.background      = scrollBg;
            skin.horizontalScrollbar.hover.background       = scrollBg;
            skin.horizontalScrollbarThumb.normal.background = scrollThumb;
            skin.horizontalScrollbarThumb.hover.background  = scrollHover;
            skin.horizontalScrollbarThumb.active.background = scrollHover;
        }

        // ============================================================================
        // TEXTURE HELPER
        // ============================================================================

        // Creates a solid-color texture. 2x2 is the minimum safe size for bilinear
        // filtering: Unity stretches it to fill any target rectangle.
        // Four pixels with mighty ambitions.
        // Pass tracked: false when the caller will handle cleanup (e.g. TrackNavTex).
        internal Texture2D MakeTexture(Color color, bool tracked = true)
        {
            var t = new Texture2D(Layout.SolidColorTextureSize, Layout.SolidColorTextureSize);
            t.SetPixels(new[] { color, color, color, color }); // 2x2 = 4 pixels, all the same color
            t.Apply();
            Object.DontDestroyOnLoad(t);
            if (tracked) _skinTextures.Add(t);
            return t;
        }
        
        // ============================================================================
        // RESOURCE CLEANUP
        // ============================================================================

        public void Cleanup()
        {
            foreach (var t in _skinTextures)
                if (t != null) Object.Destroy(t);
            _skinTextures.Clear();

            if (BuiltSkin != null)
            {
                Object.Destroy(BuiltSkin);
                BuiltSkin = null;
            }
        }
    }
}
