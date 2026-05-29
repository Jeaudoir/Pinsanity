// ============================================================================
// ConfigManager.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Manages all configuration loading, saving, and validation.
//
//   Resource entries are driven entirely by RS_ResourceDefinitionTable.cs.
//   Adding resources and categories to the table automatically adds them to
//   the config file with no changes needed here.
//
//   But wait... what is this file, why does it even exist? BepInEx
//   auto-generates config files. And why is it so big?
//
//   Players who prefer to hand-edit their config files will see organized
//   sections, with headers, inline comments, and notes for certain resources,
//   not a wall of auto-generated BepInEx boilerplate. And if they screw
//   something up (or there's an update for the mod), ConfigManager will
//   validate it on the next load, correct anything that's out of range, fill
//   in anything that's missing, and save a clean file. Ultimately, this file
//   exists (and ends up being large) so players can rename resources however
//   they like.
//
// RESPONSIBILITIES:
//   - Load config from file
//   - Build runtime data models: Categories list with ResourceEntry children
//   - Auto-generate setters for GeneralConfig via reflection
//   - Generate setters for category and resource entries from definitions
//   - Detect missing settings and add them automatically
//   - Save config with organized sections and comments
//
// DATA MODEL:
//   Categories - List<ResourceCategory>, one per category in CategoryDefinitions.
//                Each ResourceCategory holds a List<ResourceEntry> for all items
//                in that category. ResourceEntry is the authoritative runtime
//                object for each resource's enabled state and display label.
//                Both the GUI and the scanner read from it directly.
//
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace Pinsanity
{
    public class ConfigManager
    {
        // ============================================================================
        // CONSTANTS
        // ============================================================================

        public  const float DEFAULT_SCAN_RADIUS      = 100f;
        public  const float DEFAULT_SCAN_INTERVAL_MS = 5000f;
        public  const float MIN_SCAN_RADIUS          = 1f;
        public  const float MIN_SCAN_INTERVAL_MS     = 500f;
        public  const float MAX_SCAN_RADIUS          = 500f;
        public  const float MAX_SCAN_INTERVAL_MS     = 30000f;
        private const float DEFAULT_FLOAT_FALLBACK   = 1f;

        public const string HOTKEY_DEFAULT = "F8";

        // ============================================================================
        // DATA CLASSES
        // ============================================================================

        /// <summary>
        /// Holds the runtime state for a single trackable resource: whether it's
        /// enabled and what label to display. Read by both the GUI and the scanner.
        /// </summary>
        public class ResourceEntry
        {
            /// <summary>Permanent internal key. Used as the config file key and in pin tracking.</summary>
            public string Id               { get; }

            /// <summary>Original friendly name. Hardcoded. Used as the reset-to-default value for labels.</summary>
            public string DefaultLabel     { get; }

            /// <summary>User-customizable display label. Saved to and loaded from config.</summary>
            public string UserLabel        { get; set; }

            /// <summary>Whether this resource is currently enabled.</summary>
            public bool   Enabled          { get; set; }

            /// <summary>Whether this resource is enabled on first run, before any config exists.</summary>
            public bool   EnabledByDefault { get; }

            /// <summary>Optional advisory note shown in the GUI below the entry label.</summary>
            public string Note             { get; }
            
            /// <summary>When true, the label field is hidden in the GUI (label is dynamic, as with dungeon loot, and cannot be customized).</summary>
            public bool   LabelIsReadOnly  { get; }

            public ResourceEntry(string id, string defaultLabel, bool enabledByDefault, string note, bool labelIsReadOnly = false)
            {
                Id               = id;
                DefaultLabel     = defaultLabel;
                UserLabel        = defaultLabel;
                Enabled          = enabledByDefault;
                EnabledByDefault = enabledByDefault;
                Note             = note;
                LabelIsReadOnly  = labelIsReadOnly;
            }
        }

        /// <summary>
        /// Represents a category of ResourceEntries.
        /// </summary>
        public class ResourceCategory
        {
            /// <summary>Internal category name used in the cfg file section header.</summary>
            public string Id           { get; }

            /// <summary>Display name shown in the GUI header. Not user-editable.</summary>
            public string DefaultLabel { get; }

            /// <summary>Optional advisory note shown in the GUI content panel.</summary>
            public string Note         { get; }

            /// <summary>
            /// Master toggle for the entire category.
            /// This is the single source of truth for category enabled state,
            /// read by both the GUI and the scanner via ResourceDef.IsEnabled().
            /// </summary>
            public bool   Enabled      { get; set; }

            /// <summary>All resource entries belonging to this category.</summary>
            public List<ResourceEntry> Entries { get; }

            public ResourceCategory(string id, string defaultLabel, string note, bool enabled = true)
            {
                Id           = id;
                DefaultLabel = defaultLabel;
                Note         = note;
                Enabled      = enabled;
                Entries      = new List<ResourceEntry>();
            }

            /// <summary>Finds a resource entry by id. Returns null if not found.</summary>
            public ResourceEntry FindEntry(string entryId)
                => Entries.FirstOrDefault(e => e.Id == entryId);
        }

        /// <summary>
        /// Default mod settings that affect overall behavior.
        /// </summary>
        public class GeneralConfig
        {
            public bool    Enabled          { get; set; } = true;
            public int     ScanRadius       { get; set; } = (int)DEFAULT_SCAN_RADIUS;
            public int     ScanInterval     { get; set; } = (int)DEFAULT_SCAN_INTERVAL_MS;
            public bool    ShowLabels       { get; set; } = true;
            public bool    IsDebug          { get; set; } = false;
            public bool    IsTrace          { get; set; } = false;
            public bool    IsBenchmark      { get; set; } = false;
            
            // Persisted window height in pixels. The default of 0 is overwritten by
            // the config parser on load; values below Layout.MinWindowHeight are
            // rejected and reset to Layout.MinWindowHeight.
            public int     WindowHeight     { get; set; } = 0;
            
            // HotkeyString is what's saved to the config file (e.g. "F8", "Delete").
            // HotkeyCode is the parsed KeyCode used at runtime.
            public string  HotkeyString     { get; set; } = HOTKEY_DEFAULT;
            public KeyCode HotkeyCode       { get; set; } = KeyCode.F8;
        }

        // ============================================================================
        // CONFIG INSTANCES
        // ============================================================================

        public GeneralConfig General = new GeneralConfig();

        /// <summary>
        /// All categories displayed in order as per CategoryDefinitions.
        /// Each ResourceCategory holds ResourceEntry children for all items in that category.
        /// </summary>
        public List<ResourceCategory> Categories { get; private set; } = new List<ResourceCategory>();

        private HashSet<string> _loadedKeys = new HashSet<string>();
        private bool _configNeedsResave = false;

        public bool   ModEnabled    => General.Enabled;
        public float  ScanRadius    => General.ScanRadius;
        public float  ScanInterval  => (float)General.ScanInterval;
        public bool   ShowLabels    => General.ShowLabels;
        public bool   IsDebug       => General.IsDebug;
        public bool   IsTrace       => General.IsTrace;
        public bool   IsBenchmark   => General.IsBenchmark;

        /// <summary>
        /// Returns true if the resource exists and is enabled.
        /// Does not check category: use ResourceDef.IsEnabled() for the full check.
        /// </summary>
        public bool IsResourceEnabled(string id)
        {
            var entry = FindEntry(id);
            return entry != null && entry.Enabled;
        }

        /// <summary>
        /// Finds a ResourceCategory by id. Returns null if not found.
        /// </summary>
        public ResourceCategory FindCategory(string categoryId)
            => Categories.FirstOrDefault(c => c.Id == categoryId);

        /// <summary>
        /// Finds a ResourceEntry across all categories by id. Returns null if not found.
        /// </summary>
        public ResourceEntry FindEntry(string entryId)
        {
            foreach (var cat in Categories)
            {
                var entry = cat.FindEntry(entryId);
                if (entry != null) return entry;
            }
            return null;
        }

        // ============================================================================
        // CONFIG MANAGEMENT
        // ============================================================================

        private string configFilePath;
        private Dictionary<string, Action<string>> _configSetters;

        /// <summary>
        /// Initializes all runtime data structures from definitions, then loads
        /// the config file from disk. Missing settings are added automatically.
        /// </summary>
        public void LoadConfig()
        {
            configFilePath = Path.Combine(Paths.ConfigPath, Constants.Plugin.ConfigFile);

            BuildCategoryDefinitions();
            InitializeConfigSetters();

            DebugLogger.Trace($"Loading config from {configFilePath}");

            if (!File.Exists(configFilePath))
            {
                DebugLogger.Info("Config file not found, creating default");
                SaveConfig();
                return;
            }

            try
            {
                ParseConfigFile();
                HandleConfigMigration();
            }
            catch (Exception ex)
            {
                DebugLogger.Error("Error loading config", ex);
                DebugLogger.Info($"Falling back to defaults: Enabled={General.Enabled}, ScanRadius={General.ScanRadius}, ScanInterval={General.ScanInterval}, ShowLabels={General.ShowLabels}, IsDebug={General.IsDebug}, IsTrace={General.IsTrace}, IsBenchmark={General.IsBenchmark}, Hotkey={General.HotkeyString}");
                SaveConfig();
            }
        }

        /// <summary>
        /// Populates the Categories list from CategoryDefinitions and RS_ResourceDefinitions.
        /// Category order follows CategoryDefinitions.Categories; entry order within each
        /// category follows RS_ResourceDefinitionTable.GetDefinitions().
        /// </summary>
        private void BuildCategoryDefinitions()
        {
            Categories = new List<ResourceCategory>();

            var categoryMap = new Dictionary<string, ResourceCategory>();

            foreach (var catDef in CategoryDefinitions.Categories)
            {
                var cat = new ResourceCategory(catDef.Id, catDef.DisplayName, catDef.Note);
                Categories.Add(cat);
                categoryMap[catDef.Id] = cat;
            }

            var seenIds = new HashSet<string>();
            foreach (var def in RS_ResourceDefinitions.GetDefinitions())
            {
                if (!categoryMap.TryGetValue(def.Category, out ResourceCategory category))
                {
                    DebugLogger.Error($"BuildCategoryDefinitions: unknown category '{def.Category}' for entry '{def.Id}', skipping");
                    continue;
                }
                if (seenIds.Contains(def.Id))
                {
                    DebugLogger.Error($"BuildCategoryDefinitions: duplicate ID '{def.Id}' in definition table, second entry ignored. Check RS_ResourceDefinitionTable.cs.");
                    continue;
                }
                seenIds.Add(def.Id);
                category.Entries.Add(new ResourceEntry(def.Id, def.FriendlyName, def.EnabledByDefault, def.Note, def.IconStrategy == Icon.PickableItem));
            }

            DebugLogger.Trace($"Built {Categories.Count} categories");
            foreach (var cat in Categories)
                DebugLogger.Trace($"  {cat.Id}: {cat.Entries.Count} entries");
        }

        // ============================================================================
        // CONFIG SETTERS
        // ============================================================================

        /// <summary>
        /// Per-property bounds and defaults for int-typed GeneralConfig properties.
        /// Looked up by property name in BuildIntSetter so that GenerateSettersForClass
        /// stays generic: hardcoded ScanRadius/ScanInterval knowledge lives here, not
        /// inside the reflection loop.
        /// Properties absent from this map fall back to DEFAULT_FLOAT_FALLBACK / float.MaxValue.
        /// </summary>
        private static readonly Dictionary<string, (float Min, float Max, float Default)> _intPropertyBounds
            = new Dictionary<string, (float, float, float)>
        {
            { "ScanRadius",   (MIN_SCAN_RADIUS,        MAX_SCAN_RADIUS,      DEFAULT_SCAN_RADIUS)      },
            { "ScanInterval", (MIN_SCAN_INTERVAL_MS,   MAX_SCAN_INTERVAL_MS, DEFAULT_SCAN_INTERVAL_MS) },
            { "WindowHeight", (Layout.MinWindowHeight, float.MaxValue,       Layout.MinWindowHeight) },
        };

        /// <summary>
        /// Generates setters for all config sections.
        /// GeneralConfig uses reflection. Categories and ResourceEntries use direct loops.
        /// </summary>
        private void InitializeConfigSetters()
        {
            _configSetters = new Dictionary<string, Action<string>>();

            GenerateSettersForClass(General, Constants.Config.SectionGeneral);
            GenerateSettersForCategories();
            GenerateSettersForEntries();

            DebugLogger.Trace($"Generated {_configSetters.Count} config setters");
        }

        private void GenerateSettersForClass(object instance, string sectionName)
        {
            Type type = instance.GetType();
            PropertyInfo[] properties = type.GetProperties(
                BindingFlags.Public | BindingFlags.Instance);

            foreach (PropertyInfo prop in properties)
            {
                string fullKey = $"{sectionName}.{prop.Name}";
                if (_configSetters.ContainsKey(fullKey)) continue;

                if (prop.PropertyType == typeof(bool))
                    _configSetters[fullKey] = v => prop.SetValue(instance, ParseBool(v));
                else if (prop.PropertyType == typeof(int))
                {
                    BuildIntSetter(prop, fullKey, instance);
                }
                else if (prop.PropertyType == typeof(float))
                {
                    string capturedKey = prop.Name;
                    _configSetters[fullKey] = v => prop.SetValue(instance, ParseFloat(v, capturedKey, DEFAULT_FLOAT_FALLBACK, 0f));
                }
                else if (prop.PropertyType == typeof(string))
                {
                    if (prop.Name == "HotkeyString")
                    {
                        // Register under the user-facing key name ("Hotkey") rather than
                        // the property name ("HotkeyString"), to match what WriteGeneralSection() writes.
                        string hotkeyKey = $"{sectionName}.{Constants.Config.HotkeyConfigKey}";
                        _configSetters[hotkeyKey] = v => ParseHotkey(v);
                    }
                    else
                        _configSetters[fullKey] = v => prop.SetValue(instance, v);
                }
                else if (prop.PropertyType == typeof(KeyCode))
                {
                    // KeyCode properties are handled by ParseHotkey() which sets both
                    // HotkeyCode and HotkeyString together. Skipping here prevents a
                    // failed attempt to parse a raw KeyCode from a plain string.
                }
                else
                    DebugLogger.Warning($"Unknown property type for {fullKey}: {prop.PropertyType}");
            }
        }

        /// <summary>
        /// Registers a config setter for a single int-typed property.
        /// Parse bounds are looked up from _intPropertyBounds by property name.
        /// Properties not listed there fall back to DEFAULT_FLOAT_FALLBACK and float.MaxValue.
        /// </summary>
        private void BuildIntSetter(PropertyInfo prop, string fullKey, object instance)
        {
            string capturedKey = prop.Name;
            float capturedDefault, capturedMin, capturedMax;
            if (_intPropertyBounds.TryGetValue(prop.Name, out var bounds))
            {
                capturedDefault = bounds.Default;
                capturedMin     = bounds.Min;
                capturedMax     = bounds.Max;
            }
            else
            {
                capturedDefault = DEFAULT_FLOAT_FALLBACK;
                capturedMin     = DEFAULT_FLOAT_FALLBACK;
                capturedMax     = float.MaxValue;
            }
            _configSetters[fullKey] = v => prop.SetValue(instance, (int)ParseFloat(v, capturedKey, capturedDefault, capturedMin, capturedMax));
        }

        /// <summary>
        /// Generates setters for Enable setters for every category in CategoryDefinitions.
        /// Keeps both CategoryEnabled and ResourceCategory.Enabled in sync on load.
        /// Keys match the format written by WriteCategorySection.
        /// </summary>
        private void GenerateSettersForCategories()
        {
            foreach (var catDef in CategoryDefinitions.Categories)
            {
                if (catDef.Id == Cat.ModSettings) continue;
                string id         = catDef.Id;
                string sectionKey = $"{Constants.Config.SectionCategories}.Enable{id}";
                _configSetters[sectionKey] = v =>
                {
                    bool enabled = ParseBool(v);
                    var cat = FindCategory(id);
                    if (cat != null) cat.Enabled = enabled;
                };
            }
        }

        /// <summary>
        /// Generates Enable and UserLabel setters for every ResourceEntry.
        /// Keys match the format written by WriteItemSection.
        /// </summary>
        private void GenerateSettersForEntries()
        {
            const string section = Constants.Config.SectionItems;

            foreach (var cat in Categories)
            {
                foreach (var entry in cat.Entries)
                {
                    string id        = entry.Id;
                    string enableKey = $"{section}.Enable{id}";
                    string labelKey  = $"{section}.{id}Label";

                    _configSetters[enableKey] = v => entry.Enabled   = ParseBool(v);
                    _configSetters[labelKey]  = v => entry.UserLabel  = v;
                }
            }
        }

        private void ApplyConfigValue(string section, string key, string value)
        {
            try
            {
                string fullKey = $"{section}.{key}";
                if (_configSetters.TryGetValue(fullKey, out var setter))
                    setter(value);
                else
                    DebugLogger.Warning($"Unknown config key: {fullKey}"); // Key in cfg file has no matching setting; possibly a manual edit or leftover from an old version
            }
            catch (Exception ex)
            {
                DebugLogger.Warning($"Failed to set {section}.{key} = {value}: {ex.Message}");
            }
        }

        // ============================================================================
        // CONFIG SAVE
        // ============================================================================

        public void SaveConfig()
        {
            try
            {
                using (StreamWriter writer = new StreamWriter(configFilePath))
                {
                    WriteGeneralSection(writer);
                    WriteCategorySection(writer);
                    WriteItemSection(writer);
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Error("Error saving config", ex);
            }
        }

        private void WriteGeneralSection(StreamWriter writer)
        {
            writer.WriteLine($"[{Constants.Config.SectionGeneral}]");
            writer.WriteLine("# Values are true or false unless otherwise specified");
            writer.WriteLine($"Enabled = {General.Enabled.ToString().ToLower()}");
            writer.WriteLine($"ShowLabels = {General.ShowLabels.ToString().ToLower()} # false hides all labels regardless of individual settings");
            writer.WriteLine($"IsBenchmark = {General.IsBenchmark.ToString().ToLower()} # For those who love to watch their fps: logs a detailed list of 'how long everything takes' for every scan");
            writer.WriteLine($"IsDebug = {General.IsDebug.ToString().ToLower()} # For testers: logs settings changes, pin state changes, and window actions");
            writer.WriteLine($"IsTrace = {General.IsTrace.ToString().ToLower()} # For developers and extreme nerds: incredibly-detailed firehose of pretty-much-everything (requires IsDebug = true)");
            writer.WriteLine($"ScanRadius = {General.ScanRadius} # in meters");
            writer.WriteLine($"ScanInterval = {General.ScanInterval} # in milliseconds");
            writer.WriteLine($"{Constants.Config.HotkeyConfigKey} = {General.HotkeyString} # key to open/close the settings window (examples: F7, F8, Delete, Home)");
            writer.WriteLine($"WindowHeight = {(General.WindowHeight < Layout.MinWindowHeight ? Mathf.RoundToInt(Layout.WindowStartHeight) : Mathf.RoundToInt(General.WindowHeight))} # window height (default = 1000)");
            writer.WriteLine();
        }

        private void WriteCategorySection(StreamWriter writer)
        {
            writer.WriteLine($"[{Constants.Config.SectionCategories}]");
            writer.WriteLine("# Each category can be enabled/disabled by setting it to true/false below.");
            writer.WriteLine("# Disabling a category overrides all its individual item toggles.");
            foreach (var catDef in CategoryDefinitions.Categories)
            {
                // Skip ModSettings: it's a GUI navigation category, not a toggleable resource category
                if (catDef.Id == Cat.ModSettings) continue;

                var catData = FindCategory(catDef.Id);
                bool enabled = catData != null ? catData.Enabled : true;
                writer.WriteLine();
                if (!string.IsNullOrEmpty(catDef.Note))
                {
                    writer.WriteLine($"# {catDef.Note}");
                }
                writer.WriteLine($"Enable{catDef.Id} = {enabled.ToString().ToLower()}");
            }
            writer.WriteLine();
        }

        /// <summary>
        /// Writes the [Resources and Labels] section.
        /// Iterates Categories and their ResourceEntries for correct display order.
        /// Looks up def.Note by ID for the comment above each entry's Enable line.
        /// </summary>
        private void WriteItemSection(StreamWriter writer)
        {
            writer.WriteLine($"[{Constants.Config.SectionItems}]");
            writer.WriteLine("# Each resource has two settings:");
            writer.WriteLine("#   Enable{Name} = true/false");
            writer.WriteLine("#   {Name}Label  = display text shown on the minimap pin");
            writer.WriteLine();

            // Build note lookup from resource definitions: ResourceEntry doesn't store Note
            // separately, but we need def.Note to write the comment above each entry.
            var noteById = RS_ResourceDefinitions.GetDefinitions()
                .GroupBy(d => d.Id)
                .ToDictionary(g => g.Key, g => g.First().Note);

            foreach (var cat in Categories)
            {
                if (cat.Entries.Count == 0) continue;

                // Skip ModSettings: GUI navigation only, no resource entries
                if (cat.Id == Cat.ModSettings) continue;

                string divider = new string('=', Math.Max(0, Constants.Config.SectionDividerWidth - cat.DefaultLabel.Length));
                writer.WriteLine($"# {cat.DefaultLabel} {divider}");

                foreach (var entry in cat.Entries)
                {
                    writer.WriteLine($"Enable{entry.Id} = {entry.Enabled.ToString().ToLower()}");
                    writer.WriteLine($"{entry.Id}Label = \"{entry.UserLabel}\"");

                    if (noteById.TryGetValue(entry.Id, out string note) && !string.IsNullOrEmpty(note))
                        writer.WriteLine($"# Note: {note}");

                    writer.WriteLine();
                }
            }
        }

        // ============================================================================
        // CONFIG PARSING
        // ============================================================================

        /// <summary>
        /// Parses the config file line by line.
        /// Tracks which keys were found for missing-setting detection.
        /// </summary>
        private void ParseConfigFile()
        {
            string[] lines = File.ReadAllLines(configFilePath);
            string currentSection = "";
            int lineNumber = 0;

            _loadedKeys.Clear();

            DebugLogger.Trace($"Read {lines.Length} lines from config");

            foreach (string line in lines)
            {
                lineNumber++;
                string trimmed = line.Trim();

                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                    continue;

                if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                {
                    currentSection = trimmed.Substring(1, trimmed.Length - 2); // strip '[' and ']'
                    DebugLogger.Trace($"Found section [{currentSection}] at line {lineNumber}");
                    continue;
                }

                if (trimmed.Contains("="))
                    ParseConfigLine(currentSection, trimmed);
            }

            DebugLogger.Trace($"Config loaded - ShowLabels: {General.ShowLabels}, ScanInterval: {General.ScanInterval}");
        }

        private void ParseConfigLine(string section, string line)
        {
            string[] parts = line.Split(new char[] { '=' }, 2);
            if (parts.Length != 2) return;

            string key   = parts[0].Trim();
            string value = parts[1].Trim();

            // Strip inline comments only for unquoted values; quoted values in custom
            // labels (e.g. "Best #1 Deposit") should be left intact.
            if (value.StartsWith("\"") && value.EndsWith("\""))
                value = value.Substring(1, value.Length - 2); // strip surrounding quote characters
            else
            {
                int commentIndex = value.IndexOf('#');
                if (commentIndex >= 0)
                    value = value.Substring(0, commentIndex).Trim();
            }

            DebugLogger.Trace($"Setting {section}.{key} = '{value}'");

            string fullKey = $"{section}.{key}";
            _loadedKeys.Add(fullKey);
            ApplyConfigValue(section, key, value);
        }

        /// <summary>
        /// Compares loaded config keys against all registered setters to detect
        /// missing settings. Triggers a resave when any are missing or when invalid
        /// values were corrected during parsing.
        /// </summary>
        private void HandleConfigMigration()
        {
            var missing = _configSetters.Keys.Where(k => !_loadedKeys.Contains(k)).ToList();

            if (missing.Count > 0 || _configNeedsResave)
            {
                if (missing.Count > 0)
                {
                    DebugLogger.Info($"Found {missing.Count} missing settings, adding with defaults");
                    foreach (var s in missing)
                        DebugLogger.DebugMessage($"  Missing: {s}");
                }
                if (_configNeedsResave)
                    DebugLogger.Info("Invalid config values were corrected, resaving");
                SaveConfig();
            }
            else
            {
                DebugLogger.Trace("Config is up to date");
            }
        }

        // ============================================================================
        // PARSING HELPERS
        // ============================================================================

        private bool ParseBool(string value)
        {
            return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Parses a string as a float, clamping to [minValue, maxValue].
        /// Returns defaultValue and flags a resave if the value is missing,
        /// unparseable, or out of range.
        /// </summary>
        private float ParseFloat(string value, string key = "float", float defaultValue = DEFAULT_FLOAT_FALLBACK, float minValue = DEFAULT_FLOAT_FALLBACK, float maxValue = float.MaxValue)
        {
            if (float.TryParse(value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out float result))
            {
                if (result < minValue)
                {
                    DebugLogger.Warning($"ConfigManager: '{key}' value ({result}) is too low, minimum is {minValue}, resetting to default ({defaultValue})");
                    _configNeedsResave = true;
                    return defaultValue;
                }
                if (result > maxValue)
                {
                    DebugLogger.Warning($"ConfigManager: '{key}' value ({result}) is too high, maximum is {maxValue}, resetting to default ({defaultValue})");
                    _configNeedsResave = true;
                    return defaultValue;
                }
                return result;
            }
            DebugLogger.Warning($"ConfigManager: '{key}' value ('{value}') is not a valid number, resetting to default ({defaultValue})");
            _configNeedsResave = true;
            return defaultValue;
        }

        private void ParseHotkey(string value)
        {
            if (Enum.TryParse<KeyCode>(value, out KeyCode code))
            {
                General.HotkeyString = value;
                General.HotkeyCode   = code;
            }
            else
            {
                DebugLogger.Warning($"ConfigManager: 'Hotkey' value '{value}' is not a valid KeyCode, using default ({HOTKEY_DEFAULT})");
                General.HotkeyString = HOTKEY_DEFAULT;
                General.HotkeyCode   = (KeyCode)System.Enum.Parse(typeof(KeyCode), HOTKEY_DEFAULT);
            }
        }
    }
}
