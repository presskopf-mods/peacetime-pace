using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace OOCSpeedBoost
{
    // Tick is the game tick of this decision. Sequence counts completed evaluations and presses
    // since initialization. Zero is the load record, with migration applied and no threats read yet.
    public sealed class EvaluationRecord
    {
        public readonly BoostSnapshot Snapshot;
        public readonly BoostDecision Decision;
        public readonly int Tick;
        public readonly int Sequence;
        public readonly int ScannedPawns;     // Tests read the total across all scanned maps.

        private readonly BoostDecider.Threats threats;
        private readonly Dictionary<Map, int> indices;
        private readonly Map[] boosted;
        private readonly int boostedCount;
        private readonly ThreatScanResult[] scans;

        internal EvaluationRecord(BoostSnapshot snapshot, DecisionStep step, int tick, int sequence,
            ThreatScanResult[] scans, Dictionary<Map, int> indices)
        {
            this.indices = indices;
            Map viewed = BoostDriver.ViewedMap;
            int? index = IndexOf(viewed);
            snapshot.ViewedMapId = BoostDriver.IdOfView(viewed);
            snapshot.ViewedMapIndex = index ?? -1;
            snapshot.ViewedMapUnlisted = index == -1;
            Snapshot = snapshot;
            Decision = BoostDecider.Decide(snapshot, step);
            Tick = tick;
            Sequence = sequence;
            this.scans = scans;
            threats = new BoostDecider.Threats(snapshot);
            for (int i = 0; i < snapshot.Maps.Length; i++)
                ScannedPawns += scans[i]?.ScannedPawns ?? 0;

            // A slowdown can end before the next scan. Keep the same decision with that one
            // input released so a pawn need only check the live signal at cell entry.
            boosted = new Map[snapshot.Maps.Length];
            foreach ((Map map, int i) in indices)
            {
                if (i < 0) continue;
                bool allowed = snapshot.ForcedSlowdown
                    ? BoostDecider.ReasonFor(snapshot, Decision.Saved, threats, snapshot.Maps[i], false) == BoostReason.On
                    : Decision.Boost[i];
                if (allowed) boosted[boostedCount++] = map;
            }
        }

        // A relevant map with no usable id has index -1. An absent map has no index.
        private int? IndexOf(Map map) => map != null && indices.TryGetValue(map, out int i) ? i : null;
        internal bool Allows(Map map)
        {
            for (int i = 0; i < boostedCount; i++)
                if (ReferenceEquals(boosted[i], map)) return true;
            return false;
        }

        internal bool TryGetScan(Map map, out int id, out ThreatScanResult scan)
        {
            int i = IndexOf(map) ?? -1;
            id = i >= 0 ? Snapshot.Maps[i].MapId : -1;
            scan = i >= 0 ? scans[i] : null;
            return i >= 0;
        }
        internal bool AnyUnsafe => threats.AnyUnsafe;

        internal BoostReason ViewedReason()
        {
            int? index = IndexOf(BoostDriver.ViewedMap);
            return BoostDecider.ReasonFor(Snapshot, Decision.Saved, threats,
                index >= 0 ? Snapshot.Maps[index.Value] : null, BoostGate.ForcedSlowdown, index == -1);
        }
    }

    public sealed class BoostDriver
    {
        // Only the component owns its driver. No lookup through the game's component list on a walk.
        private static System.WeakReference<BoostDriver> active;
        private static BoostDriver Active => active != null && active.TryGetTarget(out BoostDriver driver) ? driver : null;

        public static EvaluationRecord Last
        {
            get
            {
                BoostDriver driver = Active;
                return driver != null && ReferenceEquals(driver.game, Current.Game) ? driver.last : null;
            }
        }

        internal static bool CheckFailed => Active is BoostDriver driver
            && ReferenceEquals(driver.game, Current.Game) && driver.checkFailed;

        internal static Map ViewedMap
        {
            get
            {
                try { return Find.CurrentMap; }
                catch (Exception ex)
                {
                    ListingFailure("the viewed map", ex);
                    return null;
                }
            }
        }

        internal static int IdOfView(Map map)
        {
            if (map == null) return -1;
            // Reserve -1 for no view, even when a map's id is missing.
            try
            {
                int id = map.uniqueID;
                return id == -1 ? -2 : id;
            }
            catch (Exception ex)
            {
                ListingFailure("the viewed map id", ex);
                return -2;
            }
        }

        private readonly Game game;
        private readonly OOCGameComponent component;
        private EvaluationRecord last;
        private int sequence;
        private bool loaded;
        private bool checkFailed;
        private bool listingFailureLogged;
        private bool scanFailureLogged;
        private double nextRefresh;
        private (float, bool, bool, bool, bool, bool, bool, bool, bool, int, int, bool) settings;

        internal BoostDriver(Game game, OOCGameComponent component)
        {
            this.game = game;
            this.component = component;
        }

        internal void Initialize()
        {
            active = new System.WeakReference<BoostDriver>(this);
            Run(Trigger.Load);
        }

        private enum Trigger { Load, Tick, Update, Settings, Press }

        internal void Tick() => Run(Trigger.Tick);
        internal void Update() => Run(Trigger.Update);
        internal static void CheckSettings() => Active?.Run(Trigger.Settings);
        internal static EvaluationRecord Press() => Active?.Run(Trigger.Press);

        private EvaluationRecord Run(Trigger trigger)
        {
            try
            {
                if (!ReferenceEquals(game, Current.Game)) return null;
                SpeedModSettings s = BoostGate.Settings;
                TickManager clock = Find.TickManager;
                int tick = clock.TicksGame;
                if (!loaded)
                {
                    Commit(DecisionStep.Load, tick, s);
                    loaded = true;
                }
                if (s == null) return null;

                var values = (s.walkMultiplier, s.shortenWaits, s.includeFriendlyVisitors, s.draftedIsThreat,
                    s.dormantIsThreat, s.loneInsectIsThreat, s.skipFogged, s.showButton, s.reenableByHand,
                    s.threatCheckTicks, s.heartbeatTicks, s.logDetails);
                if (trigger == Trigger.Load)
                {
                    settings = values;
                    return null;
                }
                bool changed = !settings.Equals(values);
                if (changed) nextRefresh = 0;
                bool due = Due(trigger, clock, s, tick);
                if (!changed && !due && trigger != Trigger.Press) return null;

                Commit(trigger == Trigger.Press ? DecisionStep.Press : DecisionStep.Evaluate, tick, s);
                settings = values;
                return last;
            }
            catch (Exception ex)
            {
                last = null;
                checkFailed = true;
                PaceLog.HookError("boost evaluation", ex);
                return null;
            }
        }

        private bool Due(Trigger trigger, TickManager clock, SpeedModSettings s, int tick)
        {
            if (trigger == Trigger.Tick)
            {
                nextRefresh = 0;
                return sequence == 0 || last == null || tick < last.Tick || tick - last.Tick >= s.threatCheckTicks;
            }
            if (trigger != Trigger.Update) return false;
            if (!clock.Paused)
            {
                nextRefresh = 0;
                return false;
            }

            // Keep the original rhythm across late frames without repeating scans to catch up.
            double now = Time.realtimeSinceStartupAsDouble;
            double interval = Math.Max(1, s.heartbeatTicks) / 60d;
            if (nextRefresh == 0) nextRefresh = now + interval;
            if (now < nextRefresh) return sequence == 0;
            nextRefresh += (1 + Math.Floor((now - nextRefresh) / interval)) * interval;
            return true;
        }

        private void Commit(DecisionStep step, int tick, SpeedModSettings s)
        {
            EvaluationRecord previous = last;
            last = null;
            var snapshot = new BoostSnapshot();
            var indices = new Dictionary<Map, int>(ReferenceEqualityComparer.Instance);
            Dictionary<int, Map> maps = ListMaps(snapshot, indices);
            var relevant = new List<MapSnapshot>(maps.Count);
            var scans = new ThreatScanResult[maps.Count];
            foreach ((int id, Map map) in maps)
            {
                if (snapshot.UnlistedMapIds?.Contains(id) == true) continue;
                indices[map] = relevant.Count;
                ThreatScanResult scan = step == DecisionStep.Load ? null : Read(map, id);
                scans[relevant.Count] = scan;
                MapThreat threat = scan == null ? MapThreat.Unknown : scan.Unsafe ? MapThreat.Unsafe : MapThreat.Safe;
                relevant.Add(new MapSnapshot(id, threat, scan?.Drafted == true));
            }

            snapshot.Saved = component.disableSource;
            snapshot.ManualReenable = s?.reenableByHand == true;
            snapshot.PatchHealthy = PatchHealth.RequiredHealthy;
            snapshot.MultiplierAboveOne = BoostGate.Multiplier > BoostGate.MinMultiplier;
            snapshot.ForcedSlowdown = BoostGate.ForcedSlowdown;
            snapshot.Maps = relevant.ToArray();
            var record = new EvaluationRecord(snapshot, step, tick, step == DecisionStep.Load ? 0 : sequence + 1, scans, indices);

            // No game calls or allocations between the saved write and publication.
            if (snapshot.Saved != record.Decision.Saved) component.disableSource = record.Decision.Saved;
            sequence = record.Sequence;
            checkFailed = false;
            last = record;

            if (s?.logDetails == true) LogChanges(previous, record, maps);
        }

        // Only maps that might have an eligible pawn can prevent an all-clear or clash by id.
        private static Dictionary<int, Map> ListMaps(BoostSnapshot snapshot, Dictionary<Map, int> indices)
        {
            List<Map> maps = Find.Maps;
            var listed = new Dictionary<int, Map>(maps.Count);
            if (BoostGate.Settings == null) return listed;
            foreach (Map map in maps)
            {
                bool listingFailed = false;
                try
                {
                    if (!HasEligiblePawn(map)) continue;
                }
                catch (Exception ex)
                {
                    listingFailed = true;
                    ListingFailure("the pawns on a map", ex);
                }

                if (map != null) indices[map] = -1;
                int? id = null;
                try
                {
                    id = map.uniqueID;
                    if (listingFailed)
                        (snapshot.UnlistedMapIds ??= new()).Add(id);
                    else if (id == -1 || !listed.TryAdd(id.Value, map))
                        throw new InvalidOperationException($"Missing or duplicate map id {id}");
                }
                catch (Exception ex)
                {
                    (snapshot.UnlistedMapIds ??= new()).Add(id);
                    ListingFailure("a map id", ex);
                }
            }
            return listed;
        }

        // As in the scan, use the attack target group so pawns with inactive minds count too.
        private static bool HasEligiblePawn(Map map)
        {
            bool uncertain = false;
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.AttackTarget))
            {
                if (thing is not Pawn pawn) continue;
                try
                {
                    if (pawn.Spawned && pawn.Map == map && BoostGate.Eligible(pawn)) return true;
                }
                catch (Exception ex)
                {
                    // This pawn cannot establish safety by making its map disappear.
                    uncertain = true;
                    ListingFailure("a pawn's eligibility", ex);
                }
            }
            return uncertain;
        }

        internal static void ListingFailure(string source, Exception ex)
        {
            BoostDriver driver = Active;
            if (driver == null || driver.listingFailureLogged) return;
            driver.listingFailureLogged = true;
            try
            {
                Log.Error($"{PaceLog.Prefix} could not check {source}. Further errors checking maps and pawns "
                    + $"in this game are not logged. {PaceLog.Describe(ex)}");
            }
            catch (Exception) { }
        }

        private ThreatScanResult Read(Map map, int id)
        {
            try
            {
                return ThreatScan.Scan(map);
            }
            catch (Exception ex)
            {
                if (!scanFailureLogged)
                {
                    scanFailureLogged = true;
                    try
                    {
                        Log.Error($"{PaceLog.Prefix} the threats on map {id} could not be read, so walking there stays at normal speed "
                            + $"until they can. Further failures in this game are not logged. {PaceLog.Describe(ex)}");
                    }
                    catch (Exception) { }
                }
                return null;
            }
        }

        private static void LogChanges(EvaluationRecord previous, EvaluationRecord current, Dictionary<int, Map> maps)
        {
            try
            {
                if (current.Snapshot.Saved != current.Decision.Saved)
                    PaceLog.Detail($"saved state now {current.Decision.Saved} (was {current.Snapshot.Saved})");
                if (previous == null) return;
                foreach ((int id, Map map) in maps)
                {
                    previous.TryGetScan(map, out _, out ThreatScanResult before);
                    current.TryGetScan(map, out _, out ThreatScanResult after);
                    if (before == null || after == null || before.Unsafe == after.Unsafe) continue;
                    PaceLog.Detail(after.Unsafe
                        ? $"map {id} turned unsafe: {after.Reason}"
                        : $"map {id} turned safe");
                }
            }
            catch (Exception ex)
            {
                PaceLog.HookError("verbose log", ex);
            }
        }
    }
}
