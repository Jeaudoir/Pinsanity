// ============================================================================
// GUI_StyleBuilder.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   GUIStyle construction for the in-game settings window.
//   Declared as a partial class so this file compiles as part of GUI_GuiManager
//   with no change to the public surface.
//
//   Style construction only, built once on the first OnGUI call; no GUILayout
//   or Event calls. This file has no dependency on the IMGUI event system and
//   must stay that way.
//
//   Of the four GUI_GuiManager partial files, this one has the least to say
//   for itself. It builds some styles and it tracks some textures.
//   GUI_DrawWindow.cs gets the speeches. GUI_WindowLifecycle.cs gets the
//   drama. GUI_StyleBuilder.cs shows up, does fourteen things correctly,
//   then takes a nap for the rest of the play session.
//
//   One thing worth knowing: if either of Valheim's custom fonts fails to
//   load, the UI degrades gracefully instead of breaking: Norsebold falls
//   back to the body font, and the body font falls back to Unity's default.
//   Everything else in this file is silent. No logging, no fallbacks:
//   it either looks right or it doesn't.
//
// CONTENTS:
//   BuildDerivedStyles - builds all GUIStyles from skin on first OnGUI call
//   MakeLabelStyle     - helper that creates a label style from common params
//   TrackNavTex        - creates an untracked texture and adds it to _navTextures
//
// ============================================================================

using UnityEngine;

namespace Pinsanity
{
    public partial class GUI_GuiManager
    {
        // ============================================================================
        // DERIVED STYLE BUILDING
        // Called once from OnGUI when the window first opens.
        // ============================================================================

        private void BuildDerivedStyles(GUISkin skin)
        {
            var sm        = BepInExPlugin.StyleManager;
            var bodyFont  = sm.FontBody;
            var titleFont = sm.FontTitle ?? bodyFont;

            _h1Style              = MakeLabelStyle(skin, Layout.H1FontSize,   Layout.H1FontStyle,   Layout.H1Color,   titleFont);
            _h2Style              = MakeLabelStyle(skin, Layout.H2FontSize,        Layout.H2FontStyle,        Layout.H2Color,        bodyFont);
            _h2WarningStyle       = MakeLabelStyle(skin, Layout.H2WarningFontSize, Layout.H2WarningFontStyle, Layout.H2WarningColor, bodyFont);
            _h3Style              = MakeLabelStyle(skin, Layout.H3FontSize,   Layout.H3FontStyle,   Layout.H3Color,   bodyFont);
            _bodyStyle            = MakeLabelStyle(skin, Layout.BodyFontSize, Layout.BodyFontStyle, Layout.BodyColor, bodyFont);
            _h4Style = MakeLabelStyle(skin, Layout.H4FontSize, Layout.H4FontStyle, Layout.H4Color,
                bodyFont, paddingTopAdd: Layout.LabelPrefixPaddingTop);

            // Note style
            _noteStyle = MakeLabelStyle(skin, Layout.NoteTextSize, Layout.NoteTextStyle,
                Layout.NoteColor, bodyFont, wordWrap: Layout.NoteWordWrap);

            _textFieldStyle    = new GUIStyle(skin.textField);
            _actionButtonStyle = new GUIStyle(skin.button);
            _windowStyle       = new GUIStyle(skin.window);

            // Nav button: normal state
            _navButtonStyle           = new GUIStyle(skin.button);
            _navButtonStyle.alignment = TextAnchor.MiddleLeft;
            _navButtonStyle.fontSize  = Layout.H4FontSize;
            _navButtonStyle.padding   = Layout.NavButtonPadding;
            _navButtonStyle.normal.background = TrackNavTex(Layout.NavButtonNormalBgColor);
            _navButtonStyle.hover.background  = TrackNavTex(Layout.NavButtonHoverBgColor);
            _navButtonStyle.normal.textColor  = Layout.H4Color;
            _navButtonStyle.hover.textColor   = Color.white;
            _navButtonStyle.border            = Layout.ZeroBorder;

            // Nav button: active/selected state
            _navButtonActiveStyle = new GUIStyle(_navButtonStyle);
            _navButtonActiveStyle.normal.background = TrackNavTex(
                new Color(Layout.H1Color.r, Layout.H1Color.g, Layout.H1Color.b, Layout.NavButtonActiveAlpha));
            _navButtonActiveStyle.normal.textColor  = Color.black;
            _navButtonActiveStyle.hover.background  = TrackNavTex(
                new Color(Layout.H1Color.r, Layout.H1Color.g, Layout.H1Color.b, Layout.NavButtonFullAlpha));
            _navButtonActiveStyle.hover.textColor   = Color.black;
            _navButtonActiveStyle.fontStyle         = FontStyle.Bold;

            // Hide button: yellow tint when label is already empty
            _hideActiveStyle = new GUIStyle(skin.button);
            _hideActiveStyle.normal.textColor = Color.yellow;
            _hideActiveStyle.hover.textColor  = Color.yellow;

            // Placeholder style for hidden labels
            _hiddenPlaceholderStyle = new GUIStyle(skin.textField);
            _hiddenPlaceholderStyle.normal.textColor  = Layout.HiddenLabelTextColor;
            _hiddenPlaceholderStyle.focused.textColor = Layout.HiddenLabelTextColor;
            _hiddenPlaceholderStyle.fontStyle         = FontStyle.Italic;
        }

        private Texture2D TrackNavTex(Color color)
        {
            var t = BepInExPlugin.StyleManager.MakeTexture(color, tracked: false);
            _navTextures.Add(t);
            return t;
        }

        private GUIStyle MakeLabelStyle(GUISkin skin, int size, FontStyle fontStyle, Color color,
            Font font = null, bool wordWrap = false, int paddingTopAdd = 0)
        {
            var gs = new GUIStyle(skin.label);
            gs.fontSize  = size;
            gs.fontStyle = fontStyle;
            gs.normal.textColor = color;
            if (font != null)       gs.font            = font;
            if (wordWrap)           gs.wordWrap        = true;
            if (paddingTopAdd != 0) gs.padding.top    += paddingTopAdd;
            return gs;
        }
    }
}
