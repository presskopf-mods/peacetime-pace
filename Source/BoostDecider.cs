using System.Collections.Generic;

namespace OOCSpeedBoost
{
    // Saves use these names. Keep the order and both legacy values.
    public enum BoostDisableSource { None, ForcedSpeed, CombatDetected, UserManual, CombatStarted }

    public enum MapThreat { Safe, Unsafe, Unknown }
    public enum DecisionStep { Evaluate, Press, Load }

    public enum BoostReason
    {
        PatchInactive, MultiplierOne, ThreatHere, ForcedSlowdown, UserState, DraftedHere,
        NotEvaluatedHere, FightElsewhere, OtherMapNotEvaluated, Pending, NoPawnHere, On
    }

    public readonly struct MapSnapshot
    {
        public readonly int MapId;
        public readonly MapThreat Threat;
        public readonly bool Drafted;

        public MapSnapshot(int mapId, MapThreat threat, bool drafted)
        {
            MapId = mapId;
            Threat = threat;
            Drafted = drafted;
        }
    }

    public sealed class BoostSnapshot
    {
        public BoostDisableSource Saved;
        public bool ManualReenable;
        public bool PatchHealthy;
        public bool MultiplierAboveOne;
        public bool ForcedSlowdown;
        public MapSnapshot[] Maps;
        public int ViewedMapId;

        // An unreadable map has no movement entry, but it prevents an all-clear.
        // A missing id still counts even though there is no map to look up.
        internal HashSet<int?> UnlistedMapIds { get; set; }

        // The driver can distinguish objects sharing an id. Callers with ids alone
        // leave the index unset. A negative index means there is no matching entry.
        internal int? ViewedMapIndex { get; set; }
        internal bool ViewedMapUnlisted { get; set; }
    }

    public sealed class BoostDecision
    {
        public BoostDisableSource Saved;
        public bool[] Boost;
        public BoostReason Reason;
    }

    public static class BoostDecider
    {
        internal readonly struct Threats
        {
            internal readonly bool AnyUnsafe;
            internal readonly bool AnyUnknown;

            internal Threats(BoostSnapshot snapshot)
            {
                AnyUnknown = snapshot.UnlistedMapIds?.Count > 0;
                foreach (MapSnapshot map in snapshot.Maps)
                {
                    AnyUnsafe |= map.Threat == MapThreat.Unsafe;
                    AnyUnknown |= map.Threat == MapThreat.Unknown;
                }
            }
        }

        public static BoostDecision Decide(BoostSnapshot snapshot, DecisionStep step)
        {
            var threats = new Threats(snapshot);
            BoostDisableSource saved = NextSaved(snapshot, step, threats);
            var boost = new bool[snapshot.Maps.Length];
            BoostReason viewed = ReasonFor(snapshot, saved, threats, null, snapshot.ForcedSlowdown, snapshot.ViewedMapUnlisted);
            for (int i = 0; i < boost.Length; i++)
            {
                MapSnapshot map = snapshot.Maps[i];
                BoostReason reason = ReasonFor(snapshot, saved, threats, map, snapshot.ForcedSlowdown);
                boost[i] = reason == BoostReason.On;
                if (snapshot.ViewedMapIndex is int index ? i == index :
                    snapshot.ViewedMapId != -1 && map.MapId == snapshot.ViewedMapId) viewed = reason;
            }
            return new BoostDecision { Saved = saved, Boost = boost, Reason = viewed };
        }

        private static bool UserState(BoostDisableSource saved)
            => saved is BoostDisableSource.UserManual or BoostDisableSource.CombatStarted;

        private static BoostDisableSource NextSaved(BoostSnapshot s, DecisionStep step, Threats threats)
        {
            BoostDisableSource saved = s.Saved;
            if (step == DecisionStep.Load)
                return saved == BoostDisableSource.ForcedSpeed ? BoostDisableSource.None : saved;
            if (!s.PatchHealthy) return saved;

            if (!s.ManualReenable && saved == BoostDisableSource.CombatDetected)
                saved = BoostDisableSource.None;
            if (s.ManualReenable && threats.AnyUnsafe && saved == BoostDisableSource.None)
                saved = BoostDisableSource.CombatDetected;
            if (step != DecisionStep.Press) return saved;

            // A press acts on the evaluation above, before anything is written to the save.
            bool clear = !threats.AnyUnsafe && !threats.AnyUnknown;
            if (UserState(saved))
                return s.ManualReenable && !clear ? BoostDisableSource.CombatDetected : BoostDisableSource.None;
            if (saved == BoostDisableSource.CombatDetected && clear) return BoostDisableSource.None;
            return BoostDisableSource.UserManual;
        }

        // The view and the slowdown can change between scans. Neither changes the saved value.
        internal static BoostReason ReasonFor(BoostSnapshot s, BoostDisableSource saved, Threats threats,
            MapSnapshot? here, bool forced, bool unlisted = false)
        {
            if (!s.PatchHealthy) return BoostReason.PatchInactive;
            if (!s.MultiplierAboveOne) return BoostReason.MultiplierOne;
            if (here?.Threat == MapThreat.Unsafe) return BoostReason.ThreatHere;
            if (forced) return BoostReason.ForcedSlowdown;
            if (UserState(saved)) return BoostReason.UserState;
            if (here?.Drafted == true) return BoostReason.DraftedHere;
            if (here?.Threat == MapThreat.Unknown || unlisted) return BoostReason.NotEvaluatedHere;
            if (saved == BoostDisableSource.CombatDetected && threats.AnyUnsafe) return BoostReason.FightElsewhere;
            if (s.ManualReenable && threats.AnyUnknown) return BoostReason.OtherMapNotEvaluated;
            if (saved == BoostDisableSource.CombatDetected) return BoostReason.Pending;
            return here.HasValue ? BoostReason.On : BoostReason.NoPawnHere;
        }
    }
}
