// ============================================================================
// RS_ResourceDefinitions.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Everything in this file exists to make the table readable.
//   Every data structure the resource pipeline depends on lives here:
//   ResourceDef, Filter, the MT and Icon enums, and the reflection machinery
//   that checks whether a pickable has been picked.
//
//   The actual resource list lives in RS_ResourceDefinitionTable.cs.
//   Adding a new resource there automatically adds it to config on next
//   load. Nothing in this file needs to change.
//
//   Note: MH(), CC(), and MT are brevity aliases -- short forms that
//   exist purely to keep table rows to one line. If you see them in
//   the table and wonder why they're so terse, this is why.
//
//   Also, Filter.MaterialHint is not a filter. It lives here anyway.
//   It has accepted this about itself.
//
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Pinsanity
{
    // ============================================================================
    // MATERIAL TARGET (abbreviated to "MT" to conserve screen space in the table)
    // ============================================================================

    /// <summary>
    /// Specifies which object in the hierarchy to check for material name matching.
    /// MT.Child, MT.GCFrags, and MT.GGChild all trigger per-fragment scanning
    /// (one pin per active fragment). The variant determines which level of the
    /// hierarchy the fragments live at.
    /// </summary>
    public enum MT
    {
        Self,             // Check the matched object's own MeshRenderer
        Child,            // Check each child's MeshRenderer; pins one per active child fragment
        GCFrags,          // Pins one per active grandchild fragment; used for skull/brain/rib deposits
        GGChild,          // Check great-grandchild MeshRenderer; pins one per active great-grandchild fragment
    }

    // ============================================================================
    // ICON STRATEGY (where to get the icon for a resource's map pin)
    // ============================================================================

    public enum Icon
    {
        Pickable,           // From Pickable component on matched object
        PickableItem,       // From PickableItem component on matched object
        DropOnDestroyed,    // From DropOnDestroyed component on matched object
        ObjectDB,           // ObjectDB/ZNetScene lookup by iconHint name
        PinType,            // No custom sprite; iconHint is "IconN" pin type
    }

    // ============================================================================
    // FILTER DESCRIPTORS
    // ============================================================================

    public class Filter
    {
        public enum FilterType
        {
            None,
            NameExcludes,
            HoneyCount,
            ChestContents,
        }

        public FilterType Type       { get; private set; }
        public string     Value      { get; private set; }
        public string     ValueLower { get; private set; }

        private Filter(FilterType type, string value = null)
        {
            Type       = type;
            Value      = value;
            ValueLower = value?.ToLower();
        }

        public static readonly Filter HoneyCount               =  new Filter(FilterType.HoneyCount);
        public static Filter ChestContents()                   => new Filter(FilterType.ChestContents);
        public static Filter ChestContents(string itemName)    => new Filter(FilterType.ChestContents, itemName);

        public static Filter NameExcludes(string value) => new Filter(FilterType.NameExcludes, value);

        /// <summary>
        /// Carries a material name hint string for deposit type identification.
        /// Not a filter: applies no runtime filtering logic. FilterType.None
        /// means the scanner ignores it as a filter condition. The Value string
        /// is read directly by ProcessFragmentedDeposit to confirm deposit type
        /// via child 0's material name.
        ///
        /// "Filter" is used as the factory/namespace for all match-condition
        /// descriptors passed into TrackResource(). MaterialHint lives here
        /// because it belongs with the other descriptor factories, carries its
        /// data the same way, and keeps the table's import surface minimal.
        ///
        /// MH() is the table-brevity alias; the short form is intentional.
        /// </summary>
        public static Filter MaterialHint(string value) => new Filter(FilterType.None, value);
        public static Filter MH(string value)           => MaterialHint(value);  // table-brevity alias

        /// <summary>
        /// ChestContents filter: detects empty/full state or presence of a specific item.
        /// CC() / CC(itemName) are table-brevity aliases. Same rationale as MT and MH().
        /// </summary>
        public static Filter CC()                    => ChestContents();          // table-brevity alias
        public static Filter CC(string itemName)     => ChestContents(itemName);  // table-brevity alias
    }

    // ============================================================================
    // RESOURCE DEFINITION: Data container, no logic
    // ============================================================================

    public class ResourceDef
    {
        public string    Id                     { get; set; }
        public string    FriendlyName           { get; set; }
        public string    ParentName             { get; set; }
        public string    ChildName              { get; set; }    // Supports pipe-separated alternatives e.g. "child_a|child_b"
        public string    GrandchildName         { get; set; }
        public string    GreatGrandchildName    { get; set; }
        public string    Category               { get; set; }
        public bool      CheckMPicked           { get; set; }
        public Filter    ResourceFilter         { get; set; }
        public MT?       MaterialTarget         { get; set; }
        public Icon      IconStrategy           { get; set; }
        public string    IconHint               { get; set; }
        public bool      EnabledByDefault       { get; set; }
        public string    Note                   { get; set; }

        /// <summary>
        /// Returns the display label from config, or FriendlyName as fallback.
        /// </summary>
        public string GetLabel(ConfigManager config)
        {
            var entry = config.FindEntry(Id);
            if (entry == null)
            {
                DebugLogger.Warning($"ResourceDef.GetLabel: no config entry found for '{Id}', using FriendlyName as fallback");
                return FriendlyName;
            }
            return entry.UserLabel;
        }

        /// <summary>
        /// Returns true if both this resource and its category are enabled in config.
        /// </summary>
        public bool IsEnabled(ConfigManager config)
        {
            if (!config.IsResourceEnabled(Id)) return false;

            var cat = config.FindCategory(Category);
            if (cat != null)
                return cat.Enabled;

            DebugLogger.Error($"Resource '{Id}' belongs to an unknown category '{Category}' and will be skipped. This is a bug; please report it ... or fix it, if you're playing with the code yourself :)");
            return false;
        }
    }
    
    // ============================================================================
    // RESOURCE DEFINITIONS: Infrastructure only
    // The actual resource list lives in RS_ResourceDefinitionTable.cs
    // ============================================================================

    public static class RS_ResourceDefinitions
    {
        private static FieldInfo pickedField;
        
        // Doomsday scenario: Valheim devs rename the 'm_picked' field for whatever reason,
        // causing all CheckMPicked resources to pin regardless of picked state.
        private static bool _hasLoggedPickedFieldWarning = false;

        static RS_ResourceDefinitions()
        {
            pickedField = typeof(Pickable).GetField(Constants.Valheim.PickedFieldName,
                BindingFlags.NonPublic | BindingFlags.Instance);

            if (pickedField == null)
                DebugLogger.Error($"RS_ResourceDefinitions: reflection field '{Constants.Valheim.PickedFieldName}' not found on Pickable: CheckMPicked will always return false. This likely means Valheim renamed the field after a game update.");
        }

        /// <summary>
        /// Checks if a Pickable object is available (not already picked).
        /// Used by the scanner for all resources where CheckMPicked = true.
        /// </summary>
        public static bool IsPickableAvailable(GameObject candidate)
        {
            var pickable = candidate.GetComponent<Pickable>();
            if (pickable != null && pickedField != null)
                return !(bool)pickedField.GetValue(pickable);

            // "m_picked" field was not found: likely renamed after a game update.
            // All CheckMPicked resources will be pinned regardless of picked state.
            if (!_hasLoggedPickedFieldWarning)
            {
                _hasLoggedPickedFieldWarning = true;
                DebugLogger.Error("IsPickableAvailable: game code has changed! pickedField is now null, and all CheckMPicked resources will be pinned regardless of picked state. See startup error for cause.");
            }
            return false;
        }

        /// <summary>
        /// Returns the complete list of all trackable resources.
        /// Delegates to RS_ResourceDefinitionTable for the actual entries.
        /// </summary>
        public static List<ResourceDef> GetDefinitions()
        {
            return RS_ResourceDefinitionTable.GetDefinitions();
        }
    }
}
