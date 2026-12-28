using System;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace OOCSpeedBoost
{
    [StaticConstructorOnStartup]
    public static class PeacetimePaceStartup
    {
        public const string HarmonyId = "senorpresskopf.peacetimepace";

        // The icon must be loaded on the main thread. The button supplies a fallback.
        internal static readonly Texture2D ToggleIcon;

        static PeacetimePaceStartup()
        {
            try
            {
                BoostGate.Settings = LoadedModManager.GetMod<SpeedModMod>()?.Settings;
                if (BoostGate.Settings == null) PaceLog.Error("Mod settings missing. The boost stays off.");
            }
            catch (Exception ex)
            {
                PaceLog.Error($"Could not load settings. {PaceLog.Describe(ex)}");
            }

            try
            {
                ToggleIcon = ContentFinder<Texture2D>.Get("PeacetimePace/Toggle", false);
            }
            catch (Exception ex)
            {
                PaceLog.Error($"Could not load the toggle icon. {PaceLog.Describe(ex)}");
            }

            Harmony harmony = null;
            try
            {
                harmony = new Harmony(HarmonyId);
            }
            catch (Exception ex)
            {
                PaceLog.Error($"Could not create the Harmony instance. {PaceLog.Describe(ex)}");
            }

            try
            {
                PatchHealth.Install(harmony);
            }
            catch (Exception ex)
            {
                PaceLog.Warning($"Patch startup failed. {PaceLog.Describe(ex)}");
            }
        }
    }
}
