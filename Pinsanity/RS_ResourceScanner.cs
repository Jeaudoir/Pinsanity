// ============================================================================
// RS_ResourceScanner.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Core scanning engine. Owns the scan pipeline and exposes the public
//   methods other subsystems depend on.
//
//   Every few seconds, the scanner wakes up and asks every active object in
//   the world the same questions: Are you close enough? Do I know your name?
//   Are you what I think you are?
//
//   It has asked these questions before. It will ask them again. It remembers
//   almost nothing between scans: not because it can't, but because the world
//   changes, objects appear and disappear, and caching everything over a
//   2-hour play session would be far worse than asking again.
//
//   If the answer to all 3 questions is yes, it passes each object downstream
//   to be granted a dot on the map (if the player has chosen it as worthy).
//
//   And it's extremely precise about how long the whole thing takes, with a
//   14-bucket timing table that measures every step of the process to the
//   millisecond... with decimals. YES, NANOSECONDS. For a mod about putting
//   dots on a Viking map.
//
//   Though it was created for debugging, the table is still there, named
//   "Benchmark," for any other nerds out there who might love watching numbers
//   in a console window.
//
// ============================================================================
//
// SPLIT ACROSS TWO FILES:
//   RS_ResourceScanner.cs - scan pipeline, initialization, public API
//   RS_ScanMatcher.cs     - object matching, lookup, routing, hierarchy helpers
//                           (partial class; compiles as part of RS_ResourceScanner)
//
// FOR DETAILED INFO:
// See: Initialize()      for lookup structure and build strategy.
//      ScanAndUpdate()   for the scan pipeline overview.
//      RS_ScanMatcher.cs for hierarchy matching and special case routing.
//
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Pinsanity
{
    public partial class RS_ResourceScanner
    {
        // ============================================================================
        // SCAN TIMINGS
        // Keeps track of how long each part of every scan takes, for debug logging.
        // Passed into RS_FragmentProcessor and RS_SpecialCaseProcessor so their work
        // is fully accounted for in the Step 4 breakdown.
        // ============================================================================

        public class ScanTimings
        {
            // Lookup
            public long DictLookup   = 0;
            public long NumericStrip = 0;
            public long PrefixScan   = 0;

            // Hierarchy & fragment work
            public long ChildLookup  = 0;
            public long FragmentPin  = 0;
            public long DeepFragment = 0;

            // Validation
            public long MPicked      = 0;

            // Standard pinning
            public long TrackedCheck = 0;
            public long IconLookup   = 0;
            public long LabelGet     = 0;
            public long PinType      = 0;
            public long PinAdd       = 0;

            // Special cases
            public long Beehive      = 0;
            public long Chest        = 0;

            // Fragments that were active last scan but inactive this scan (mined out between scans)
            public int MinedFragRemovals = 0;

            public void Reset()
            {
                DictLookup = NumericStrip = PrefixScan  = ChildLookup = FragmentPin = DeepFragment = 0;
                MPicked    = TrackedCheck = IconLookup   = LabelGet    = 0;
                PinType    = PinAdd       = Beehive     = Chest       = 0;
                MinedFragRemovals = 0;
            }
        }

        private List<ResourceDef> _definitions;

        // Lookup dictionary (exact name → resource definitions) and prefix list
        // (wildcard patterns). Built once in Initialize() from all enabled resources.
        private Dictionary<string, List<ResourceDef>> _lookup;
        private List<(string Prefix, List<ResourceDef> Defs)> _prefixEntries;

        // Pre-filter: set of name prefixes derived from all known lookup keys.
        // Objects whose names don't start with any of these can never match; skip them
        // before attempting the more expensive exact lookup and numeric strip fallback.
        // See Constants.Scanning.LookupPrefixLength for the length constraint details.
        private HashSet<string> _knownPrefixes;

        // Whether to log per-step timing details.
        private bool IsBenchmark => BepInExPlugin.ConfigManager?.IsBenchmark ?? false;

        // Tracks honey counts of player-built beehives between scans
        private Dictionary<GameObject, int> _beehiveHoneyCounts
            = new Dictionary<GameObject, int>();

        // Scan timing accumulators: reset each scan, shared with subsystem processors
        private readonly ScanTimings _timings = new ScanTimings();

        // Scan counters: reset each scan
        private int _objectsInRange        = 0;
        private int _objectsAfterPrefilter = 0;
        private int _dictMatches           = 0;
        private int _numericStripMatches   = 0;
        private int _definitionMatches     = 0;

        // Icon cache: persists across scans, keyed by resource ID.
        // Cleared on scene load: sprites are tied to Valheim's ObjectDB/ZNetScene
        // which are rebuilt when loading a new world, making cached references stale.
        private Dictionary<string, Sprite> _iconCache = new Dictionary<string, Sprite>();

        // Deposit type cache: maps instance ID to confirmed def.Id for fragment-based deposits.
        // RouteFragment reads the parent material once to identify a "___MineRock5" object as
        // copper/silver/skull/etc., records it here, and all subsequent scans use the cached result.
        // Entries are removed when the object is no longer found in the scene.
        // Cleared on scene load (instance IDs are not stable across scene reloads).
        private Dictionary<int, string> _depositTypeCache = new Dictionary<int, string>();

        private List<(GameObject resource, ResourceDef def)> _deferredChestItems
            = new List<(GameObject, ResourceDef)>();

        // Pre-allocated scan collections: reused every scan to avoid per-scan GC pressure.
        // Cleared at the top of ScanAndUpdate() before each use.
        private readonly List<GameObject>    _inRangeObjects        = new List<GameObject>();
        private readonly List<GameObject>    _candidateObjects      = new List<GameObject>();
        private readonly HashSet<GameObject> _foundResources        = new HashSet<GameObject>();
        private readonly HashSet<int>        _foundDepositParentIds = new HashSet<int>();
        private readonly List<GameObject>    _staleBeehiveList      = new List<GameObject>();
        private readonly List<int>           _staleDepositIdList    = new List<int>();
        private bool _isScanning = false;

        // Subsystem processors: created in Initialize() once all caches exist
        private RS_PinFormatter         _pinFormatter;
        private RS_FragmentProcessor    _fragmentProcessor;
        private RS_SpecialCaseProcessor _specialCaseProcessor;

        public RS_ResourceScanner()
        {
            _definitions = RS_ResourceDefinitions.GetDefinitions();
        }

        /// <summary>
        /// Builds the lookup dictionary from all definitions and subscribes to
        /// scene load events for cache invalidation.
        /// Called once from BepInExPlugin.Awake() and never rebuilt during play.
        /// Each key is an exact ParentName string from the definition table.
        /// Multi-patterns generate one entry per token.
        /// MT.Child defs sharing a parent name are grouped under one key.
        /// </summary>
        public void Initialize()
        {
            // Clear runtime caches before rebuilding the lookup, so stale honey counts,
            // deposit type cache entries, and fragment lists from a previous session or
            // rebuild cycle don't persist into the new one.
            ClearRuntimeState();
            
            _lookup       = new Dictionary<string, List<ResourceDef>>(StringComparer.Ordinal);
            _prefixEntries = new List<(string Prefix, List<ResourceDef> Defs)>();

            foreach (var def in _definitions)
            {
                if (!def.IsEnabled(BepInExPlugin.ConfigManager)) continue;

                string pattern = def.ParentName;

                if (pattern.Contains("|"))
                {
                    foreach (string token in pattern.Split('|'))
                        AddToLookup(token.Trim(), def);
                }
                else
                {
                    AddToLookup(pattern, def);
                }
            }

            _knownPrefixes = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in _lookup.Keys)
                _knownPrefixes.Add(key.Length >= Constants.Scanning.LookupPrefixLength
                    ? key.Substring(0, Constants.Scanning.LookupPrefixLength) : key);
            foreach (var entry in _prefixEntries)
                _knownPrefixes.Add(entry.Prefix.Length >= Constants.Scanning.LookupPrefixLength
                    ? entry.Prefix.Substring(0, Constants.Scanning.LookupPrefixLength) : entry.Prefix);

            _pinFormatter         = new RS_PinFormatter(_iconCache);
            _fragmentProcessor    = new RS_FragmentProcessor(_pinFormatter, _timings);
            _specialCaseProcessor = new RS_SpecialCaseProcessor(_beehiveHoneyCounts, _deferredChestItems, _pinFormatter, _timings);

            // Unsubscribe before resubscribing to prevent duplicate invocations if
            // Initialize() is called more than once (e.g. after a settings rebuild).
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;

            DebugLogger.Trace($"RS_ResourceScanner initialized: {_lookup.Count} exact keys, {_prefixEntries.Count} prefix keys, {_knownPrefixes.Count} known prefixes");
        }

        /// <summary>
        /// Cleans up the scene load subscription. Called on plugin shutdown to
        /// prevent Unity from holding a reference to a destroyed object.
        /// </summary>
        public void Shutdown()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        /// <summary>
        /// Clears all runtime caches that could become stale when pins are cleared.
        /// Call whenever ClearAllResourcePins() is called so that honey counts
        /// and deposit type cache are not stale if the mod is disabled and re-enabled
        /// mid-session.
        /// </summary>
        public void ClearRuntimeState()
        {
            _beehiveHoneyCounts.Clear();
            _depositTypeCache.Clear();
            _fragmentProcessor?.ClearKnownFragments();
            _specialCaseProcessor?.ClearChestLabels();
            DebugLogger.Trace("RS_ResourceScanner: runtime caches cleared");
        }

        /// <summary>
        /// Clears all runtime caches when a new scene is loaded.
        /// Both _iconCache (Sprite references tied to the previous world's ObjectDB)
        /// and _depositTypeCache (instance IDs not stable across scene reloads) must
        /// be invalidated to prevent stale references and incorrect deposit type assignments.
        /// </summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "main") return; // Only invalidate caches when in the game world
            _iconCache.Clear();
            _depositTypeCache.Clear();
            _fragmentProcessor?.ClearKnownFragments();
            DebugLogger.Trace($"RS_ResourceScanner: caches cleared on scene load ({scene.name})");
        }

        private void AddToLookup(string key, ResourceDef def)
        {
            if (key.EndsWith("*"))
            {
                string prefix = key.Substring(0, key.Length - 1); // strip trailing wildcard '*' to get prefix key
                foreach (var entry in _prefixEntries)
                {
                    if (entry.Prefix == prefix)
                    {
                        entry.Defs.Add(def);
                        return;
                    }
                }
                _prefixEntries.Add((prefix, new List<ResourceDef> { def }));
            }
            else
            {
                if (!_lookup.TryGetValue(key, out var list))
                {
                    list = new List<ResourceDef>();
                    _lookup[key] = list;
                }
                list.Add(def);
            }
        }

        // ============================================================================
        // MAIN SCAN
        // ============================================================================

        /// <summary>
        /// Orchestrator: runs all scan steps in sequence.
        /// </summary>
        public void ScanAndUpdate()
        {
            if (Player.m_localPlayer == null) return;
            if (_isScanning) return;

            _isScanning = true;
            try
            {
                // totalTimer measures the full scan; stepTimer is restarted at each step.
                // omg this runs even when debug is off, oops! ... but apparently the overhead is trivial.
                var totalTimer = Stopwatch.StartNew();
                var stepTimer  = Stopwatch.StartNew();

                Vector3 playerPos = Player.m_localPlayer.transform.position;
                float   radius    = BepInExPlugin.ConfigManager.ScanRadius;

                var scanStart = System.DateTime.Now;
                DebugLogger.Benchmark($"=== SCAN STARTED === {scanStart:HH:mm:ss.fffffff}");

                GameObject[] allObjects = StepFindAllObjects(stepTimer);
                StepFilterByDistance(allObjects, playerPos, radius, stepTimer);
                StepPrefixFilter(stepTimer);
                int newPins     = StepMatchClassifyAndPin(stepTimer);
                StepCleanupBeehives(stepTimer);
                int removedPins = StepRemoveStalePins(stepTimer);

                totalTimer.Stop();
                var scanEnd = System.DateTime.Now;
                long actualNs = (scanEnd - scanStart).Ticks * Constants.Scanning.TicksToNs;
                DebugLogger.Benchmark($"=== SCAN COMPLETE: {newPins} added, {removedPins} removed, {BepInExPlugin.GetTrackedResources().Count} total === {scanEnd:HH:mm:ss.fffffff} (actual: {actualNs:N0} ns / {totalTimer.ElapsedMilliseconds} ms)");
            }
            finally
            {
                _isScanning = false;
            }
        }

        // ============================================================================
        // SCAN STEPS
        // ============================================================================

        /// <summary>
        /// Step 1: Retrieve all active GameObjects in the scene.
        /// </summary>
        private GameObject[] StepFindAllObjects(Stopwatch stepTimer)
        {
            stepTimer.Restart();
            GameObject[] allObjects = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
            DebugLogger.Benchmark($"Step 1 - FindObjectsByType: {allObjects.Length} objects ({stepTimer.ElapsedMilliseconds} ms)");
            return allObjects;
        }

        /// <summary>
        /// Step 2: Discard every object outside the scan radius.
        /// Populates _inRangeObjects.
        /// </summary>
        private void StepFilterByDistance(GameObject[] allObjects, Vector3 playerPos, float radius, Stopwatch stepTimer)
        {
            stepTimer.Restart();
            _inRangeObjects.Clear();
            foreach (GameObject candidate in allObjects)
            {
                if (candidate == null) continue;
                if (Vector3.Distance(playerPos, candidate.transform.position) <= radius)
                    _inRangeObjects.Add(candidate);
            }
            DebugLogger.Benchmark($"Step 2 - Distance filter: {_inRangeObjects.Count} in range ({stepTimer.ElapsedMilliseconds} ms)");
        }

        /// <summary>
        /// Step 3: Discard objects whose name prefix can never match a lookup key.
        /// Populates _candidateObjects from _inRangeObjects.
        /// Eliminating non-candidates here prevents expensive operations on a
        /// large number of scene objects.
        /// </summary>
        private void StepPrefixFilter(Stopwatch stepTimer)
        {
            stepTimer.Restart();
            _candidateObjects.Clear();
            foreach (GameObject candidate in _inRangeObjects)
            {
                string candidateName = candidate.name;
                if (candidateName.Length >= Constants.Scanning.LookupPrefixLength)
                {
                    string prefix = candidateName.Substring(0, Constants.Scanning.LookupPrefixLength);
                    if (_knownPrefixes.Contains(prefix))
                        _candidateObjects.Add(candidate);
                }
                else if (_knownPrefixes.Contains(candidateName))
                {
                    _candidateObjects.Add(candidate);
                }
            }
            DebugLogger.Benchmark($"Step 3 - Prefix filter: {_candidateObjects.Count} candidates from {_inRangeObjects.Count} in range ({stepTimer.ElapsedMilliseconds} ms)");
        }

        /// <summary>
        /// Step 4: Match each candidate, classify deposit types, and add minimap pins.
        /// Returns the number of new pins added this scan.
        /// </summary>
        private int StepMatchClassifyAndPin(Stopwatch stepTimer)
        {
            stepTimer.Restart();
            _timings.Reset();
            _objectsAfterPrefilter = _candidateObjects.Count;
            _objectsInRange        = _inRangeObjects.Count;
            _dictMatches           = 0;
            _numericStripMatches   = 0;
            _definitionMatches     = 0;
            BepInExPlugin.PinAddTicks = 0;

            _foundResources.Clear();
            _foundDepositParentIds.Clear();
            int newPins = 0;

            _deferredChestItems.Clear();

            foreach (GameObject candidate in _candidateObjects)
                ProcessObject(candidate, _foundResources, _foundDepositParentIds, ref newPins);

            // Check chest inventories for specific items after all chest pins are placed
            foreach (var (resource, def) in _deferredChestItems)
                _specialCaseProcessor.ProcessChestItem(resource, def);

            DebugLogger.Benchmark($"Step 4 - Match, classify, and pin: {newPins} new {(newPins == 1 ? "pin" : "pins")} ({stepTimer.ElapsedMilliseconds} ms)");

            if (IsBenchmark)
                LogScanTimingBreakdown(stepTimer);

            return newPins;
        }

        /// <summary>
        /// Step 5: Remove stale entries from _beehiveHoneyCounts for beehives
        /// that were not found in this scan (destroyed or out of range).
        /// </summary>
        private void StepCleanupBeehives(Stopwatch stepTimer)
        {
            stepTimer.Restart();
            _staleBeehiveList.Clear();
            foreach (var beehive in _beehiveHoneyCounts.Keys)
                if (beehive == null || !_foundResources.Contains(beehive))
                    _staleBeehiveList.Add(beehive);
            foreach (var beehive in _staleBeehiveList)
                _beehiveHoneyCounts.Remove(beehive);
            DebugLogger.Benchmark($"Step 5 - Beehive cleanup: {_staleBeehiveList.Count} removed ({stepTimer.ElapsedMilliseconds} ms)");
        }

        /// <summary>
        /// Step 6: Remove minimap pins for resources no longer in the scene or out of range,
        /// and evict stale deposit-type cache entries for deposits not found this scan.
        /// Returns the total number of pins removed.
        /// </summary>
        private int StepRemoveStalePins(Stopwatch stepTimer)
        {
            stepTimer.Restart();
            int removedPins = 0;
            foreach (GameObject tracked in BepInExPlugin.GetTrackedResources())
            {
                if (tracked == null || !tracked.activeSelf || !_foundResources.Contains(tracked))
                {
                    BepInExPlugin.RemoveResourcePin(tracked);
                    removedPins++;
                }
            }

            _staleDepositIdList.Clear();
            foreach (var id in _depositTypeCache.Keys)
                if (!_foundDepositParentIds.Contains(id))
                    _staleDepositIdList.Add(id);
            foreach (var id in _staleDepositIdList)
                _depositTypeCache.Remove(id);

            removedPins += _timings.MinedFragRemovals;
            DebugLogger.Benchmark($"Step 6 - Cleanup of picked/farmed/mined/out of range pins: {removedPins} removed ({stepTimer.ElapsedMilliseconds} ms)");
            return removedPins;
        }

        /// <summary>
        /// Logs the per-step timing breakdown for Step 4.
        /// Only called when IsBenchmark is enabled.
        /// Groups micro-steps into meaningful categories.
        /// </summary>
        private void LogScanTimingBreakdown(Stopwatch stepTimer)
        {
            double ticksToMs = Constants.Scanning.MsPerSecond / Stopwatch.Frequency;

            long totalLookup     = _timings.DictLookup  + _timings.NumericStrip + _timings.PrefixScan;
            long totalHierarchy  = _timings.ChildLookup + _timings.FragmentPin + _timings.DeepFragment;
            long totalValidation = _timings.MPicked;
            long totalPinning    = _timings.TrackedCheck + _timings.IconLookup
                                 + _timings.LabelGet     + _timings.PinType    + _timings.PinAdd;
            long totalSpecial    = _timings.Beehive      + _timings.Chest;
            long totalAccounted  = totalLookup + totalHierarchy + totalValidation + totalPinning + totalSpecial;

            DebugLogger.Benchmark("  Step 4 breakdown:");
            DebugLogger.Benchmark($"    Objects in range:     {_objectsInRange}");
            DebugLogger.Benchmark($"    After pre-filter:     {_objectsAfterPrefilter}");
            DebugLogger.Benchmark($"    Dict matches:         {_dictMatches}");
            DebugLogger.Benchmark($"    NumericStrip matches: {_numericStripMatches}");
            DebugLogger.Benchmark($"    Definition matches:   {_definitionMatches}");
            DebugLogger.Benchmark($"    Lookup:               {totalLookup     * ticksToMs:F2} ms  (dict {_timings.DictLookup   * ticksToMs:F2} + strip {_timings.NumericStrip * ticksToMs:F2} + prefix {_timings.PrefixScan * ticksToMs:F2})");
            DebugLogger.Benchmark($"    Hierarchy & frags:    {totalHierarchy  * ticksToMs:F2} ms  (child {_timings.ChildLookup * ticksToMs:F2} + frags {_timings.FragmentPin  * ticksToMs:F2} + deep {_timings.DeepFragment * ticksToMs:F2})");
            DebugLogger.Benchmark($"    Validation:           {totalValidation * ticksToMs:F2} ms  (mpicked {_timings.MPicked   * ticksToMs:F2})");
            DebugLogger.Benchmark($"    Pinning:              {totalPinning    * ticksToMs:F2} ms  (icon {_timings.IconLookup   * ticksToMs:F2} + label {_timings.LabelGet     * ticksToMs:F2} + add {_timings.PinAdd * ticksToMs:F2})");
            DebugLogger.Benchmark($"    Special cases:        {totalSpecial    * ticksToMs:F2} ms  (beehive {_timings.Beehive   * ticksToMs:F2} + chest {_timings.Chest        * ticksToMs:F2})");
            DebugLogger.Benchmark($"      Minimap.AddPin:     {BepInExPlugin.PinAddTicks * ticksToMs:F2} ms");
            DebugLogger.Benchmark($"    Total accounted:      {totalAccounted  * ticksToMs:F2} ms");
            DebugLogger.Benchmark($"    Unaccounted:          {stepTimer.ElapsedMilliseconds - (totalAccounted * ticksToMs):F2} ms (likely Valheim minimap overhead: more pins = bigger delay)");
        }
    }
}
