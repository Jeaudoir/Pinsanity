// ============================================================================
// RS_FragmentProcessor.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Handles pinning of all metal and marble deposits that shatter into fragments.
//   Called by other classes' ProcessObject() and RouteFragment() for...
//     - child-level fragments (copper, silver, ancient weapons)
//     - grandchild-level fragments (skulls, ribs, brains)
//   Also handles a deposit that doesn't shatter but presents its own challenges:
//     - great-grandchild-level fragments (flametal spires)
//
//   Most of these are harmless. One of them is on a sinking lava monster.
//
// ABBREVIATIONS:
//   "MT" = "MaterialTarget" which tells the scanner which level of the object
//   hierarchy contains the mineable fragments (child, grandchild, or great-
//   grandchild).
//
// -----------------------------------------------------------------------
//
// MINABLE DEPOSITS HAVE TWO BEHAVIORS:
//
// SINGLE-OBJECT (Obsidian, Tin, MudPile):
//   One GameObject exists until fully mined. Tracked directly by name. Uses
//   DropOnDestroyed for icon since there's no Pickable component. Not handled
//   here.
//
// FRAGMENT-BASED (Copper, Silver, etc.):
//   Initially spawns as a single solid mesh (rock4_copper, silvervein, etc.).
//   On first pierce damage, that object is REPLACED by a "___MineRock5" parent
//   containing up to 130 individual Rock4_cell fragments (children). Each
//   fragment can be individually damaged and destroyed. Many fragments are
//   underground and invisible: pinning them is the whole point.
//
//   We track both stages:
//     Stage 1: the intact deposit (rock4_copper, silvervein): exact name match
//     Stage 2: individual fragments (___MineRock5 children): child name +
//              material filter to tell copper from other MineRock5 objects
//
//   "___MineRock5" is the internal Unity name Valheim assigns to the fragment
//   parent. The material filter (rock1_copper, rock3_silver, etc.) is the only
//   reliable way to tell copper fragments from plain rocks, since both share
//   the ___MineRock5 parent name.
//
// -----------------------------------------------------------------------
//
// METHODS AND PINNING MODELS; FOR DETAILED INFO SEE:
//   ProcessOrMaintainDeposit()     the MT.Child / MT.GCFrags pinning model.
//   ProcessDeepFragmentedDeposit() the MT.GGChild (flametal) pinning model.
//   ClearKnownFragments()          cache lifecycle.
//
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Pinsanity
{
    public class RS_FragmentProcessor
    {
        private readonly RS_PinFormatter                 _pinFormatter;
        private readonly RS_ResourceScanner.ScanTimings  _timings;

        // Maps a deposit's instance ID to its list of fragment GameObjects.
        // Populated on first encounter; used for maintenance on subsequent scans.
        private readonly Dictionary<int, List<GameObject>> _knownFragments
            = new Dictionary<int, List<GameObject>>();

        public RS_FragmentProcessor(RS_PinFormatter pinFormatter, RS_ResourceScanner.ScanTimings timings)
        {
            _pinFormatter = pinFormatter;
            _timings      = timings;
        }

        // ============================================================================
        // ENTRY POINT: MT.Child (copper, silver, etc) AND MT.GCFrags (skulls, ribs, etc)
        // ============================================================================

        /// <summary>
        /// Entry point for all MT.Child and MT.GCFrags deposits.
        /// Called by RouteFragment after deposit type has been confirmed and cached.
        /// Routes to PinNewDeposit on first encounter, MaintainDeposit on subsequent scans.
        /// </summary>
        public void ProcessOrMaintainDeposit(GameObject depositParent, ResourceDef def,
            HashSet<GameObject> foundResources, HashSet<int> foundDepositParentIds, ref int newPins)
        {
            int instanceId = depositParent.GetInstanceID();
            foundDepositParentIds.Add(instanceId);

            var timer = Stopwatch.StartNew();
            try
            {
                if (_knownFragments.TryGetValue(instanceId, out List<GameObject> fragments))
                    MaintainDeposit(depositParent, def, fragments, foundResources, ref newPins);
                else
                    PinNewDeposit(depositParent, def, instanceId, foundResources, ref newPins);
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"ProcessOrMaintainDeposit failed for '{depositParent.name}': {ex.Message}", ex);
            }
            finally
            {
                _timings.FragmentPin += timer.ElapsedTicks;
            }
        }

        /// <summary>
        /// Clears all stored fragment lists.
        /// Called by RS_ResourceScanner.ClearRuntimeState() and on scene load.
        /// </summary>
        public void ClearKnownFragments()
        {
            _knownFragments.Clear();
            DebugLogger.Trace("RS_FragmentProcessor: known fragments cleared");
        }

        // ============================================================================
        // PIN PATH: first encounter
        // ============================================================================

        /// <summary>
        /// Walks the deposit hierarchy, pins all active fragments, and stores the
        /// complete fragment list in _knownFragments for future maintenance scans.
        ///
        /// MT.Child (copper/silver): fragments are direct children of depositParent.
        /// MT.GCFrags (skulls/ribs/brains): fragments are children of child 0.
        /// </summary>
        private void PinNewDeposit(GameObject depositParent, ResourceDef def, int instanceId,
            HashSet<GameObject> foundResources, ref int newPins)
        {
            DebugLogger.DebugMessage($"RS_FragmentProcessor.PinNewDeposit: {depositParent.name} [ID:{instanceId}], def={def.Id}");

            Transform depositTransform = depositParent.transform;
            if (depositTransform.childCount == 0) return;

            Sprite          icon    = _pinFormatter.GetCachedIcon(depositParent, def);
            string          label   = _pinFormatter.GetLabel(depositParent, def);
            Minimap.PinType pinType = _pinFormatter.GetPinType(def);

            // Child 0 is the fragment container for GCFrags deposits (e.g. skull/rib/brain piles)
            Transform fragmentParent = (def.MaterialTarget == MT.Child)
                ? depositTransform
                : depositTransform.GetChild(0).transform;

            var fragmentList = new List<GameObject>();

            for (int i = 0; i < fragmentParent.childCount; i++)
            {
                GameObject fragment = fragmentParent.GetChild(i).gameObject;

                // MT.Child only: skip children that don't match the expected name prefix
                if (def.MaterialTarget == MT.Child && !fragment.name.StartsWith(def.ChildName))
                    continue;

                // Store all matching fragments regardless of active state:
                // inactive ones are already mined and will be skipped in MaintainDeposit
                fragmentList.Add(fragment);

                if (!fragment.activeSelf) continue;

                // Pin position: renderer bounds center if available, transform position otherwise.
                MeshRenderer mr     = fragment.GetComponent<MeshRenderer>();
                Vector3 pinPosition = (mr != null) ? mr.bounds.center : fragment.transform.position;

                foundResources.Add(fragment);
                PinShallowFragment(fragment, pinPosition, label, icon, pinType, ref newPins);
            }

            _knownFragments[instanceId] = fragmentList;
            DebugLogger.DebugMessage($"PinNewDeposit: stored {fragmentList.Count} fragments for deposit [ID:{instanceId}]");
        }

        /// <summary>
        /// Adds a minimap pin for a single shallow fragment (MT.Child / MT.GCFrags)
        /// if it is not already tracked.
        ///
        /// Pin position is the renderer bounds center when available, transform position otherwise.
        /// No try/catch: any exception propagates up so the caller's timing code still runs.
        /// </summary>
        private void PinShallowFragment(GameObject fragment, Vector3 pinPosition,
            string label, Sprite icon, Minimap.PinType pinType, ref int newPins)
        {
            if (BepInExPlugin.IsTracked(fragment)) return;

            DebugLogger.Trace($"PinNewDeposit: pinning {fragment.name} at {pinPosition}");
            BepInExPlugin.AddResourcePin(fragment, pinPosition, label, icon, pinType);
            newPins++;
        }

        // ============================================================================
        // MAINTAIN PATH: subsequent scans
        // ============================================================================

        /// <summary>
        /// Maintenance path for known deposits. Iterates the list of stored fragments
        /// (no hierarchy walk needed). Adds active fragments to foundResources so Step 6
        /// keeps their pins alive. Removes pins for any fragments that have gone
        /// inactive (mined out) since the last scan.
        /// </summary>
        private void MaintainDeposit(GameObject depositParent, ResourceDef def,
            List<GameObject> fragments, HashSet<GameObject> foundResources, ref int newPins)
        {
            int activeCount  = 0;
            int removedCount = 0;

            for (int i = 0; i < fragments.Count; i++)
            {
                GameObject fragment = fragments[i];
                if (fragment == null) continue;

                if (fragment.activeSelf)
                {
                    activeCount++;
                    foundResources.Add(fragment);
                }
                else if (BepInExPlugin.IsTracked(fragment))
                {
                    DebugLogger.DebugMessage($"MaintainDeposit: {fragment.name} inactive, removing pin");
                    BepInExPlugin.RemoveResourcePin(fragment);
                    removedCount++;
                    _timings.MinedFragRemovals++;
                }
            }

            DebugLogger.Trace($"RS_FragmentProcessor.MaintainDeposit: {depositParent.name} " +
                $"[ID:{depositParent.GetInstanceID()}] ({def.Id})" +
                $"{(removedCount > 0 ? " UPDATED" : "")}: " +
                $"{fragments.Count} known fragments ({activeCount} active" +
                $"{(removedCount > 0 ? $"; {removedCount} removed" : "; no changes since last scan")})");
        }

        // ============================================================================
        // MT.GGChild (FLAMETAL)
        // ============================================================================

        /// <summary>
        /// Pins each active great-grandchild fragment individually.
        /// Used for LeviathanLava (flametal spires) where the ore fragments
        /// are at: LeviathanLava -> visual -> minestuff -> default (x27).
        ///
        /// Navigation:
        ///   1. Find child matching def.ChildName ("visual")
        ///   2. Find grandchild matching def.GrandchildName ("minestuff")
        ///   3. Iterate great-grandchildren starting with def.GreatGrandchildName ("default")
        ///   4. Pin active ones, skip inactive (activeSelf = false means mined out)
        ///
        /// Phantom duplicate spires exist in the scene as visual-only LOD meshes with no
        /// network identity. The ZDO check at the top filters these out: only objects
        /// with a valid ZNetView represent real, mineable spires.
        ///
        /// Unlike MT.Child/GCFrags deposits, no fragment list is cached between
        /// scans: phantom duplicates require ZDO validation on every pass, making
        /// a stored list unreliable.
        ///
        /// Pin position uses MeshRenderer.bounds.center; falls back to transform
        /// position if bounds are zero. Dead reckoning, in bubbling lava.
        /// </summary>
        public void ProcessDeepFragmentedDeposit(GameObject depositParent, ResourceDef def,
            HashSet<GameObject> foundResources, ref int newPins)
        {
            ZNetView znv  = depositParent.GetComponent<ZNetView>();
            string zdoId  = (znv != null && znv.IsValid()) ? znv.GetZDO().m_uid.ToString() : "no-zdo";
            DebugLogger.Trace($"ProcessDeepFragmentedDeposit called for {depositParent.name} [ID:{depositParent.GetInstanceID()}] [ZDO:{zdoId}], def={def.Id}");

            // Skip phantom (no-ZDO) objects.
            // They look exactly like the real thing. They are not the real thing.
            // Valheim does this. We don't ask why anymore.
            if (znv == null || !znv.IsValid())
            {
                DebugLogger.DebugMessage($"  Skipping {depositParent.name} [ID:{depositParent.GetInstanceID()}]: no valid ZNetView");
                return;
            }

            var timer = Stopwatch.StartNew();
            try
            {
                // --- Step 1: Find named child ("visual") ---
                GameObject child = RS_ResourceScanner.FindChildByName(depositParent, def.ChildName);
                if (child == null)
                {
                    DebugLogger.DebugMessage($"ProcessDeepFragmentedDeposit: child '{def.ChildName}' not found on {depositParent.name}, skipping");
                    return;
                }

                // --- Step 2: Find named grandchild ("minestuff") ---
                GameObject grandchild = RS_ResourceScanner.FindChildByName(child, def.GrandchildName);
                if (grandchild == null)
                {
                    DebugLogger.DebugMessage($"ProcessDeepFragmentedDeposit: grandchild '{def.GrandchildName}' not found under '{child.name}', skipping");
                    return;
                }

                // --- Step 3: Iterate great-grandchildren ("default", "default (1)", etc.) ---
                Transform grandchildTransform = grandchild.transform;
                if (grandchildTransform.childCount == 0) return;

                Sprite          icon    = _pinFormatter.GetCachedIcon(depositParent, def);
                string          label   = _pinFormatter.GetLabel(depositParent, def);
                Minimap.PinType pinType = _pinFormatter.GetPinType(def);

                for (int i = 0; i < grandchildTransform.childCount; i++)
                {
                    GameObject fragment = grandchildTransform.GetChild(i).gameObject;

                    if (!fragment.name.StartsWith(def.GreatGrandchildName)) continue;

                    MeshRenderer mr = fragment.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled) continue;

                    // Explicit zero-vector guard: flametal spire bounds can be zero
                    // when the renderer is present but not yet fully initialized.
                    // Unlike shallow fragments, we do not fall back silently; if
                    // bounds are zero we use transform position as a safe fallback.
                    Vector3 pinPosition = mr.bounds.center != Vector3.zero
                        ? mr.bounds.center
                        : fragment.transform.position;

                    foundResources.Add(fragment);

                    // No try/catch: exceptions propagate to the outer try/finally in
                    // ProcessDeepFragmentedDeposit so _timings.DeepFragment still accumulates.
                    PinDeepFragment(fragment, pinPosition, def, label, icon, pinType, ref newPins);
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"ProcessDeepFragmentedDeposit failed for '{depositParent.name}': {ex.Message}", ex);
            }
            finally
            {
                _timings.DeepFragment += timer.ElapsedTicks;
            }
        }
        
        /// <summary>
        /// Adds a minimap pin for a single deep fragment (MT.GGChild / flametal)
        /// if it is not already tracked.
        ///
        /// Position is caller-resolved with the explicit zero-vector fallback that
        /// distinguishes deep fragments from shallow ones (see PinShallowFragment).
        ///
        /// Does NOT contain a try/catch: exceptions propagate to the outer try/finally
        /// in ProcessDeepFragmentedDeposit so that _timings.DeepFragment still accumulates
        /// even when a fragment throws mid-loop.
        /// </summary>
        private void PinDeepFragment(GameObject fragment, Vector3 pinPosition, ResourceDef def,
            string label, Sprite icon, Minimap.PinType pinType, ref int newPins)
        {
            if (!BepInExPlugin.IsTracked(fragment))
            {
                DebugLogger.Trace($"  Pinning fragment {fragment.name} at {pinPosition}");
                BepInExPlugin.AddResourcePin(fragment, pinPosition, label, icon, pinType);
                newPins++;
                DebugLogger.Trace($"  Added deep fragment pin for {def.Id} at {pinPosition}");
            }
            else
            {
                DebugLogger.Trace($"  Fragment {fragment.name} already tracked, skipping");
            }
        }
    }
}
