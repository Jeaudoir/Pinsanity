// ============================================================================
// GUI_Layout.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Central "style sheet": the single place to tune all visual values.
//   Uses familiar H1, H2, H3, etc. names from my web designer days. :P
//   Colors & fonts were chosen to emulate "legit" Valheim as much as possible.
//
//   All colors, font sizes, spacing, and toggle geometry live here.
//   Changes related to the GUI's appearance should be done in this file.
//
// USAGE:
//   GUI_StyleManager reads these constants when building the GUISkin.
//   GUI_GuiManager reads these constants for layout and drawing.
//
// DEBUG:
//   Set DebugBorders = true to draw a red outline around all LayoutBox regions.
//
// COLOR FORMAT:
//   All colors are specified as hex strings: "RRGGBB" or "RRGGBBAA".
//   Alpha is optional: omitting it defaults to FF (fully opaque).
//   Examples: "FF0000" = red, "FF000080" = semi-transparent red.
//
// ============================================================================

using UnityEngine;

namespace Pinsanity
{
    public static class Layout
    {
        // ============================================================================
        // HEX COLOR HELPER
        // Converts a hex color string to a Unity Color.
        // Accepts "RRGGBB" or "RRGGBBAA" format (no # required).
        // ============================================================================

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }

        // ============================================================================
        // DEBUG BORDERS
        // ============================================================================

        // One line that, when flipped, detonates the entire UI in red.
        public static readonly bool DebugBorders = false;

        // ============================================================================
        // WINDOW
        // ============================================================================

        public static readonly Color WindowBgColor = Hex("020202D9");
        public const int             WindowPadding = 20;

        // ============================================================================
        // WINDOW SIZE
        // ============================================================================

        public const float NavColumnWidth     = 300f;
        public const float ContentColumnWidth = 580f;
        public const float WindowWidth        = NavColumnWidth + ContentColumnWidth + (WindowPadding * 2);
        public const float WindowStartY       = 60f;
        public const float WindowStartHeight  = 1000f;
        public const float MinWindowHeight    = 774f; // Otherwise left-nav buttons get cropped; sucks for people trying to run the game at 768 vertical resolution, but oh well!
        public const float ResizeHandleSize   = 24f;

        // ============================================================================
        // OVERLAY + BLOCKING
        // ============================================================================

        // The overlay is drawn as a full-screen black rectangle; color is built
        // at draw time using OverlayOpacity so alpha is visible at a glance here.
        public const float OverlayOpacity = 0.65f;
        
        // Milliseconds to suppress map clicks after the settings window closes,
        // preventing the close button click from registering as a map pin placement.
        public const float PostCloseClickSuppressionMs = 200f;
        
        // Milliseconds to suppress ESC key after the settings window closes,
        // preventing the close-by-ESC from also triggering Valheim's ESC handling.
        public const float PostCloseEscSuppressionMs = 80f;

        // ============================================================================
        // TYPE SCALE
        //
        // H1   = window title          (large, accent color, title font)
        // H2   = subtitle / tagline    (medium, muted accent, body font)
        // H3   = category headers      (medium, white, bold)
        // H4   = secondary labels      (medium, light grey: "Label:" prefix, buttons)
        // Body = resource entry labels  (medium, white)
        // Note = advisory text         (small, grey, word-wrapped)
        // ============================================================================

        public const int       H1FontSize  = 40;
        public const FontStyle H1FontStyle = FontStyle.Normal;
        public static readonly Color H1Color = Hex("FFA100");

        public const int       H2FontSize  = 22;
        public const FontStyle H2FontStyle = FontStyle.Normal;
        public static readonly Color H2Color = Hex("CC8100");

        public const int       H2WarningFontSize  = 22;
        public const FontStyle H2WarningFontStyle = FontStyle.Normal;
        public static readonly Color H2WarningColor = Hex("FF3030");

        public const int       H3FontSize  = 22;
        public const FontStyle H3FontStyle = FontStyle.Bold;
        public static readonly Color H3Color = Hex("FFFFFF");

        public const int       H4FontSize  = 22;
        public const FontStyle H4FontStyle = FontStyle.Normal;
        public static readonly Color H4Color = Hex("DDDDDD");

        public const int       BodyFontSize  = 22;
        public const FontStyle BodyFontStyle = FontStyle.Normal;
        public static readonly Color BodyColor = Hex("FFFFFF");

        public const int       NoteTextSize  = 18;
        public const FontStyle NoteTextStyle = FontStyle.Normal;
        public static readonly Color NoteColor = Hex("b5b5b5");
        public const bool      NoteWordWrap  = true;

        // ============================================================================
        // TEXT FIELD
        // ============================================================================

        public const int   FieldFontSize   = 24;
        public const float LabelFieldWidth = 240f;
        
        // Internal padding for text field content
        // Unity's RectOffset constructor is (left, right, top, bottom)
        public static readonly RectOffset FieldPadding   = new RectOffset(6, 6, 4, 4);
        
        public static readonly Color FieldBgColor        = Hex("080808");
        public static readonly Color FieldHoverBgColor   = Hex("191919");
        public static readonly Color FieldFocusedBgColor = Hex("202020");
        public static readonly Color FieldActiveBgColor  = Hex("404040");
        public static readonly Color FieldTextColor      = Hex("FFFFFF");

        // ============================================================================
        // TOGGLE
        // ============================================================================
        
        // Minimum texture size for solid-color GUISkin textures.
        // 2x2 is required (1x1 textures can produce sampling artifacts with bilinear filtering).
        public const int SolidColorTextureSize = 2;

        public const float ToggleSize            = 20f;
        public const float ToggleBorderSize      = 2f;
        public const float ToggleVerticalOffset  = 8f;
        
        // Toggle textures are generated at 2x ToggleSize for antialiasing quality.
        public const int   ToggleTextureScale    = 2;

        // Normal state
        public static readonly Color ToggleOnBorder  = Hex("111111");
        public static readonly Color ToggleOnFill    = Hex("FF8000");
        public static readonly Color ToggleOffBorder = Hex("808080");
        public static readonly Color ToggleOffFill   = Hex("040404");

        // Hover state
        public static readonly Color ToggleOnHoverBorder  = Hex("FFFFFF");
        public static readonly Color ToggleOnHoverFill    = Hex("FF8000");
        public static readonly Color ToggleOffHoverBorder = Hex("7E7E7E");
        public static readonly Color ToggleOffHoverFill   = Hex("404040");

        // ============================================================================
        // BUTTON
        // ============================================================================

        public static readonly Color ButtonBgColor     = Hex("0F0F0F");
        public static readonly Color ButtonHoverColor  = Hex("505050");
        public static readonly Color ButtonActiveColor = Hex("808080");
        public static readonly Color ButtonTextColor   = Hex("FFFFFF");
        public const int             ButtonPadding     = 5;
        
        // Zero border: suppresses Unity's default button border rendering.
        public static readonly RectOffset ZeroBorder = new RectOffset(0, 0, 0, 0);

        // ============================================================================
        // NAV BUTTON
        // ============================================================================

        public static readonly Color NavButtonNormalBgColor = Hex("1A1A1A");
        public static readonly Color NavButtonHoverBgColor  = Hex("333333");
        
        // Active nav button uses H1Color as its background; this alpha controls intensity.
        public const float           NavButtonActiveAlpha   = 0.85f;
        
        // Full opacity used when constructing active nav button hover color.
        public const float           NavButtonFullAlpha     = 1f;
        
        // Asymmetric padding: more on the left to indent the label text visually.
        public static readonly RectOffset NavButtonPadding  = new RectOffset(12, 8, 8, 8);

        // ============================================================================
        // SCROLLBARS
        // ============================================================================

        public static readonly Color ScrollBgColor    = Hex("1F1F1F");
        public static readonly Color ScrollThumbColor = Hex("595959");
        public static readonly Color ScrollThumbHover = Hex("808080");

        // ============================================================================
        // RESIZE HANDLE
        // ============================================================================

        public const float ResizeHandleInset                 = 4f;
        public const int   ResizeHandleDotSize               = 4;    // diameter of each dot in pixels
        public const int   ResizeHandleDotGap                = 3;    // gap between dots in pixels
        public const int   ResizeHandleTexSize               = 24;   // total texture size in pixels
        public const int   ResizeGripGridSize                = 3;    // staircase dot grid dimensions (NxN)
        public const int   ResizeGripMargin                  = 3;    // breathing room from canvas edge in pixels
        public static readonly Color ResizeHandleHoverColor  = Hex("202020E6");

        // ============================================================================
        // PLACEHOLDER / DISABLED STYLES
        // ============================================================================

        // Placeholder text color for hidden label fields "(none)"
        public static readonly Color HiddenLabelTextColor   = Hex("808080");
        
        // Resize handle glyph text colors
        public static readonly Color ResizeHandleTextNormal = Hex("BFBFBFE6");
        public static readonly Color ResizeHandleTextHover  = Hex("FFFFFF");
        
        // ============================================================================
        // UGLY PERMANENT ERROR OVERLAY
        // ============================================================================

        public const float PermanentErrorWidth    = 800f;
        public const float PermanentErrorHeight   = 180f;
        public const int   PermanentErrorFontSize = 22;
        
        // Not only visual constants; these are here to keep "permanent error" items together.
        public const int MaxForceCloseRetries = 3;
        public const string PermanentErrorMessage =
            "Pinsanity: Wow! I didn't think anyone would ever see this. Well, the settings window has been disabled due to repeated errors. The mod is still running normally, but to use the settings GUI, you'll need to restart the game. Please report this (share what you were trying to do) on Nexus Mods or GitHub. Thanks!";

        // ============================================================================
        // SPACING
        // ============================================================================

        // Multiplier applied to RowSpacing for section breaks between button groups.
        public const float SectionBreakSpacingMultiplier = 3f;
        
        // Thickness of the debug border lines drawn by DrawDebugBorder, in pixels.
        public const float DebugBorderThickness = 1f;
        
        public const float RowSpacing               = 5f;
        public const float CategorySpacing          = 20f;
        public const float EntryIndent              = 20f;
        public const int   LabelPrefixPaddingTop    = 3;
        public const float LabelFieldOffsetX        = -11f;
        public const float LabelRowIndentOffset     = 4f;
        public const float ContentPaddingLeft       = 16f;
        public const float SettingsNotePaddingLeft  = 4f;
        public const float DisabledOpacity          = 0.15f;
        
        public static readonly Color SeparatorColor = Hex("FFFFFF4D");
        public const float SeparatorPadding         = 15f;
        public const float SeparatorWidthOffset     = -28f;

        // ============================================================================
        // ROW HEIGHT
        // ============================================================================

        // Extra vertical padding added to font size when computing row height.
        // Used identically in DrawEntryRows, DrawSettingsToggle, DrawCategoryHeader.
        public const float RowHeightPadding = 8f;

        // ============================================================================
        // ENTRY ROW LAYOUT
        // ============================================================================

        // Horizontal gap between toggle and label, and between inline elements.
        // Expressed as a multiplier of BodyFontSize for proportional scaling.
        public const float EntryGapMultiplier = 0.375f;

        // ============================================================================
        // WINDOW TITLE AREA SPACING
        // ============================================================================

        public const float TitleSpacing          = 2f;   // space after H1 title
        public const float SubtitleSpacing       = 8f;   // space after H2 subtitle
        public const float PreCloseButtonSpacing = 6f;   // space before close button row

        // ============================================================================
        // BUTTON WIDTHS  (as BodyFontSize multipliers, like "em" in web design :P)
        // ============================================================================

        // Close button spans most of the window width; expressed as a fraction.
        public const float CloseButtonWidthFraction           = 0.88f;
        // Category-level action buttons (Check All, Check None, Reset Labels).
        public const float CategoryButtonWidthMultiplier      = 6.5f;
        // Reset button on individual entry label rows.
        public const float ResetButtonWidthMultiplier         = 3.5f;
        // Hide/None button on individual entry label rows.
        public const float HideButtonWidthMultiplier          = 3f;

        // ============================================================================
        // MOD SETTINGS PANEL LAYOUT  (expressed as BodyFontSize multipliers)
        // ============================================================================

        public const float SettingsLabelWidthMultiplier = 6.6f;
        public const float SettingsFieldWidthMultiplier = 4f;

        // ============================================================================
        // MOD SETTINGS NOTES
        // ============================================================================

        public const string NoteSettingsEnabled         = "Enables or disables the entire mod";
        public const string NoteSettingsShowLabels      = "Show/hide labels for all resources";
        public const string NoteSettingsScanRadius      = "How far around the player to scan for objects; default is 100m";
        public const string NoteSettingsScanInterval    = "How often to scan, in milliseconds; default is 5000; min is 500";
        public const string NoteSettingsAllItems        = "'Off' disables all resources across all categories; 'On' unleashes the full Pinsanity; 'Reset' puts them all back to defaults (recommended settings)";
        public const string NoteSettingsAllCategories   = "Does not change individual resource settings";
        public const string NoteSettingsAllLabels       = "To show labels for 1 or 2 resources: 'Clear All' empties all labels, then you can customize labels for individual resources";
        public const string NoteSettingsResetEverything = "Resets resources, categories, labels, and general mod settings";
        public const string NoteSettingsIsBenchmark     = "Logs a detailed list of 'how long it all takes' for every scan";
        public const string NoteSettingsIsDebug         = "For testers: logs settings changes, pin state changes, and window actions";
        public const string NoteSettingsIsTrace         = "For developers and extreme nerds: incredibly-detailed firehose of pretty-much-everything; requires debug on";
    }
}
