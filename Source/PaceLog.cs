using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Verse;

namespace OOCSpeedBoost
{
    // What the hooks write to the game's log. Other mods can patch that log, so a call into it can fail.
    // Such a failure ends here and the line is lost: no hook may fail over a line of text.
    internal static class PaceLog
    {
        public const string Prefix = "[Peacetime Pace]";

        private static readonly ConditionalWeakTable<Game, HashSet<string>> warnedHooks = new();
        private static readonly HashSet<string> outsideGame = new();

        // Loading and play can report the same failure on different threads. Warn once per
        // place in each game, without keeping past games alive.
        public static void HookError(string hook, Exception ex)
        {
            try
            {
                var warned = Current.Game is Game game ? warnedHooks.GetOrCreateValue(game) : outsideGame;
                lock (warned)
                {
                    if (!warned.Add(hook)) return;
                }
                Warning($"{hook} error: {Describe(ex)}");
            }
            catch (Exception)
            {
                // the line is lost
            }
        }

        public static void Error(string line)
        {
            try
            {
                Log.Error($"{Prefix} {line}");
            }
            catch (Exception)
            {
                // the line is lost
            }
        }

        public static void Warning(string line)
        {
            try
            {
                Log.Warning($"{Prefix} {line}");
            }
            catch (Exception)
            {
                // the line is lost
            }
        }

        public static void Detail(string line)
        {
            try
            {
                Log.Message($"{Prefix} {line}");
            }
            catch (Exception)
            {
                // the line is lost
            }
        }

        // An exception as text. Never throws: an exception of another mod can fail even at this, and
        // then its type name has to do.
        public static string Describe(Exception ex)
        {
            if (ex == null) return "unknown error";
            string text = null;
            try
            {
                text = ex.ToString();
            }
            catch (Exception)
            {
                // the type name below
            }
            return string.IsNullOrEmpty(text) ? ex.GetType().Name : text;
        }
    }
}
