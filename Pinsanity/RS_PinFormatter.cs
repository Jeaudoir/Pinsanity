// ============================================================================
// RS_PinFormatter.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Assembles the visual presentation of a minimap pin: icon, label, and pin type.
//   All label construction and icon lookup for pins passes through this class.
//
//   Everything in the pipeline -- the scanning, the matching, the fragment
//   walking, the ZDO validation, the lava, the phantoms -- it all ends here.
//
//   RS_PinFormatter asks three quiet questions:
//     What does this thing look like?  (GetCachedIcon)
//     What do we call it?              (GetLabel)
//     What kind of dot do we use?      (GetPinType)
//
//   If it can't find an icon, it tries again next scan. No drama.
//   If it can't read a dungeon label, it falls back gracefully. No drama.
//   If the pin type is unrecognized, it returns Icon3 -- the humble dot.
//
//   When in doubt, just be a dot.
//
// METHODS:
//   GetCachedIcon       - Returns icon sprite, using cache where possible
//   GetLabel            - Returns display label for a matched resource
//   GetDungeonLootLabel - Builds label from PickableItem component for dungeon loot
//   ApplyShowLabels     - Returns label only if ShowLabels is enabled, otherwise empty string
//   GetPinType          - Resolves Minimap.PinType from a definition's IconHint
//
// ============================================================================

using System.Collections.Generic;
using UnityEngine;

namespace Pinsanity
{
    public class RS_PinFormatter
    {
        private readonly Dictionary<string, Sprite> _iconCache;

        public RS_PinFormatter(Dictionary<string, Sprite> iconCache)
        {
            _iconCache = iconCache;
        }

        // ============================================================================
        // ICON HELPERS
        // ============================================================================

        /// <summary>
        /// Returns the icon for a resource definition, using the cache where possible.
        /// PickableItem icons are not cached: each dungeon loot object may yield a
        /// different item, so the icon must be read from the component each time.
        /// All other strategies are cached by def.Id for the lifetime of the session.
        /// </summary>
        public Sprite GetCachedIcon(GameObject source, ResourceDef def)
        {
            if (def.IconStrategy == Icon.PickableItem)
                return RS_IconManager.GetIcon(source, def);

            if (!_iconCache.TryGetValue(def.Id, out Sprite icon))
            {
                icon = RS_IconManager.GetIcon(source, def);
                if (icon != null)
                    _iconCache[def.Id] = icon;
                else
                    DebugLogger.DebugMessage($"RS_PinFormatter.GetCachedIcon: NULL icon for '{def.Id}', will retry next scan");
            }
            return icon;
        }

        // ============================================================================
        // LABEL HELPERS
        // ============================================================================

        /// <summary>
        /// Returns the label if ShowLabels is enabled, otherwise empty string.
        /// All label construction should pass through this before use.
        /// </summary>
        public string ApplyShowLabels(string label)
        {
            return BepInExPlugin.ConfigManager.ShowLabels ? label : "";
        }

        public string GetLabel(GameObject source, ResourceDef def)
        {
            if (def.IconStrategy == Icon.PickableItem)
                return ApplyShowLabels(GetDungeonLootLabel(source, def));

            return ApplyShowLabels(def.GetLabel(BepInExPlugin.ConfigManager));
        }

        private string GetDungeonLootLabel(GameObject source, ResourceDef def)
        {
            try
            {
                PickableItem pickableItem = source.GetComponent<PickableItem>();
                if (pickableItem?.m_itemPrefab != null)
                {
                    ItemDrop itemDrop = pickableItem.m_itemPrefab.GetComponent<ItemDrop>();
                    if (itemDrop?.m_itemData?.m_shared != null)
                    {
                        // Localize the item name: dungeon loot labels appear in the player's
                        // own language. A small thing. Players who don't speak English will
                        // notice right away. Nobody else will have any idea.
                        string localizedName = global::Localization.instance != null
                            ? global::Localization.instance.Localize(itemDrop.m_itemData.m_shared.m_name)
                            : itemDrop.m_itemData.m_shared.m_name;
                        int stack = pickableItem.m_stack;
                        return stack > 1 ? $"{localizedName} ({stack})" : localizedName; // stack of 1 doesn't need a count shown
                    }
                }
            }
            catch (System.Exception ex)
            {
                DebugLogger.Error($"Error getting dungeon loot label: {ex.Message}", ex);
            }

            DebugLogger.DebugMessage($"GetDungeonLootLabel: falling back to def label for {source.name}");
            // Dungeon loot label couldn't be resolved. The debug log has opinions.
            // The player gets the default label, keeps calm and carries on.
            return def.GetLabel(BepInExPlugin.ConfigManager);
        }

        // ============================================================================
        // PIN TYPE HELPER
        // ============================================================================

        /// <summary>
        /// Resolves the pin type for a definition.
        /// If iconStrategy is PinType and iconHint is "IconN", parses N.
        /// Otherwise returns the default dot pin (Icon3).
        /// </summary>
        public Minimap.PinType GetPinType(ResourceDef def)
        {
            if (def.IconStrategy == Icon.PinType && !string.IsNullOrEmpty(def.IconHint)
                && def.IconHint.StartsWith(Constants.Pins.PinTypePrefix))
            {
                if (int.TryParse(def.IconHint.Substring(Constants.Pins.PinTypePrefixLength), out int pinIndex))
                    return (Minimap.PinType)pinIndex;
            }
            return Minimap.PinType.Icon3; // when in doubt, just be a dot.
        }
    }
}
