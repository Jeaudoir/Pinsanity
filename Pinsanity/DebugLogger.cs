// ============================================================================
// DebugLogger.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Centralized debug logging with automatic debug mode checking.
//
//   Log calls land here almost 200 times across the codebase. Every one gets
//   checked against the current debug state, and either fires or doesn't.
//   You won't have to write 'if (ConfigManager.IsDebug)' at the call site
//   anymore: 'DebugLogger' does it for you.
//
// USAGE:
//   DebugLogger.DebugMessage("msg");
//   Speaks up only when IsDebug = true. Stays quiet otherwise.
//
//   DebugLogger.Trace("msg");
//   Only when IsDebug and IsTrace are true. Asking once isn't enough,
//   you really have to mean it. Firehose that tells you everything.
//
//   DebugLogger.Benchmark("msg");
//   Only when IsBenchmark = true. Indifferent to IsDebug and IsTrace:
//   only cares about time. Has a nanosecond precision complex.
//
//   DebugLogger.Info("Always shows");
//   Always fires. Has never caused a problem. Never will.
//
//   DebugLogger.Warning("Look out...");
//   Always fires. Not panicking, just mentioning something.
//
//   DebugLogger.Error("Oh no!", ex);
//   Always fires. Comes bearing gifts: if an exception is provided,
//   the full stack trace is attached.
//
// ============================================================================

using UnityEngine;

namespace Pinsanity
{
    public static class DebugLogger
    {
        // Derives the log prefix from the namespace at runtime so a namespace
        // rename automatically propagates without updating a hardcoded string.
        private static string Prefix => $"{typeof(BepInExPlugin).Namespace} ";

        /// <summary>
        /// Logs a message only when IsDebug = true in config.
        /// Use for state changes, user actions, and meaningful one-time diagnostics.
        /// </summary>
        public static void DebugMessage(string message)
        {
            if (BepInExPlugin.ConfigManager != null && BepInExPlugin.ConfigManager.IsDebug)
                Debug.Log(Prefix + message);
        }

        /// <summary>
        /// Logs a message only when both IsDebug and IsTrace are true.
        /// Use for per-object scan steps, fragment pinning, and icon lookups.
        /// </summary>
        public static void Trace(string message)
        {
            if (BepInExPlugin.ConfigManager != null
                && BepInExPlugin.ConfigManager.IsDebug
                && BepInExPlugin.ConfigManager.IsTrace)
                Debug.Log(Prefix + message);
        }

        /// <summary>
        /// Logs a message only when IsBenchmark = true in config.
        /// Use for per-scan timing tables. Independent of IsDebug and IsTrace.
        /// </summary>
        public static void Benchmark(string message)
        {
            if (BepInExPlugin.ConfigManager != null && BepInExPlugin.ConfigManager.IsBenchmark)
                Debug.Log(Prefix + message);
        }

        /// <summary>
        /// Logs informational messages regardless of debug mode.
        /// Use for important lifecycle events: config load, init, migration.
        /// </summary>
        public static void Info(string message)
        {
            Debug.Log(Prefix + message);
        }

        /// <summary>
        /// Logs a warning message regardless of debug mode.
        /// Use for non-critical issues that should be brought to the user's attention.
        /// </summary>
        public static void Warning(string message)
        {
            Debug.LogWarning(Prefix + message);
        }

        /// <summary>
        /// Logs an error message regardless of debug mode.
        /// Includes full stack trace when an exception is provided.
        /// </summary>
        public static void Error(string message, System.Exception ex = null)
        {
            if (ex != null)
                Debug.LogError($"{Prefix}{message}: {ex.Message}\n{ex.StackTrace}");
            else
                Debug.LogError(Prefix + message);
        }
    }
}