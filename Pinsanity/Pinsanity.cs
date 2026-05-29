// ============================================================================
// Pinsanity.cs
// ============================================================================
//
// BEWARE, TRAVELER.
//
// You have stumbled upon the source code of Pinsanity. Turn back now.
//
// Here, the internals of Valheim are laid bare: objects shipped with
// "Test" still in their names, inconsistent hierarchies, and massive
// objects that look exactly the same until you inspect them to the
// nth degree.
//
// If you choose to stay, you will not be able to unsee this.
//
// Yes, this was vibe-coded. It was then audited, profiled, refactored,
// stress-tested, and obsessed over to a degree that was not healthy.
// The comments are detailed and the architecture holds up... at least,
// against everything we could throw at it.
//
// Come, find what we missed.
//
// ============================================================================
//
// Main plugin entry point. Initializes all subsystems, runs a periodic scan to
// find nearby resources, manages the minimap pins that represent them, and
// applies Harmony patches to keep the GUI window well-behaved.
//
// RESPONSIBILITIES:
//   - BepInEx plugin initialization
//   - Create and manage ConfigManager, RS_ResourceScanner, and GUI subsystems
//   - Run periodic scan updates via Update() loop
//   - Provide pin management API (Add, Remove, Update, Clear)
//   - Forward OnGUI calls to GuiManager
//   - Harmony patches for input suppression while the GUI window is open
//   - Harmony patches for camera suppression (Game.Pause() freezes timeScale
//     but not unscaled camera updates -- LateUpdate suppression handles this)
//
// ============================================================================
//
// MOD ARCHITECTURE AND RESOURCE PIPELINE ORDER
// The Core Pipeline (data → scan → pin)
//     1. Pinsanity.cs: entry point, scan loop, pin API
//     2. RS_ResourceDefinitionTable.cs: the resource list; where everything starts
//     3. RS_ResourceDefinitions.cs: data structures those definitions use
//     4. RS_ResourceScanner.cs: orchestrates the scan pipeline
//     5. RS_ScanMatcher.cs: does the actual object matching
//     6. RS_FragmentProcessor.cs: handles ore/deposit fragments specifically
//     7. RS_SpecialCaseProcessor.cs: chests and beehives
//     8. RS_IconManager.cs: resolves icons for matched resources
//     9. RS_PinFormatter.cs: assembles the final pin presentation
//
// The GUI (settings window: triggers a scanner rebuild on close; reads/writes from/to config)
//     10. GUI_GuiManager.cs: shared state and entry point
//     11. GUI_WindowLifecycle.cs: open/close/toggle logic
//     12. GUI_DrawWindow.cs: the actual IMGUI rendering
//     13. GUI_StyleBuilder.cs: style construction
//     14. GUI_StyleManager.cs: skin construction
//     15. GUI_Layout.cs: all visual constants
//     16. GUI_TextureUtils.cs: texture generation
//
// Support Files
//     17. ConfigManager.cs: config load/save; owns the on/off state and label of every resource
//     18. Constants.cs: for slaying those magic strings and numbers
//     19. DebugLogger.cs: logging
//     20. AssemblyInfo.cs: metadata
//
// ============================================================================
//
// PIN MANAGEMENT: two collections, always kept in sync.
//
// Some things a contributor might break in two minutes without knowing...
//   Pins are stored in two collections that are kept in sync:
//   - resourcePins:     Dictionary<GameObject, PinData> for quick lookup
//   - trackedResources: List<GameObject> for iteration during cleanup
//
//   When adding a pin, add to both. When removing, remove from both.
//   Use UpdateResourcePin() to modify an existing pin without recreating it.
//
// ============================================================================

using System.Collections.Generic;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace Pinsanity
{
    [BepInPlugin(Constants.Plugin.Guid, Constants.Plugin.Name, Constants.Plugin.Version)]
    public class BepInExPlugin : BaseUnityPlugin
    {
        // Set the scan timer to maximum right away, to ensure the first scan fires
        // immediately on the first eligible frame (when the character is fully loaded
        // and the game is unpaused).
        private static float _scanTimer = Constants.Scanning.ScanTimerInitialValue;

        // Pin storage: both collections must be kept in sync (see PIN MANAGEMENT above)
        private static Dictionary<GameObject, Minimap.PinData> resourcePins
            = new Dictionary<GameObject, Minimap.PinData>();
        private static List<GameObject> trackedResources
            = new List<GameObject>();

        // ============================================================================
        // SUBSYSTEMS
        // ============================================================================

        public static ConfigManager      ConfigManager  { get; private set; }
        public static RS_ResourceScanner Scanner        { get; private set; }
        public static GUI_GuiManager     GuiManager     { get; private set; }
        public static GUI_StyleManager   StyleManager   { get; private set; }
        private static Sprite defaultPinSprite = null;

        // Timing accumulator for measuring how long Minimap.AddPin() takes per scan,
        // in Stopwatch ticks. Resets each scan; read by LogScanTimingBreakdown().
        public static long PinAddTicks = 0;
        
        // ============================================================================
        // INITIALIZATION
        // ============================================================================

        private void Awake()
        {
            ConfigManager  = new ConfigManager();
            Scanner        = new RS_ResourceScanner();
            GuiManager     = new GUI_GuiManager();
            StyleManager   = new GUI_StyleManager();

            ConfigManager.LoadConfig();
            Scanner.Initialize();

            GuiManager.Initialize();
            StyleManager.Initialize();
            GuiManager.GenerateToggleTextures();

            var harmony = new Harmony(Constants.Plugin.Guid);
            harmony.PatchAll(typeof(BepInExPlugin).Assembly);
            DebugLogger.Trace($"Harmony patches applied: {harmony.GetPatchedMethods().Count()} methods patched");

            DebugLogger.Info($"Pinsanity loaded! Press {ConfigManager.General.HotkeyString} in-game to open the settings window.");
        }

        // ============================================================================
        // SCAN LOOP
        // ============================================================================

        /// <summary>
        /// Automatically called every frame by Unity. Here we do only minimal work:
        /// check if enough time has passed to trigger the next resource scan (based on
        /// the configured scan interval), and check for hotkey input.
        /// The scan is skipped when Time.timeScale == 0, to suppress scanning while
        /// the GUI window is open, since Game.Pause() sets timeScale to 0. 
        /// </summary>
        private void Update()
        {
            // GuiManager handles the configured hotkey regardless of mod enabled state,
            // so the window can always be opened even if the mod is toggled off.
            GuiManager.Update();

            if (!ConfigManager.ModEnabled || Player.m_localPlayer == null) return;
            if (Time.timeScale == 0f || GuiManager.IsWindowOpen) return;

            float intervalSeconds = ConfigManager.ScanInterval / Constants.Scanning.MsPerSecond;

            // unscaledDeltaTime keeps the scan interval consistent at any game speed,
            // preventing it from firing too frequently (which Time.deltaTime would do).
            _scanTimer += Time.unscaledDeltaTime;
            
            if (_scanTimer >= intervalSeconds)
            {
                if (ConfigManager.IsDebug)
                    DebugLogger.Benchmark($"=== STARTING SCAN (interval: {ConfigManager.ScanInterval}ms) ===");
                Scanner.ScanAndUpdate();
                _scanTimer = 0f;
            }
        }

        // ============================================================================
        // ONGUI: runs every frame, only does work when GUI window is open
        // ============================================================================

        private void OnGUI()
        {
            GuiManager.OnGUI();
        }

        // ============================================================================
        // PIN MANAGEMENT API
        // ============================================================================

        /// <summary>
        /// Adds a pin to the minimap for a resource.
        /// Uses the resource's transform position for pin placement.
        /// </summary>
        public static void AddResourcePin(GameObject resource, string label,
            Sprite icon, Minimap.PinType pinType = Minimap.PinType.Icon3)
        {
            AddResourcePin(resource, resource.transform.position, label, icon, pinType);
        }

        /// <summary>
        /// Adds a pin to the minimap at an explicit position.
        /// Used for ore fragments, where the MeshRenderer bounds center
        /// is a more accurate pin position than the transform origin.
        /// </summary>
        public static void AddResourcePin(GameObject resource, Vector3 position,
            string label, Sprite icon, Minimap.PinType pinType = Minimap.PinType.Icon3)
        {
            if (resourcePins.ContainsKey(resource)) return;
            if (Minimap.instance == null) return;

            var sw = System.Diagnostics.Stopwatch.StartNew();
            Minimap.PinData pin = Minimap.instance.AddPin(
                position, pinType, label, false, false);
            sw.Stop();
            PinAddTicks += sw.ElapsedTicks;

            // Capture Valheim's default pin sprite once, from the first pin we create.
            // Grabbed immediately after AddPin() before any icon replacement, so it's
            // always the vanilla dot regardless of which resource triggered it.
            // Used to restore pins to default when no custom icon is needed.
            // Guard against null: if the first pin has no icon, retry on subsequent pins.
            if (defaultPinSprite == null && pin.m_icon != null) defaultPinSprite = pin.m_icon;

            if (icon != null)
            {
                // Note: icon application pattern also appears in UpdateResourcePin; see that method if changing this.
                pin.m_icon      = icon;
                pin.m_worldSize = Constants.Pins.WorldSizeFixed;
            }

            pin.m_name = label;

            resourcePins[resource] = pin;
            trackedResources.Add(resource);
        }

        /// <summary>
        /// Removes a pin from the minimap and cleans up both tracking collections
        /// (resourcePins and trackedResources)
        /// </summary>
        public static void RemoveResourcePin(GameObject resource)
        {
            if (resourcePins.ContainsKey(resource))
            {
                if (Minimap.instance != null && resourcePins[resource] != null)
                    Minimap.instance.RemovePin(resourcePins[resource]);
                resourcePins.Remove(resource);
            }
            trackedResources.Remove(resource);
        }

        /// <summary>
        /// Updates the label and icon of an existing pin without recreating it.
        /// Used for dynamic pins: when chests get looted (and refilled),
        /// detecting onion seeds in mountain chests, and counting honey inside
        /// player-built beehives.
        /// Pass null for icon to reset to the pin type's default icon.
        /// </summary>
        public static void UpdateResourcePin(GameObject resource, string newLabel, Sprite newIcon)
        {
            if (!resourcePins.TryGetValue(resource, out Minimap.PinData pin)) return;
            if (pin == null) return;

            if (pin.m_name != newLabel)
                pin.m_name = newLabel;

            // Note: icon application pattern also appears in AddResourcePin; see that method if changing this.
            if (newIcon != null)
            {
                pin.m_icon      = newIcon;
                pin.m_worldSize = Constants.Pins.WorldSizeFixed;
            }
            else
            {
                // Reset to default dot sprite when no custom icon is needed
                if (defaultPinSprite != null)
                    pin.m_icon = defaultPinSprite;
                else
                    DebugLogger.Warning($"UpdateResourcePin: defaultPinSprite is null, cannot reset icon for {resource.name}");
                pin.m_worldSize = Constants.Pins.WorldSizeFixed;
            }

            DebugLogger.Trace($"Updated pin for {resource.name}: label='{newLabel}', hasCustomIcon={newIcon != null}");
        }

        /// <summary>
        /// Returns a snapshot copy of all currently tracked resource objects.
        /// IMPORTANT: must return a copy, not the original list. The scanner
        /// iterates this list in Step 6 while calling RemoveResourcePin(), which
        /// modifies the original trackedResources list. Iterating the original
        /// directly would throw an InvalidOperationException. Do not "optimize"
        /// this to return trackedResources directly.
        /// </summary>
        public static List<GameObject> GetTrackedResources()
        {
            return new List<GameObject>(trackedResources);
        }

        /// <summary>
        /// Returns true if the object is already pinned on the map.
        /// Use this instead of GetTrackedResources().Contains() to avoid allocating a list copy.
        /// </summary>
        public static bool IsTracked(GameObject resource)
        {
            return resourcePins.ContainsKey(resource);
        }

        /// <summary>
        /// Returns the current label of an existing pin, or null if not tracked.
        /// Used when the icon needs to change but the label should stay as-is.
        /// Example: a chest losing its item-specific icon when found empty.
        /// </summary>
        public static string GetPinLabel(GameObject resource)
        {
            if (resourcePins.TryGetValue(resource, out Minimap.PinData pin))
                return pin.m_name;
            return null;
        }

        /// <summary>
        /// Removes all pins and clears all runtime caches.
        /// Called when disabling the mod or forcing a full refresh.
        /// </summary>
        public static void ClearAllResourcePins()
        {
            foreach (var kvp in resourcePins)
            {
                if (Minimap.instance != null && kvp.Value != null)
                    Minimap.instance.RemovePin(kvp.Value);
            }
            resourcePins.Clear();
            trackedResources.Clear();
            Scanner?.ClearRuntimeState();
        }
        
        /// <summary>
        /// Resets the scan timer so the next scan fires immediately.
        /// Called when the GUI window closes so players see pins update
        /// without waiting for a full scan interval to go by.
        /// </summary>
        public static void ResetScanTimer()
        {
            // Pre-seed to ScanTimerInitialValue so the next eligible Update() frame fires immediately.
            _scanTimer = Constants.Scanning.ScanTimerInitialValue;
        }

        // ============================================================================
        // LIFECYCLE
        // ============================================================================

        /// <summary>
        /// Called by Unity when the plugin is unloaded (game shutdown or BepInEx reload).
        /// Removes all resource pins from the minimap and cleans up GUI resources.
        /// </summary>
        private void OnDestroy()
        {
            Scanner?.Shutdown();
            ClearAllResourcePins();
            GuiManager?.Cleanup();
            StyleManager?.Cleanup();
        }

        // ============================================================================
        // PATCH STATE RESET
        // ============================================================================

        /// <summary>
        /// Called by GuiManager when the window opens.
        /// Resets all patch suppression flags so each open/close cycle logs once.
        /// </summary>
        public static void ResetPatchSuppressionFlags()
        {
            GameCamera_LateUpdate_Patch._loggedSuppression         = false;
            GameCamera_UpdateMouseCapture_Patch._loggedSuppression = false;
            ZInput_GetButtonDown_Patch._loggedSuppression          = false;
            ZInput_GetKeyDown_Patch._loggedSuppression             = false;
        }
        
        // ============================================================================
        // HARMONY PATCH HELPERS
        // ============================================================================
        
        // Returns true when the minimap should ignore all interaction (window is open).
        // IsMinimapClickBlocked() extends this to include the post-close suppression window.
        private static bool IsMinimapBlocked()
            => GuiManager != null && GuiManager.IsWindowOpen;

        // True when map clicks should be suppressed: window is open, or recently closed
        // (prevents the close-button click from placing an accidental map pin).
        private static bool IsMinimapClickBlocked()
            => GuiManager != null && (GuiManager.IsWindowOpen || GuiManager.IsPostCloseSuppressing);
        
        /// <summary>
        /// Used by Harmony patches that suppress input while the GUI window is open.
        /// Logs a suppression message once, then sets the flag to prevent repeat logging.
        /// </summary>
        private static void LogSuppressionOnce(ref bool logged, string message)
        {
            if (!logged)
            {
                DebugLogger.Trace(message);
                logged = true;
            }
        }

        // ============================================================================
        // HARMONY PATCHES
        // ============================================================================

        /// <summary>
        /// Blocks GameCamera.LateUpdate() while the GUI window is open.
        ///
        /// Game.Pause() freezes Time.timeScale, but GameCamera.LateUpdate() calls
        /// UpdateCamera(Time.unscaledDeltaTime) -- unscaled time ignores timeScale entirely,
        /// so the camera keeps rotating from mouse input even when the game is "paused".
        /// Skipping LateUpdate freezes the camera completely while the window is open.
        /// </summary>
        [HarmonyPatch(typeof(GameCamera), "LateUpdate")]
        private static class GameCamera_LateUpdate_Patch
        {
            internal static bool _loggedSuppression = false;

            private static bool Prefix()
            {
                if (GuiManager.IsWindowOpen)
                {
                    LogSuppressionOnce(ref _loggedSuppression, "GameCamera.LateUpdate suppressed (will not log again until window reopens)");
                    return false;
                }
                _loggedSuppression = false;
                return true;
            }
        }

        /// <summary>
        /// Blocks GameCamera.UpdateMouseCapture() while the GUI window is open.
        ///
        /// Without this, Valheim reclaims the cursor every frame, hiding it
        /// and making the GUI window unclickable. We skip the method entirely
        /// while the window is open, then let it run normally when it closes.
        /// </summary>
        [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.UpdateMouseCapture))]
        private static class GameCamera_UpdateMouseCapture_Patch
        {
            internal static bool _loggedSuppression = false;

            private static bool Prefix()
            {
                if (GuiManager.IsWindowOpen)
                {
                    LogSuppressionOnce(ref _loggedSuppression, "GameCamera.UpdateMouseCapture suppressed (will not log again until window reopens)");
                    return false;
                }
                _loggedSuppression = false;
                return true;
            }
        }

        /// <summary>
        /// Blocks ZInput.GetButtonDown(string) while the settings window is open.
        ///
        /// Without this patch, named gameplay actions (chat, map, console, inventory,
        /// placing map pins, etc.) would still fire while the window is open.
        /// One patch covers all of them since Valheim routes every named action
        /// through this single method.
        ///
        /// Our own GUI input goes through Unity IMGUI (Event.current / GUI.Window),
        /// which bypasses ZInput entirely, so our checkboxes and buttons are unaffected.
        /// Our hotkey goes through Input.GetKeyDown in our own Update(), also unaffected.
        /// </summary>
        [HarmonyPatch(typeof(ZInput), nameof(ZInput.GetButtonDown), new[] { typeof(string) })]
        private static class ZInput_GetButtonDown_Patch
        {
            internal static bool _loggedSuppression = false;

            private static bool Prefix(ref bool __result)
            {
                if (GuiManager.IsWindowOpen)
                {
                    LogSuppressionOnce(ref _loggedSuppression, "ZInput.GetButtonDown suppressed");
                    __result = false;
                    return false;
                }
                if (GuiManager.IsPostCloseEscSuppressing)
                {
                    __result = false;
                    return false;
                }
                _loggedSuppression = false;
                return true;
            }
        }

        /// <summary>
        /// Blocks ZInput.GetKeyDown(KeyCode) while the GUI window is open.
        ///
        /// Without this patch, raw key presses would still reach Valheim while
        /// the window is open. Paired with GetButtonDown above, these two patches
        /// cover all Valheim input paths.
        ///
        /// The explicit type array is required because ZInput has multiple GetKeyDown
        /// overloads. The bool parameter is Valheim's 'inputDown' flag which controls
        /// whether the method checks key-down or key-up state.
        /// </summary>
        [HarmonyPatch(typeof(ZInput), nameof(ZInput.GetKeyDown), new[] { typeof(KeyCode), typeof(bool) })]
        private static class ZInput_GetKeyDown_Patch
        {
            internal static bool _loggedSuppression = false;

            private static bool Prefix(ref bool __result)
            {
                if (GuiManager.IsWindowOpen)
                {
                    LogSuppressionOnce(ref _loggedSuppression, "ZInput.GetKeyDown suppressed");
                    __result = false;
                    return false;
                }
                if (GuiManager.IsPostCloseEscSuppressing)
                {
                    __result = false;
                    return false;
                }
                _loggedSuppression = false;
                return true;
            }
        }
        
        /// <summary>
        /// Blocks Minimap.Update() while the GUI window is open.
        /// Prevents the player from adding, removing, or editing map pins
        /// on the minimap while the GUI window is on screen.
        /// </summary>
        // NOTE: this suppresses all of Minimap.Update() while the GUI window is open.
        // If minimap behaviour seems broken after a game update, this patch is the first place to look.
        [HarmonyPatch(typeof(Minimap), "Update")]
        private static class Minimap_Update_Patch
        {
            private static bool Prefix() => !IsMinimapBlocked();
        }
        
        /// <summary>
        /// Blocks Minimap.OnMapLeftClick() while the GUI window is open.
        /// Prevents the player from adding, checking, or toggling map pins
        /// on the minimap while the GUI window is on screen.
        /// </summary>
        [HarmonyPatch(typeof(Minimap), nameof(Minimap.OnMapLeftClick))]
        private static class Minimap_OnMapLeftClick_Patch
        {
            private static bool Prefix() => !IsMinimapClickBlocked();
        }
        
        /// <summary>
        /// Blocks Minimap.OnMapRightClick() while the GUI window is open.
        /// Prevents the player from removing or interacting with map pins
        /// on the minimap while the GUI window is on screen.
        /// </summary>
        [HarmonyPatch(typeof(Minimap), nameof(Minimap.OnMapRightClick))]
        private static class Minimap_OnMapRightClick_Patch
        {
            private static bool Prefix() => !IsMinimapBlocked();
        }
        
        /// <summary>
        /// Blocks Minimap.OnMapDblClick() while the GUI window is open.
        /// Prevents the player from placing new pins on the minimap
        /// while the GUI window is on screen.
        /// </summary>
        [HarmonyPatch(typeof(Minimap), nameof(Minimap.OnMapDblClick))]
        private static class Minimap_OnMapDblClick_Patch
        {
            private static bool Prefix() => !IsMinimapClickBlocked();
        }
        
        /// <summary>
        /// Blocks Minimap.SelectIcon() while the GUI window is open.
        /// Prevents the player from interacting with the "icon types" bar
        /// on the minimap while the GUI window is on screen.
        /// </summary>
        [HarmonyPatch(typeof(Minimap), "SelectIcon")]
        private static class Minimap_SelectIcon_Patch
        {
            private static bool Prefix() => !IsMinimapBlocked();
        }

        /// <summary>
        /// Blocks Minimap.ToggleIconFilter() while the GUI window is open.
        /// Prevents the player from toggling pin type visibility filters
        /// through the minimap while the GUI window is on screen.
        /// </summary>
        [HarmonyPatch(typeof(Minimap), "ToggleIconFilter")]
        private static class Minimap_ToggleIconFilter_Patch
        {
            private static bool Prefix() => !IsMinimapBlocked();
        }
    }
}
