// ============================================================================
// RS_IconManager.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Centralized icon lookup for all trackable resources.
//   Uses the ResourceDef's IconStrategy and IconHint to determine
//   which lookup method to use for each resource type.
//
//   Every resource on the map deserves a face. This file finds it: every
//   method in here is a different interrogation technique, and the question
//   is always the same: what does this thing look like?
//
//   Got a Pickable component? Talk! DropOnDestroyed? We know what you have
//   already, we'll use that. Name hint only, no component? Wise guy!
//   ZNetScene talks faster. ObjectDB knows everyone.
//
//   If it still don't have a face, it's time for a strip search. Plenny
//   Valheim prefabs wearing a "Pickable_" prefix and a "(Clone)" suffix.
//   Thin disguises. We take 'em off and try the name underneath.
//   Best effort. Not guaranteed.
//
//   In the end, if we know the player wants it, but we still don't know what
//   it looks like ... well, the search ends with null. The pin gets a dot.
//   The dot don't need a face. The player just needs to know it's there.
//
// ICON STRATEGIES:
//   Icon.Pickable        - Read from Pickable component on matched object
//   Icon.PickableItem    - Read from PickableItem component on matched object
//   Icon.DropOnDestroyed - Read from DropOnDestroyed component (first drop entry)
//   Icon.ObjectDB        - Look up prefab by IconHint in ObjectDB or ZNetScene
//   Icon.PinType         - No custom sprite; pin uses Valheim's built-in icon.
//                          IconHint is the pin type string ("Icon3", "Icon6" etc.)
//                          and is handled entirely by RS_PinFormatter.GetPinType()
//
// FALLBACK CHAIN:
//   If the primary strategy returns null, GetIcon attempts a clean-name
//   lookup via ObjectDB as a last resort before returning null.
//   A null icon results in the default dot pin sprite (Icon3) being used.
//
// ============================================================================

using System;
using UnityEngine;

namespace Pinsanity
{
    public static class RS_IconManager
    {
        // ============================================================================
        // PRIMARY ENTRY POINT
        // ============================================================================

        /// <summary>
        /// Returns the appropriate icon sprite for a matched resource object.
        /// Uses def.IconStrategy to select the lookup method and def.IconHint
        /// as the prefab name where applicable.
        /// Returns null for Icon.PinType (no custom sprite needed).
        /// </summary>
        public static Sprite GetIcon(GameObject source, ResourceDef def)
        {
            if (def == null) return null;

            try
            {
                switch (def.IconStrategy)
                {
                    case Icon.PinType:
                        // No custom sprite; no icon search, use a built-in map symbol (ex. dot, house, hammer, etc.)
                        return null;

                    case Icon.Pickable:
                        // Check object's Pickable component to find what item it yields, get that item's icon;
                        // if that fails, try looking up the item by name in the ObjectDB using clean prefab name
                        return ResolveIconFromComponent<Pickable>(source, c => c.m_itemPrefab)
                            ?? ResolveIconFromObjectDB(GetCleanItemName(source));

                    case Icon.PickableItem:
                        // Check object's PickableItem component (ex. dungeon loot); no meaningful fallback available
                        return ResolveIconFromComponent<PickableItem>(source, c => c.m_itemPrefab?.gameObject);

                    case Icon.DropOnDestroyed:
                        // Check what the object drops when destroyed (ex. ore deposits, beehives);
                        // if that fails, use the IconHint name to look it up in the ObjectDB
                        return ResolveIconFromDropOnDestroyed(source)
                            ?? ResolveIconFromDB(def.IconHint);

                    case Icon.ObjectDB:
                        // Find an object's specific icon directly by using IconHint name;
                        // try ZNetScene first (faster), then ObjectDB
                        return ResolveIconFromDB(def.IconHint);

                    default:
                        // Unknown strategy. Return null. Let the dot handle it.
                        // The dot always handles it.
                        return null;
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"RS_IconManager.GetIcon error for {def.Id}: {ex.Message}", ex);
                return null;
            }
        }

        /// <summary>
        /// Simpler version for cases where only a name hint is available and no
        /// ResourceDef exists (e.g. onion seeds in mountain chests). The casefile
        /// is gone: no IconStrategy, no ResourceDef, just a name hint and a
        /// GameObject of unknown persuasion. We walk every known component type
        /// in order of specificity and take the first answer we get.
        /// Same detective. Different energy.
        /// </summary>
        public static Sprite GetIcon(GameObject source, string itemNameHint)
        {
            // Name hint is more reliable than component inspection when available,
            // so try it first before falling back to runtime component walking.
            if (!string.IsNullOrEmpty(itemNameHint))
                return ResolveIconFromDB(itemNameHint);

            if (source != null)
            {
                // No hint available; walk all known component strategies in order
                // of specificity: PickableItem (dungeon loot) → Pickable (world items)
                // → DropOnDestroyed (destructibles). First non-null result wins.
                return ResolveIconFromComponent<PickableItem>(source, c => c.m_itemPrefab?.gameObject)
                    ?? ResolveIconFromComponent<Pickable>(source, c => c.m_itemPrefab?.gameObject)
                    ?? ResolveIconFromDropOnDestroyed(source);
            }

            return null;
        }

        // ============================================================================
        // STRATEGY IMPLEMENTATIONS
        // ============================================================================

        /// <summary>
        /// Core resolver for component-based icon lookup.
        /// Gets a component of type T, extracts its item prefab via the selector,
        /// then retrieves the icon from the prefab's ItemDrop.
        /// </summary>
        private static Sprite ResolveIconFromComponent<T>(GameObject source, Func<T, GameObject> prefabSelector)
            where T : Component
        {
            if (source == null) return null;
            T component = source.GetComponent<T>();
            if (component == null) return null;
            GameObject prefab = prefabSelector(component);
            if (prefab == null) return null;
            // The prefab itself doesn't hold the icon: ItemDrop is Valheim's
            // item data container and the authoritative source for inventory sprites.
            ItemDrop itemDrop = prefab.GetComponent<ItemDrop>();
            return itemDrop?.m_itemData?.GetIcon();
        }

        /// <summary>
        /// Gets icon from a DropOnDestroyed component.
        /// Used by ore deposits (obsidian, tin) and wild beehives.
        /// Reads the first drop entry as the representative item.
        /// </summary>
        private static Sprite ResolveIconFromDropOnDestroyed(GameObject source)
        {
            if (source == null) return null;
            var drops = source.GetComponent<DropOnDestroyed>()?.m_dropWhenDestroyed?.m_drops;
            if (drops == null || drops.Count == 0) return null;
            // index 0 is the primary drop (e.g. CopperOre and SilverOre). Later entries are
            // secondary drops (stone, etc.) and don't represent the resource visually.
            // In other words, we don't put collateral on the map.
            GameObject firstItem = drops[0].m_item;
            ItemDrop itemDrop = firstItem?.GetComponent<ItemDrop>();
            return itemDrop?.m_itemData?.GetIcon();
        }

        /// <summary>
        /// Resolves an icon by prefab name, trying ZNetScene first (faster),
        /// then falling back to ObjectDB.
        /// </summary>
        private static Sprite ResolveIconFromDB(string itemName)
        {
            return ResolveIconFromZNetScene(itemName)
                ?? ResolveIconFromObjectDB(itemName);
        }

        /// <summary>
        /// Gets icon by looking up a prefab name in ZNetScene.
        /// Faster than ObjectDB for items registered in the active scene.
        /// </summary>
        private static Sprite ResolveIconFromZNetScene(string itemName)
        {
            if (string.IsNullOrEmpty(itemName) || ZNetScene.instance == null)
                return null;

            GameObject prefab = ZNetScene.instance.GetPrefab(itemName);
            if (prefab == null) return null;

            DebugLogger.Trace($"RS_IconManager: Found '{itemName}' in ZNetScene");
            ItemDrop itemDrop = prefab.GetComponent<ItemDrop>();
            return itemDrop?.m_itemData?.GetIcon();
        }

        /// <summary>
        /// Gets icon by looking up a prefab name in ObjectDB.
        /// </summary>
        private static Sprite ResolveIconFromObjectDB(string itemName)
        {
            if (string.IsNullOrEmpty(itemName) || ObjectDB.instance == null)
                return null;

            GameObject exactPrefab = ObjectDB.instance.GetItemPrefab(itemName);
            if (exactPrefab != null)
            {
                DebugLogger.Trace($"RS_IconManager: Found '{itemName}' in ObjectDB (exact)");
                ItemDrop itemDrop = exactPrefab.GetComponent<ItemDrop>();
                return itemDrop?.m_itemData?.GetIcon();
            }

            DebugLogger.Warning($"RS_IconManager: No icon found for '{itemName}'");
            return null;
        }

        // ============================================================================
        // UTILITY
        // ============================================================================

        /// <summary>
        /// Extracts a clean item name from a GameObject's Pickable component.
        /// Removes "Pickable_" prefix and "(Clone)" suffix.
        /// Used as a fallback hint for ObjectDB lookup when component lookup fails.
        /// </summary>
        private static string GetCleanItemName(GameObject source)
        {
            try
            {
                if (source == null) return null;

                Pickable pickable = source.GetComponent<Pickable>();
                if (pickable?.m_itemPrefab != null)
                {
                    string name = pickable.m_itemPrefab.name;

                    // Valheim world-pickable prefabs often use a "Pickable_" prefix
                    // (e.g. "Pickable_Mushroom") that doesn't appear in ObjectDB.
                    // Stripping it is a best-effort fallback, not guaranteed to match.
                    if (name.StartsWith(Constants.Valheim.PickablePrefix))
                        name = name.Substring(Constants.Valheim.PickablePrefix.Length);

                    // Instantiated prefabs get a "(Clone)" suffix appended by Unity at runtime;
                    // strip it so the name matches the registered ObjectDB entry.
                    if (name.EndsWith(Constants.Valheim.CloneSuffix))
                        name = name.Substring(0, name.Length - Constants.Valheim.CloneSuffix.Length);

                    return name;
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"RS_IconManager.GetCleanItemName error: {ex.Message}", ex);
            }
            return null;
        }
    }
}