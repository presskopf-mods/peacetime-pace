using System;
using RimWorld;
using Verse;

namespace OOCSpeedBoost
{
    // Walking and related waits share the same live checks so a wait is only shortened
    // while the pawn can walk faster.
    public static class BoostGate
    {
        // At or below this multiplier nothing is boosted.
        internal const float MinMultiplier = 1f;

        // Set once at startup; null when the settings could not be found, which keeps every gate
        // closed. Old saves still receive the slowdown migration.
        internal static SpeedModSettings Settings { get; set; }

        // An infinite multiplier would reduce cell costs to zero.
        public static float Multiplier
        {
            get
            {
                float value = Settings?.walkMultiplier ?? 1f;
                return float.IsFinite(value) ? value : 1f;
            }
        }

        // A broken slowdown getter must pause the boost without discarding the threat reads.
        internal static bool ForcedSlowdown
        {
            get
            {
                try { return Find.TickManager?.slower?.ForcedNormalSpeed != false; }
                catch (Exception ex)
                {
                    PaceLog.HookError("forced slowdown", ex);
                    return true;
                }
            }
        }

        // A shortened wait: ceiling(ticks / multiplier), at least 1. Unchanged when the multiplier
        // does not boost or the wait is already a single tick.
        public static int Scale(int ticks)
        {
            float m = Multiplier;
            if (!(m > MinMultiplier) || ticks <= 1) return ticks;
            double scaled = Math.Ceiling(ticks / (double)m);
            return scaled < 1d ? 1 : (int)scaled;
        }

        // Waits use the same permission as movement at the moment the wait starts.
        public static bool AppliesTransition(Pawn pawn)
            => Settings?.shortenWaits == true && AppliesMovement(pawn);

        internal static bool AppliesMovement(Pawn pawn)
        {
            EvaluationRecord record = BoostDriver.Last;
            if (record == null) return false;
            try
            {
                Map map = pawn?.Map;
                if (map == null || !record.Allows(map) || !Eligible(pawn)) return false;
            }
            catch (Exception ex)
            {
                BoostDriver.ListingFailure("a pawn's map or eligibility", ex);
                return false;
            }
            return !ForcedSlowdown;
        }

        // Relevance and movement must agree, including for visitors and animals on a rope.
        internal static bool Eligible(Pawn pawn)
        {
            Faction faction = pawn.Faction;
            if (faction == null) return false;
            if (!faction.IsPlayer) return Settings.includeFriendlyVisitors && IsFriendly(pawn, faction);
            return !pawn.RaceProps.Roamer || LedOrAwayFromPens(pawn);
        }

        // Neither the faction nor the pawn itself is hostile to the player. A pawn can turn hostile on
        // its own, for example by going berserk, while its faction stays neutral.
        private static bool IsFriendly(Pawn pawn, Faction faction)
        {
            Faction player = Faction.OfPlayer;
            return !faction.HostileTo(player) && !pawn.HostileTo(player);
        }

        // A led animal must keep up with its handler. Check the rope first because the pen
        // query can allocate on maps away from home.
        private static bool LedOrAwayFromPens(Pawn pawn)
            => pawn.roping?.IsRopedByPawn == true || !AnimalPenUtility.NeedsToBeManagedByRope(pawn);
    }
}
