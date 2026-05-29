// ============================================================================
// RS_SpecialCaseProcessor.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Handles pinning logic for resources that require special handling beyond
//   a simple name match: treasure chests (empty/full state, specific item
//   detection) and player-built beehives (honey count tracking).
//
//   This file exists to handle exactly two resources. They could not be
//   more different.
//
//   First, the treasure chest. It might be empty. It might hold a specific
//   rare item. Checking is always deferred until after the main loop, because
//   the base entry must run first: its label changes when its contents change,
//   and its pin gets torn down and rebuilt. The chest is the one resource
//   that gets watched rather than simply found.
//
//   The beehive really wants to tell you how much honey it has. Getting it
//   to talk, however, requires finding a ZDO key called "level". Not "honey",
//   not "count", but "level", buried inside a component that gave no hints.
//   The beehive knows what it is. Valheim filed it under something else
//   entirely. Nice try, guys... but now everybody knows where it is.
//
// METHODS:
//   ProcessChest         - Pins chests; defers item-check entries for post-loop processing
//   ProcessChestItem     - Checks chest inventory for a specific item after main loop
//   BuildChestLabel      - Builds chest label, appending "(empty)" when inventory is empty
//   ProcessBeehive       - Pins beehives only when honey count > 0; tracks count changes
//   GetBeehiveHoneyCount - Reads honey count from ZDO
//
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Pinsanity
{
    public class RS_SpecialCaseProcessor
    {
        private readonly Dictionary<GameObject, int>                  _beehiveHoneyCounts;
        private readonly List<(GameObject resource, ResourceDef def)> _deferredChestItems;
        private readonly RS_PinFormatter                              _pinFormatter;
        private readonly RS_ResourceScanner.ScanTimings              _timings;
        private readonly Dictionary<GameObject, string> _chestLabels
            = new Dictionary<GameObject, string>();

        public RS_SpecialCaseProcessor(
            Dictionary<GameObject, int>                  beehiveHoneyCounts,
            List<(GameObject resource, ResourceDef def)> deferredChestItems,
            RS_PinFormatter                              pinFormatter,
            RS_ResourceScanner.ScanTimings               timings)
        {
            _beehiveHoneyCounts = beehiveHoneyCounts;
            _deferredChestItems = deferredChestItems;
            _pinFormatter       = pinFormatter;
            _timings            = timings;
        }

        // ============================================================================
        // SPECIAL CASE: TREASURE CHESTS
        // ============================================================================

        public void ProcessChest(GameObject chest, ResourceDef def,
            HashSet<GameObject> foundResources, ref int newPins)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                foundResources.Add(chest);
                bool   isTracked   = BepInExPlugin.IsTracked(chest);
                string itemName    = def.ResourceFilter.Value;
                bool   isItemCheck = !string.IsNullOrEmpty(itemName);

                if (isItemCheck)
                {
                    // Always defer item-check entries until after the main loop
                    // so the base chest entry always runs first every scan.
                    // This guarantees order-independence in the definition table.
                    _deferredChestItems.Add((chest, def));
                    return;
                }

                string currentLabel = _pinFormatter.ApplyShowLabels(BuildChestLabel(chest, def));

                bool hasLabelChanged = _chestLabels.TryGetValue(chest, out string prevLabel)
                    && prevLabel != currentLabel;

                if (isTracked && hasLabelChanged)
                {
                    BepInExPlugin.RemoveResourcePin(chest);
                    isTracked = false;
                    DebugLogger.DebugMessage($"Chest label changed: '{prevLabel}' -> '{currentLabel}', refreshing pin");
                }

                if (!isTracked)
                {
                    BepInExPlugin.AddResourcePin(chest, currentLabel, null, _pinFormatter.GetPinType(def));
                    newPins++;
                }

                _chestLabels[chest] = currentLabel;
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"Error processing chest: {ex.Message}", ex);
            }
            finally
            {
                _timings.Chest += timer.ElapsedTicks;
            }
        }
        
        public void ClearChestLabels()
        {
            _chestLabels.Clear();
            DebugLogger.Trace("RS_SpecialCaseProcessor: chest labels cleared");
        }

        // --- Called after main loop for deferred item-check chest entries ---
        public void ProcessChestItem(GameObject chest, ResourceDef def)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                Container container = chest.GetComponent<Container>();
                if (container == null) return;

                Inventory inventory = container.GetInventory();
                if (inventory == null) return;

                string itemName  = def.ResourceFilter.Value;
                int    itemCount = 0;

                foreach (ItemDrop.ItemData item in inventory.GetAllItems())
                {
                    DebugLogger.Trace($"Chest item: m_name='{item?.m_shared?.m_name}', prefab='{item?.m_dropPrefab?.name}'");
                    if (item?.m_shared?.m_name == itemName)
                        itemCount += item.m_stack;
                }

                if (itemCount > 0)
                {
                    string label = _pinFormatter.ApplyShowLabels($"{def.GetLabel(BepInExPlugin.ConfigManager)} ({itemCount})");
                    Sprite icon  = RS_IconManager.GetIcon(null, def.IconHint);
                    if (BepInExPlugin.IsTracked(chest))
                        BepInExPlugin.UpdateResourcePin(chest, label, icon);
                    else
                        BepInExPlugin.AddResourcePin(chest, label, icon, _pinFormatter.GetPinType(def));
                    DebugLogger.DebugMessage($"Chest contains {itemCount}x {itemName}");
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"Error processing chest item: {ex.Message}", ex);
            }
            finally
            {
                _timings.Chest += timer.ElapsedTicks;
            }
        }

        /// <summary>
        /// Builds the display label for a chest pin, appending "(empty)" when
        /// the container's inventory is empty. Shared by the add and refresh
        /// paths in ProcessChest.
        /// </summary>
        private string BuildChestLabel(GameObject chest, ResourceDef def)
        {
            string    baseLabel = def.GetLabel(BepInExPlugin.ConfigManager);
            Container container = chest.GetComponent<Container>();
            if (container != null)
            {
                Inventory inv = container.GetInventory();
                if (inv != null)
                    return inv.GetAllItems().Count == 0
                        ? $"{baseLabel} (empty)" : baseLabel;
            }
            return baseLabel;
        }

        // ============================================================================
        // SPECIAL CASE: PLAYER-BUILT BEEHIVE
        // ============================================================================

        public void ProcessBeehive(GameObject beehive, ResourceDef def,
            HashSet<GameObject> foundResources, ref int newPins)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                int honeyCount = GetBeehiveHoneyCount(beehive);

                bool hasCountChanged = _beehiveHoneyCounts.TryGetValue(beehive, out int prevCount)
                    && prevCount != honeyCount;

                if (honeyCount <= 0)
                {
                    _beehiveHoneyCounts.Remove(beehive);
                    return;
                }

                foundResources.Add(beehive);
                bool isTracked = BepInExPlugin.IsTracked(beehive);

                if (isTracked && hasCountChanged)
                {
                    BepInExPlugin.RemoveResourcePin(beehive);
                    isTracked = false;
                    DebugLogger.DebugMessage($"Beehive honey amount changed: {prevCount} -> {honeyCount}, refreshing pin");
                }

                if (!isTracked)
                {
                    string label = _pinFormatter.ApplyShowLabels($"{def.GetLabel(BepInExPlugin.ConfigManager)} ({honeyCount})");
                    Sprite icon  = _pinFormatter.GetCachedIcon(beehive, def);
                    BepInExPlugin.AddResourcePin(beehive, label, icon, _pinFormatter.GetPinType(def));
                    newPins++;
                    DebugLogger.DebugMessage($"Added beehive pin with {honeyCount} honey");
                }

                _beehiveHoneyCounts[beehive] = honeyCount;
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"Error processing beehive: {ex.Message}", ex);
            }
            finally
            {
                _timings.Beehive += timer.ElapsedTicks;
            }
        }

        private int GetBeehiveHoneyCount(GameObject beehive)
        {
            try
            {
                ZNetView znv = beehive.GetComponent<ZNetView>();
                if (znv != null && znv.IsValid())
                {
                    ZDO zdo = znv.GetZDO();
                    if (zdo != null) return zdo.GetInt(Constants.Valheim.BeehiveHoneyZdoKey, 0); // "level" is Valheim's ZDO key for honey count. We accept this and move on.
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"Error getting honey count: {ex.Message}", ex);
            }
            return 0;
        }
    }
}
