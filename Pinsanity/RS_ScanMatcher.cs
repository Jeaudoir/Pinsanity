// ============================================================================
// RS_ScanMatcher.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Lookup, matching, routing, and hierarchy helpers for RS_ResourceScanner.
//   Partial class: compiles as part of RS_ResourceScanner with no change to
//   its public surface.
//
//   You've reached the unglamorous middle of the pipeline. No hero story
//   here: it just makes sure the right things end up in the right hands.
//
//   Meet TryMatchDefs: a diligent bouncer who actually wants to let
//   people in. Exact name? Welcome. Noisy name? Let me clean it for you,
//   try again. Still nothing? A last resort prefix scan. Only then:
//   sorry, turned away. Rules are rules.
//
//   Occasionally, two objects arrive wearing identical costumes. Same
//   parent, same material, completely indistinguishable. The bouncer
//   leans in and asks: what is the name of your first child? One says
//   Skull. One says Ribs. The bouncer waves them through.
//
//   And at the end of PinStandardResource, after every check has passed:
//   dots appear on the map. Made it!
//
// CONTENTS:
//   ProcessObject            - per-candidate entry point; dispatches to all handlers
//   TryMatchDefs             - three-stage dictionary lookup (exact → strip → prefix)
//   RouteFragment            - deposit-type identification and routing to RS_FragmentProcessor
//   IsSkeletonExteriorMatch  - giant_skeleton_exterior disambiguation helper
//   StripNumericSuffix       - removes (Clone) / " (N)" / trailing digits for lookup retry
//   PinStandardResource      - hierarchy validation and minimap pin add for normal resources
//   FindChildByName          - recursive child search with pipe-alternative support
//
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Pinsanity
{
    public partial class RS_ResourceScanner
    {
        // ============================================================================
        // OBJECT PROCESSOR
        // ============================================================================

        /// <summary>
        /// Attempts to match a single candidate GameObject against the lookup dictionary.
        /// First tries the exact name. On a miss, strips trailing digits and (Clone)
        /// and tries again. This handles numeric dungeon entrance variants like
        /// Crypt4(Clone) -> Crypt, TrollCave02(Clone) -> TrollCave, etc.
        /// For each matched ResourceDef, delegates to the appropriate handler.
        /// All dispatch decisions are consolidated here: fragment routing, special cases,
        /// and standard pinning all branch from this single entry point.
        /// </summary>
        private void ProcessObject(GameObject candidate,
            HashSet<GameObject> foundResources, HashSet<int> foundDepositParentIds, ref int newPins)
        {
            string candidateName = candidate.name;
            var timer = Stopwatch.StartNew();

            // See TryMatchDefs() for the three-stage lookup logic.
            if (!TryMatchDefs(candidateName, out List<ResourceDef> matchedDefs, timer))
                return;

            // Standard (non-fragment) defs: route to appropriate handler
            foreach (var def in matchedDefs)
            {
                if (def.MaterialTarget == MT.Child || def.MaterialTarget == MT.GCFrags)
                    continue;

                // Deep fragmented deposit routing (was inside ProcessMatch)
                if (def.MaterialTarget == MT.GGChild)
                {
                    _definitionMatches++;
                    _fragmentProcessor.ProcessDeepFragmentedDeposit(candidate, def, foundResources, ref newPins);
                    continue;
                }

                // Honey count routing
                if (def.ResourceFilter?.Type == Filter.FilterType.HoneyCount)
                {
                    _definitionMatches++;
                    _specialCaseProcessor.ProcessBeehive(candidate, def, foundResources, ref newPins);
                    continue;
                }

                // Chest contents routing
                if (def.ResourceFilter?.Type == Filter.FilterType.ChestContents)
                {
                    _definitionMatches++;
                    _specialCaseProcessor.ProcessChest(candidate, def, foundResources, ref newPins);
                    continue;
                }

                _definitionMatches++;
                PinStandardResource(candidate, def, foundResources, foundDepositParentIds, ref newPins);
            }

            // Fragment defs: material-first identification
            // All "___MineRock5" objects share the same name; the parent's own material
            // is the fastest way to identify deposit type without iterating definitions.
            bool hasFragmentDef = false;
            foreach (var def in matchedDefs)
            {
                if (def.MaterialTarget == MT.Child || def.MaterialTarget == MT.GCFrags)
                { hasFragmentDef = true; break; }
            }

            if (hasFragmentDef)
                RouteFragment(candidate, matchedDefs, foundResources, foundDepositParentIds, ref newPins);
        }

        /// <summary>
        /// Three-stage dictionary lookup for a candidate name.
        /// Stage 1: exact match.
        /// Stage 2: strip (Clone) / " (N)" / trailing digits, retry exact.
        /// Stage 3: prefix wildcard scan.
        /// Returns true and populates <paramref name="defs"/> on any match;
        /// returns false if no definition covers this name.
        /// </summary>
        private bool TryMatchDefs(string candidateName, out List<ResourceDef> defs, Stopwatch timer)
        {
            // Stage 1
            timer.Restart();
            bool matched = _lookup.TryGetValue(candidateName, out defs);
            _timings.DictLookup += timer.ElapsedTicks;

            if (matched)
            {
                _dictMatches++;
                return true;
            }

            // Stage 2
            timer.Restart();
            string stripped = StripNumericSuffix(candidateName);
            // If 'stripped' is null, 'defs' remains null from Stage 1's failed TryGetValue;
            // 'matched' stays false so the caller never dereferences it. Safe, but worth knowing if refactoring.
            if (stripped != null)
                matched = _lookup.TryGetValue(stripped, out defs);
            _timings.NumericStrip += timer.ElapsedTicks;

            if (matched)
            {
                _numericStripMatches++;
                return true;
            }

            // Stage 3
            timer.Restart();
            for (int i = 0; i < _prefixEntries.Count; i++)
            {
                if (candidateName.StartsWith(_prefixEntries[i].Prefix, StringComparison.Ordinal))
                {
                    defs    = _prefixEntries[i].Defs;
                    matched = true;
                    break;
                }
            }
            // Stage 3: prefix wildcard scan; tracked separately from dict lookup and numeric strip.
            _timings.PrefixScan += timer.ElapsedTicks;

            return matched;
        }

        // ============================================================================
        // FRAGMENT ROUTING
        // ============================================================================

        /// <summary>
        /// Identifies which kind of fragmented deposit an object is, using the deposit
        /// type cache where possible, and routes to the appropriate RS_FragmentProcessor method.
        /// Called only when at least one matched def is a fragment type (MT.Child or MT.GCFrags).
        /// On a cache miss, reads the parent MeshRenderer material once to identify
        /// deposit type, then caches the result for all future scans.
        /// </summary>
        private void RouteFragment(GameObject candidate, List<ResourceDef> matchedDefs,
            HashSet<GameObject> foundResources, HashSet<int> foundDepositParentIds, ref int newPins)
        {
            int instanceId = candidate.GetInstanceID();

            // Cache hit: already identified or ruled out
            if (_depositTypeCache.TryGetValue(instanceId, out string cachedDefId))
            {
                foundDepositParentIds.Add(instanceId);
                if (cachedDefId == Constants.Scanning.DepositTypeSentinel) return;

                foreach (var def in matchedDefs)
                {
                    if (def.Id != cachedDefId) continue;
                    _definitionMatches++;
                    _fragmentProcessor.ProcessOrMaintainDeposit(candidate, def, foundResources, foundDepositParentIds, ref newPins);
                    break;
                }
                return;
            }

            // Cache miss: read parent material once to identify deposit type
            MeshRenderer parentRenderer = candidate.GetComponent<MeshRenderer>();
            if (parentRenderer == null || parentRenderer.sharedMaterial == null)
            {
                DebugLogger.DebugMessage($"RouteFragment: {candidate.name} [ID:{instanceId}] has no MeshRenderer; sentinel cached");
                _depositTypeCache[instanceId] = Constants.Scanning.DepositTypeSentinel;
                foundDepositParentIds.Add(instanceId);
                return;
            }

            string parentMaterial = parentRenderer.sharedMaterial.name;
            if (parentMaterial.EndsWith(Constants.Valheim.MaterialInstanceSuffix, StringComparison.Ordinal))
                parentMaterial = parentMaterial.Substring(0, parentMaterial.Length - Constants.Valheim.MaterialInstanceSuffix.Length);
            DebugLogger.Trace($"RouteFragment: {candidate.name} [ID:{instanceId}] parent material='{parentMaterial}'");

            // Plain rock: fastest possible exit, no further checks needed
            if (parentMaterial == Constants.Valheim.PlainRockMaterial)
            {
                DebugLogger.Trace($"RouteFragment: {candidate.name} [ID:{instanceId}] plain rock; sentinel cached");
                _depositTypeCache[instanceId] = Constants.Scanning.DepositTypeSentinel;
                foundDepositParentIds.Add(instanceId);
                return;
            }

            // Match against known deposit materials using each def's ResourceFilter.ValueLower.
            // For giant_skeleton_exterior (skull vs ribs), material alone is ambiguous, so
            // IsSkeletonExteriorMatch() peeks at child 0 to disambiguate.
            foreach (var def in matchedDefs)
            {
                if (def.MaterialTarget != MT.Child && def.MaterialTarget != MT.GCFrags) continue;
                if (def.ResourceFilter?.ValueLower == null) continue;

                if (!parentMaterial.ToLower().Contains(def.ResourceFilter.ValueLower)) continue;

                if (def.ResourceFilter.ValueLower == "giant_skeleton_exterior"
                    && !IsSkeletonExteriorMatch(candidate, def))
                    continue;

                DebugLogger.DebugMessage($"RouteFragment: {candidate.name} [ID:{instanceId}] identified as {def.Id}; caching");
                _depositTypeCache[instanceId] = def.Id;
                foundDepositParentIds.Add(instanceId);
                _definitionMatches++;
                _fragmentProcessor.ProcessOrMaintainDeposit(candidate, def, foundResources, foundDepositParentIds, ref newPins);
                return;
            }

            // Fallback sentinel: material didn't match any known deposit type
            DebugLogger.DebugMessage($"RouteFragment: {candidate.name} [ID:{instanceId}] unrecognized material '{parentMaterial}'; sentinel cached");
            _depositTypeCache[instanceId] = Constants.Scanning.DepositTypeSentinel;
            foundDepositParentIds.Add(instanceId);
        }

        /// <summary>
        /// Returns true if this "___MineRock5" object is the skull or rib deposit type
        /// indicated by def.ChildName. Used when material alone is ambiguous:
        /// giant_skeleton_exterior is shared by both skull and rib deposits.
        /// </summary>
        private static bool IsSkeletonExteriorMatch(GameObject candidate, ResourceDef def)
        {
            if (candidate.transform.childCount == 0) return false;
            string child0 = candidate.transform.GetChild(0).name; // child 0 holds the exterior mesh name used to identify giant skeleton deposits
            return child0.StartsWith(def.ChildName);
        }

        // ============================================================================
        // STRING HELPERS: name stripping for lookup retry
        // ============================================================================

        /// <summary>
        /// Strips Unity runtime noise from an object name and returns the clean base name,
        /// enabling a second lookup attempt against the definition table.
        ///
        /// This handles numeric variants automatically: "Crypt4(Clone)" becomes "Crypt",
        /// matching the table key regardless of how many crypt variants might be added in
        /// the final version of the game. (You never know...)
        ///
        /// Three-stage stripping (order matters):
        ///   Stage 1: Remove "(Clone)" suffix - "Crypt4(Clone)"        -> "Crypt4"
        ///   Stage 2: Remove " (N)" suffix    - "morgenhole_pile (11)" -> "morgenhole_pile"
        ///   Stage 3: Remove trailing digits  - "Crypt4"               -> "Crypt"
        ///
        /// Returns null if nothing was stripped (no retry needed).
        /// </summary>
        private string StripNumericSuffix(string name)
        {
            string processedName = name;

            // Stage 1
            if (processedName.EndsWith(Constants.Valheim.CloneSuffix))
                processedName = processedName.Substring(0, processedName.Length - Constants.Valheim.CloneSuffix.Length);

            // Stage 2
            processedName = StripParentheticalSuffix(processedName);

            // Stage 3
            int end = processedName.Length;
            while (end > 0 && char.IsDigit(processedName[end - 1]))
                end--;

            if (processedName == name) return null;
            if (end == 0) return null;

            return processedName.Substring(0, end);
        }

        /// <summary>
        /// Strips a space-delimited parenthetical numeric suffix of the form " (N)"
        /// from the end of a name, e.g. "morgenhole_pile (11)" → "morgenhole_pile".
        /// Returns the input unchanged if no such suffix is present.
        /// </summary>
        private static string StripParentheticalSuffix(string name)
        {
            if (!name.EndsWith(")")) return name;

            int openParen = name.LastIndexOf('(');
            if (openParen <= 0 || name[openParen - 1] != ' ') return name; // require space before '(' to distinguish " (N)" suffix from mid-name parens

            string inside = name.Substring(openParen + 1, name.Length - openParen - 2); // +1 skips '(', -2 removes both '(' and ')'
            if (inside.Length == 0) return name;

            foreach (char c in inside)
                if (!char.IsDigit(c)) return name;

            return name.Substring(0, openParen - 1); // -1 also strips the space before '('
        }

        // ============================================================================
        // STANDARD PINNING
        // ============================================================================

        /// <summary>
        /// Validates hierarchy and adds a minimap pin for a single matched resource.
        /// Handles the standard pin workflow: child/grandchild check, m_picked check,
        /// icon/label lookup, and pin add.
        /// </summary>
        private void PinStandardResource(GameObject candidate, ResourceDef def,
            HashSet<GameObject> foundResources, HashSet<int> foundDepositParentIds, ref int newPins)
        {
            var timer = Stopwatch.StartNew();

            // Name exclusion filter: applied here as a guard rather than a dispatch,
            // since it narrows the standard pin path rather than routing elsewhere.
            if (def.ResourceFilter?.Type == Filter.FilterType.NameExcludes
                && candidate.name.Contains(def.ResourceFilter.Value))
                return;

            // Child lookup
            timer.Restart();
            if (!string.IsNullOrEmpty(def.ChildName))
            {
                GameObject child = FindChildByName(candidate, def.ChildName);
                if (child == null)
                {
                    _timings.ChildLookup += timer.ElapsedTicks;
                    return;
                }

                // Grandchild lookup
                if (!string.IsNullOrEmpty(def.GrandchildName))
                {
                    GameObject grandchild = FindChildByName(child, def.GrandchildName);
                    if (grandchild == null)
                    {
                        _timings.ChildLookup += timer.ElapsedTicks;
                        return;
                    }
                }
            }
            _timings.ChildLookup += timer.ElapsedTicks;

            // m_picked check
            timer.Restart();
            if (def.CheckMPicked && !RS_ResourceDefinitions.IsPickableAvailable(candidate))
            {
                _timings.MPicked += timer.ElapsedTicks;
                return;
            }
            _timings.MPicked += timer.ElapsedTicks;

            // Confirm this object as "found" during this scan: keeps its pin alive in Step 6.
            foundResources.Add(candidate);

            // Skip pin-add work if already tracked.
            timer.Restart();
            bool isTracked = BepInExPlugin.IsTracked(candidate);
            _timings.TrackedCheck += timer.ElapsedTicks;

            if (!isTracked)
            {
                // Icon lookup (cached, except per-object PickableItem entries)
                timer.Restart();
                Sprite icon = _pinFormatter.GetCachedIcon(candidate, def);
                _timings.IconLookup += timer.ElapsedTicks;

                // Label get
                timer.Restart();
                string label = _pinFormatter.GetLabel(candidate, def);
                _timings.LabelGet += timer.ElapsedTicks;

                // Pin type
                timer.Restart();
                Minimap.PinType pinType = _pinFormatter.GetPinType(def);
                _timings.PinType += timer.ElapsedTicks;

                // Pin add
                timer.Restart();
                BepInExPlugin.AddResourcePin(candidate, label, icon, pinType);
                newPins++;
                _timings.PinAdd += timer.ElapsedTicks;

                DebugLogger.Trace($"Added pin for {def.Id} at {candidate.transform.position}");
            }
        }

        // ============================================================================
        // CHILD / HIERARCHY HELPERS
        // ============================================================================

        internal static GameObject FindChildByName(GameObject parent, string childName)
        {
            if (parent == null) return null;

            // childName supports pipe-separated alternatives e.g. "child_a|child_b"
            bool hasMultiple = childName.Contains("|");

            // Name matching delegated to ChildNameMatches() which handles both plain names
            // and pipe-separated alternatives.
            Transform parentTransform = parent.transform;
            for (int i = 0; i < parentTransform.childCount; i++)
            {
                Transform child = parentTransform.GetChild(i);
                if (ChildNameMatches(child, childName, hasMultiple))
                    return child.gameObject;
            }

            for (int i = 0; i < parentTransform.childCount; i++)
            {
                GameObject found = FindChildByName(parentTransform.GetChild(i).gameObject, childName);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>
        /// Returns true if <paramref name="child"/>'s name matches <paramref name="childName"/>,
        /// which may be a plain name or a pipe-separated list of alternatives.
        /// A match is either an exact name equality or a StartsWith prefix match.
        ///
        /// <paramref name="hasMultiple"/> is pre-computed by the caller to avoid
        /// repeated string.Contains calls inside the loop.
        /// </summary>
        private static bool ChildNameMatches(Transform child, string childName, bool hasMultiple)
        {
            if (hasMultiple)
            {
                foreach (string token in childName.Split('|'))
                    if (child.name == token || child.name.StartsWith(token))
                        return true;
                return false;
            }

            return child.name == childName || child.name.StartsWith(childName);
        }
    }
}
