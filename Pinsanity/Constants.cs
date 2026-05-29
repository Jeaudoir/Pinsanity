// ============================================================================
// Constants.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   To slay magic numbers!
//
//   Central repository for Valheim internal names, ZDO keys, and cross-cutting
//   constants used by multiple subsystems. Visual constants live in GUI_Layout.cs;
//   config defaults live in ConfigManager.cs.
//
// ============================================================================

namespace Pinsanity
{
    public static class Constants
    {
        // ============================================================================
        // VALHEIM INTERNALS
        // Names and keys used to access Valheim's internal fields and ZDO data.
        // If any of these break after a game update, this section is the first
        // place to look.
        // ============================================================================

        public static class Valheim
        {
            // Unity appends this suffix to runtime-instantiated prefab names.
            public const string CloneSuffix = "(Clone)";

            // Valheim prefixes pickable object prefabs with this string.
            // Used when stripping a prefab name down to a clean item name for ObjectDB lookup.
            public const string PickablePrefix = "Pickable_";

            // Private field on Valheim's Pickable component indicating whether
            // the object has already been picked by the player.
            // Accessed via reflection in the RS_ResourceDefinitions static constructor.
            public const string PickedFieldName = "m_picked";

            // ZDO key used by Valheim's Beehive component to store current honey count.
            // (Yep, it's not called "honey" or "count" or "honeyCount" but "level".)
            // Read via ZNetView.GetZDO().GetInt() in SpecialCaseProcessor.GetBeehiveHoneyCount().
            public const string BeehiveHoneyZdoKey = "level";

            // Material name on a plain "___MineRock5" object at runtime.
            // Used as the first check in fragment identification: if the parent material
            // matches this, the object is immediately cached as a plain rock and skipped
            // on all subsequent scans.
            public const string PlainRockMaterial = "rock1";
            
            // Unity appends this suffix to material names at runtime when a material instance is created.
            // Stripped during fragment deposit type identification in RS_ScanMatcher.RouteFragment().
            public const string MaterialInstanceSuffix = " (Instance)";
        }

        // ============================================================================
        // PIN CONSTANTS
        // Values related to Valheim's Minimap pin system.
        // ============================================================================

        public static class Pins
        {
            // Setting m_worldSize to 0 makes the pin icon render at a fixed screen size
            // regardless of map zoom level. Applied to all pins with a custom sprite,
            // since custom icons look better at consistent size than scaling with zoom.
            public const float WorldSizeFixed = 0f;

            // Valheim's built-in pin types are referenced in IconHint as "IconN"
            // where N is the integer value of the Minimap.PinType enum.
            // e.g. "Icon3" = dot, "Icon6" = monster. GetPinType() parses this prefix.
            public const string PinTypePrefix       = "Icon";
            public const int    PinTypePrefixLength = 4;
        }

        // ============================================================================
        // SCANNING CONSTANTS
        // Values related to the resource scanning and timing system.
        // ============================================================================

        public static class Scanning
        {
            // Pre-filter length: object names are checked against this many leading
            // characters before attempting a full dictionary lookup. Saves the mod
            // from doing a shartload of unnecessary work. 
            // IMPORTANT: must be <= the length of the shortest ParentName in
            // RS_ResourceDefinitionTable. In other words: don't add a resource shorter
            // than X characters or the pre-filter breaks. "Crypt" is currently holding
            // the line at 5 characters. It is fine. It is probably hopefully fine.
            public const int LookupPrefixLength = 5;

            // ScanInterval is stored in milliseconds in config but Unity's Time.time
            // is in seconds. This factor converts between the two.
            public const float MsPerSecond = 1000f;

            // DateTime.Ticks are 100ns units. Used to convert the scan's wall-clock
            // elapsed time to nanoseconds to achieve ultimate nerdiness (well, accuracy)
            // for the timing log in ScanAndUpdate(). DateTime is used alongside
            // Stopwatch so the log shows both absolute timestamps and elapsed duration
            // in the same line.
            public const long TicksToNs = 100L;
            
            // Sentinel value stored in _depositTypeCache when an object is confirmed to be
            // a non-matching fragment parent (plain rock, unrecognized material, no MeshRenderer).
            // Cached to avoid re-reading the material on every subsequent scan.
            public const string DepositTypeSentinel = "none";
            
            // Here, the scan timer is pre-seeded with the largest possible float
            // so the first scan fires immediately on the first eligible frame rather than
            // waiting a full interval. The timer starts convinced it is already
            // catastrophically overdue. This is intentional and works perfectly.
            public const float ScanTimerInitialValue = float.MaxValue;
        }

        // ============================================================================
        // PLUGIN IDENTITY
        // All plugin identity strings in one place so a rename is a one-file job.
        // NOTE: ConfigFile must match the format: "{Guid}.cfg"
        // ============================================================================

        public static class Plugin
        {
            public const string Guid       = "FoobyScroobs.Pinsanity";
            public const string Name       = "Pinsanity";
            public const string Version    = "1.0.0";
            public const string ConfigFile = "FoobyScroobs.Pinsanity.cfg";
        }
        
        // ============================================================================
        // GUI CONSTANTS
        // Behavioral GUI strings that don't belong in GUI_Layout.cs.
        // ============================================================================

        public static class GUI
        {
            // Arbitrary unique ID required by GUI.Window() to distinguish multiple windows.
            // Any integer works as long as it doesn't collide with other GUI.Window calls
            // in the scene. This is where I risk a collision to add more Skywalker.
            // Luke: Prisoner transfer. Cell block...
            public const int    WindowId               = 1138; // Imperial Officer: I wasn't notified. I'll have to clear it.
            
            public const string SettingsFieldPrefix    = "SettingsField_";
            public const string HiddenLabelPlaceholder = "(none)";
            public const float  MsPerSecond            = 1000f;
        }
        
        // ============================================================================
        // CONFIG CONSTANTS
        // Section header strings used in both config read (setter keys) and config write.
        // ============================================================================

        public static class Config
        {
            // Width for the divider line in the config file's [Resources and Labels] section.
            public const int    SectionDividerWidth = 44;
            
            public const string SectionGeneral      = "General";
            public const string SectionCategories   = "Resource Categories";
            public const string SectionItems        = "Resources and Labels";
            public const string HotkeyConfigKey     = "Hotkey";
        }
    }
}