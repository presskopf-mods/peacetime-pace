using System;
using HarmonyLib;
using Verse;

namespace OOCSpeedBoost
{
    // The boost itself. The cost of entering the next cell is divided by the multiplier while the
    // movement gate passes. Low priority, so other movement mods adjust the cost first.
    //
    // No lower bound on purpose: the game already keeps the remaining cost of a new cell at one tick
    // or more. A floor of one tick here would make the remaining cost equal the total on every new
    // cell, which the game reads as a step not yet begun, so it would reset the pawn and drop its path.
    internal static class MoveCostHook
    {
        [HarmonyPriority(Priority.Low)]
        static void Postfix(Pawn ___pawn, ref float __result)
        {
            try
            {
                if (!BoostGate.AppliesMovement(___pawn)) return;
                float multiplier = BoostGate.Multiplier;
                if (multiplier > BoostGate.MinMultiplier) __result /= multiplier;
            }
            catch (Exception ex)
            {
                PaceLog.HookError("movement", ex);
            }
        }
    }

    // Key binding, on every GUI event, also while paused.
    internal static class GuiRootHook
    {
        static void Postfix()
        {
            try
            {
                if (PatchHealth.IsHealthy("hotkey") && Current.Game != null && Current.ProgramState == ProgramState.Playing
                    && Find.TickManager != null && Find.CurrentMap != null
                    && PaceKeyBindingDefOf.MUR_ToggleBoost?.KeyDownEvent == true)
                    ToggleButton.Press();
            }
            catch (Exception ex)
            {
                PaceLog.HookError("hotkey", ex);
            }
        }
    }

    // The on/off button in the play settings row; not drawn on the world view.
    internal static class PlaySettingsButtonHook
    {
        static void Postfix(WidgetRow row, bool worldView)
        {
            try
            {
                if (PatchHealth.IsHealthy("toggle") && !worldView && row != null && BoostGate.Settings?.showButton == true)
                    ToggleButton.Draw(row);
            }
            catch (Exception ex)
            {
                PaceLog.HookError("toggle", ex);
            }
        }
    }

    // A direct settings edit between ticks must take effect before the first pawn walks.
    internal static class BeforeTickHook
    {
        [HarmonyPriority(Priority.Last)]
        static void Prefix()
        {
            try
            {
                if (PatchHealth.RequiredHealthy) BoostDriver.CheckSettings();
            }
            catch (Exception ex)
            {
                PaceLog.HookError("driver", ex);
            }
        }
    }
}
