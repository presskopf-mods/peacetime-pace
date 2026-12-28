using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace OOCSpeedBoost
{
    // What one scan of one map found. It holds numbers and texts only, no map and no pawn, so it may
    // be kept.
    public sealed class ThreatScanResult
    {
        public readonly bool Unsafe;
        public readonly int ScannedPawns;     // spawned pawns the scan looked at one by one
        public readonly int HostileCount;     // (a) hostile attack targets that count, pawns or not
        public readonly int LordCount;        // (b) hostile lords with an active member on the map
        public readonly bool Drafted;         // (c) a drafted free colonist, when that setting is on
        public readonly int AggressiveCount;  // (d) aggressive pawns that (a) does not count

        // Null while there is nothing to name.
        private readonly NameList hostileNames;
        private readonly NameList lordNames;
        private readonly NameList aggressiveNames;
        private readonly NameList tooltipNames;
        private string reason;
        private string cause;

        internal ThreatScanResult(int scannedPawns, int hostileCount, NameList hostileNames, int lordCount,
            NameList lordNames, bool drafted, int aggressiveCount, NameList aggressiveNames, NameList tooltipNames)
        {
            ScannedPawns = scannedPawns;
            HostileCount = hostileCount;
            LordCount = lordCount;
            Drafted = drafted;
            AggressiveCount = aggressiveCount;
            Unsafe = hostileCount > 0 || lordCount > 0 || aggressiveCount > 0;
            this.hostileNames = hostileNames;
            this.lordNames = lordNames;
            this.aggressiveNames = aggressiveNames;
            this.tooltipNames = tooltipNames;
        }

        // Keep diagnostic fallbacks out of the tooltip and join the names only on first use.
        internal string Cause => cause ??= tooltipNames?.ToString() ?? "";

        // Why the map is unsafe; empty while it is safe. English diagnostics, not localized. Put
        // together when first asked for, since most results are never shown.
        public string Reason => reason ??= Describe();

        private string Describe()
        {
            if (!Unsafe) return "";
            var parts = new List<string>(3);
            AddPart(parts, HostileCount, "hostile target(s)", hostileNames);
            AddPart(parts, AggressiveCount, "aggressive pawn(s)", aggressiveNames);
            AddPart(parts, LordCount, "hostile group(s)", lordNames);
            return string.Join("; ", parts);
        }

        private static void AddPart(List<string> parts, int count, string what, NameList names)
        {
            if (count > 0) parts.Add(names == null ? $"{count} {what}" : $"{count} {what} ({names})");
        }
    }

    // The one place that knows what a threat is. Any one of these makes a map unsafe:
    //   (a) a hostile attack target that counts,
    //   (b) a hostile lord with an active member on the map,
    //   (d) a pawn in an aggressive mental state, whatever its faction, that (a) does not count. Most
    //       such states make their pawn hostile to the colony, but some, like a murderous rage, do not.
    //
    // A drafted colonist is reported separately because drafting only pauses this map.
    // A scan reads the map and writes nothing, and what it has to remember meanwhile belongs to it
    // alone, so a scan started inside another one disturbs nothing. It runs often and on the main
    // thread, so on a safe map it creates no garbage beyond its result (and a list of hive cells, when
    // lone insects are left out and there are insects), and it asks the game only for lists that the
    // game keeps anyway.
    public static class ThreatScan
    {
        private const int HiveRadius = 30;

        // The defs of hive-like things, collected on first use.
        private static List<ThingDef> hiveDefs;

        // Evaluates every threat source of the map. Throws when one of them cannot be read, so that a
        // result always covers all of them: a scan that missed a source must never look like a safe map.
        [MethodImpl(MethodImplOptions.NoInlining)]   // stays one call that other code can hook
        public static ThreatScanResult Scan(Map map)
        {
            var pass = new Pass(Required(map, "the map"), Required(BoostGate.Settings, "the mod settings"));
            Faction player = Required(Faction.OfPlayerSilentFail, "the player's faction");
            HashSet<IAttackTarget> targets = Required(map.attackTargetsCache?.TargetsHostileToColony, "the hostile targets");
            List<Lord> lords = Required(map.lordManager?.lords, "the groups");
            List<Thing> allTargets = Required(map.listerThings?.ThingsInGroup(ThingRequestGroup.AttackTarget), "the attack targets");

            NameList tooltipNames = null;
            int hostileCount = 0;
            NameList hostileNames = null;
            HashSet<Pawn> countedPawns = null;   // the pawns among them, which (d) leaves out
            foreach (IAttackTarget target in targets)
            {
                if (!TargetCounts(target, ref pass)) continue;
                hostileCount++;
                string label = target.Thing.def?.label;
                NameList.Offer(ref hostileNames, label);
                NameList.OfferLabel(ref tooltipNames, label);
                if (target.Thing is Pawn hostile) (countedPawns ??= new HashSet<Pawn>()).Add(hostile);
            }

            int lordCount = 0;
            NameList lordNames = null;
            foreach (Lord lord in lords)
            {
                if (!LordIsActive(lord, player, ref pass)) continue;
                lordCount++;
                string faction = lord.faction.Name;
                NameList.Offer(ref lordNames, LordName(lord, faction));
                NameList.OfferLabel(ref tooltipNames, faction);
            }

            // Every pawn spawned on the map, picked out of all attack targets there, hostile or not. The
            // game sorts things into that group by their class, and the class of every pawn is an attack
            // target; its group for pawns goes by the category in the def instead, which a mod can set to
            // something else. Turrets, hives and the like are in the group too and are passed over.
            //
            // The game also keeps a list of pawns alone, but that one can miss some: it leaves out pawns
            // with an inactive mind, which still carry on with a job they have, an attack included, and it
            // may not take them back when their mind is active again. Should the list change during the
            // pass, the enumeration throws, so the scan fails rather than miss a pawn.
            int scannedPawns = 0;
            int aggressiveCount = 0;
            NameList aggressiveNames = null;
            bool drafted = false;
            foreach (Thing thing in allTargets)
            {
                if (!(thing is Pawn pawn) || !pawn.Spawned || pawn.Map != map) continue;
                scannedPawns++;
                drafted |= pass.DraftedCounts && IsDraftedColonist(pawn, player);
                if (countedPawns?.Contains(pawn) == true || !IsAggressiveThreat(pawn, ref pass)) continue;
                aggressiveCount++;
                MentalStateDef state = pawn.MentalStateDef;
                NameList.Offer(ref aggressiveNames, string.IsNullOrEmpty(state?.label) ? state?.defName : state.label);
                NameList.OfferLabel(ref tooltipNames, state?.label);
            }

            return new ThreatScanResult(scannedPawns, hostileCount, hostileNames, lordCount, lordNames, drafted,
                aggressiveCount, aggressiveNames, tooltipNames);
        }

        private static T Required<T>(T source, string what) where T : class
            => source ?? throw new InvalidOperationException(what + " cannot be read");

        // (a) A hostile attack target counts unless it is gone, hidden in fog (when fog is ignored),
        // a pawn that stays out, or a target the game itself has disabled. Anything that is not a
        // pawn, such as a turret, counts as it is.
        private static bool TargetCounts(IAttackTarget target, ref Pass pass)
        {
            Thing thing = target?.Thing;
            if (thing == null || thing.Destroyed) return false;
            if (thing is Pawn pawn)
            {
                if (IsLeftOut(pawn, ref pass) || IsHarmlessTarget(pawn)) return false;
            }
            else if (pass.SkipFogged && IsFoggedOn(thing, pass.Map))
            {
                return false;
            }
            return !target.ThreatDisabled(null);
        }

        // The filters for single pawns, the same for (a) and (d). The tests are independent of each
        // other; they run roughly from cheapest to dearest.
        private static bool IsLeftOut(Pawn pawn, ref Pass pass)
            => IsDownOrDead(pawn)
            || IsConcealed(pawn, ref pass)
            || (!pass.LoneInsectsCount && IsSolitaryInsect(pawn, ref pass));

        private static bool IsDownOrDead(Pawn pawn) => pawn.Dead || pawn.Downed;

        // In fog while fog is ignored, or asleep while dormant pawns do not count.
        private static bool IsConcealed(Pawn pawn, ref Pass pass)
            => (pass.SkipFogged && IsFoggedOn(pawn, pass.Map)) || (!pass.DormantCounts && IsDormant(pawn));

        // A pawn on the hostile list that poses no threat in its present situation.
        private static bool IsHarmlessTarget(Pawn pawn)
            => IsInContainer(pawn) || HasHarmlessMind(pawn) || IsPatientInMedicalBed(pawn);

        // Inside a casket, pod, shuttle or any other container. Having a holder is not enough: the
        // map is a holder too, since spawning a thing puts it into the map's own list of things, so
        // every pawn standing on a map has one. Only a holder other than a map is a container.
        private static bool IsInContainer(Pawn pawn)
        {
            ThingOwner holder = pawn.holdingOwner;
            return holder != null && !(holder.Owner is Map);
        }

        // No aggressive mental state, and either a prisoner or in some other mental break.
        private static bool HasHarmlessMind(Pawn pawn)
            => !pawn.InAggroMentalState && (pawn.IsPrisoner || pawn.InMentalState);

        // A pawn that is not a prisoner, lying in a medical bed.
        private static bool IsPatientInMedicalBed(Pawn pawn)
            => !pawn.IsPrisoner && pawn.CurrentBed() is Building_Bed bed && bed.Medical;

        // Asleep: it has a dormancy comp that is not awake.
        internal static bool IsDormant(Pawn pawn)
        {
            CompCanBeDormant dormancy = pawn.TryGetComp<CompCanBeDormant>();
            return dormancy != null && !dormancy.Awake;
        }

        // A thing spawned on this map on a fogged cell. Without a fog grid nothing is fogged, which is
        // right for a report; a scan that leaves out fogged things insists on the grid beforehand.
        internal static bool IsFoggedOn(Thing thing, Map map)
            => thing.Spawned && thing.Map == map && map.fogGrid != null && map.fogGrid.IsFogged(thing.Position);

        // (b) A hostile lord counts when one of its pawns is up and on this map and not concealed. A
        // raid stays a threat even when it breaks and flees, as long as it is on the map. The setting
        // for lone insects does not apply: an insect that belongs to a hostile group counts.
        private static bool LordIsActive(Lord lord, Faction player, ref Pass pass)
        {
            if (!IsHostileLord(lord, player)) return false;
            foreach (Pawn member in Required(lord.ownedPawns, "the members of a hostile group"))
            {
                if (IsUpOnMap(member, pass.Map) && !IsConcealed(member, ref pass)) return true;
            }
            return false;
        }

        internal static bool IsHostileLord(Lord lord, Faction player)
            => lord?.faction != null && lord.faction.HostileTo(player);

        private static bool IsUpOnMap(Pawn pawn, Map map)
            => pawn != null && pawn.Spawned && pawn.Map == map && !IsDownOrDead(pawn);

        private static string LordName(Lord lord, string faction)
            => (lord.LordJob?.GetType().Name ?? "no job") + " of " + (faction ?? "no name");

        // (c) A drafted free colonist: a humanlike pawn of the player's faction, slaves included, that no
        // faction holds as a guest or prisoner and that is no mutant the game ranks below humans. Mechs do
        // not count. The conditions are those of the game's own list of free colonists, but they are asked
        // of the pawn itself: that list is drawn from the list of pawns that can miss some (see the pass
        // above), so it can miss the same ones. Being drafted comes first, as nearly every pawn fails it.
        private static bool IsDraftedColonist(Pawn pawn, Faction player)
            => pawn.Drafted
            && pawn.Faction == player
            && pawn.HostFaction == null
            && pawn.RaceProps.Humanlike
            && !(ModsConfig.AnomalyActive && pawn.IsSubhuman);

        // (d) The mental state comes first: it is a cheap test that nearly every pawn fails. A social
        // fight stays between two pawns and a tantrum is aimed at things or ends short of real harm, so
        // neither counts. Every other aggressive state does, including those of other mods. What makes
        // a hostile target harmless or disabled does not excuse an aggressive pawn.
        //
        // Asked only for pawns that (a) did not count. Those it counted are remembered rather than tested
        // again: other mods can have a say in that test, and a second answer that differs would count a
        // pawn twice or not at all.
        private static bool IsAggressiveThreat(Pawn pawn, ref Pass pass)
            => pawn.InAggroMentalState
            && !(pawn.MentalState is MentalState_SocialFighting or MentalState_Tantrum)
            && !IsLeftOut(pawn, ref pass);

        // An insect with no hive-like thing within the hive radius on the map.
        private static bool IsSolitaryInsect(Pawn pawn, ref Pass pass)
            => pawn.RaceProps?.Insect == true && !AnyCellWithin(pass.HiveCells(), pawn.Position, HiveRadius);

        private static bool AnyCellWithin(List<IntVec3> cells, IntVec3 center, int radius)
        {
            int reachSquared = radius * radius;
            foreach (IntVec3 cell in cells)
            {
                int dx = cell.x - center.x;
                int dz = cell.z - center.z;
                if (dx * dx + dz * dz <= reachSquared) return true;
            }
            return false;
        }

        // Where the hive-like things of the map stand. Reads the map's things def by def, which the game
        // keeps sorted that way, and only for the few hive-like defs.
        private static List<IntVec3> ReadHiveCells(Map map)
        {
            var cells = new List<IntVec3>();
            ListerThings things = Required(map.listerThings, "the things on the map");
            foreach (ThingDef def in hiveDefs ??= CollectHiveDefs())
            {
                foreach (Thing thing in Required(things.ThingsOfDef(def), "the hives on the map"))
                {
                    if (thing != null && thing.Spawned) cells.Add(thing.Position);
                }
            }
            return cells;
        }

        // Hive-like defs: hives and their subclasses, and anything that spawns an insect race. This
        // covers modded hives without naming any mod.
        private static List<ThingDef> CollectHiveDefs()
        {
            var hives = new List<ThingDef>();
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def != null && (IsHiveClass(def) || BreedsInsects(def))) hives.Add(def);
            }
            return hives;
        }

        private static bool IsHiveClass(ThingDef def)
            => def.thingClass != null && typeof(Hive).IsAssignableFrom(def.thingClass);

        private static bool BreedsInsects(ThingDef def)
        {
            if (def.comps == null) return false;
            foreach (CompProperties props in def.comps)
            {
                if (!(props is CompProperties_SpawnerPawn spawner) || spawner.spawnablePawnKinds == null) continue;
                foreach (PawnKindDef kind in spawner.spawnablePawnKinds)
                {
                    if (kind?.race?.race?.Insect == true) return true;
                }
            }
            return false;
        }

        // One scan's map and the settings it goes by. The hives are looked up at most once per scan,
        // and only when a lone-insect test needs them; so it is passed on by reference, never copied.
        private struct Pass
        {
            public readonly Map Map;
            public readonly bool SkipFogged;
            public readonly bool DormantCounts;
            public readonly bool LoneInsectsCount;
            public readonly bool DraftedCounts;
            private List<IntVec3> hiveCells;

            public Pass(Map map, SpeedModSettings s)
            {
                Map = map;
                SkipFogged = s.skipFogged;
                DormantCounts = s.dormantIsThreat;
                LoneInsectsCount = s.loneInsectIsThreat;
                DraftedCounts = s.draftedIsThreat;
                hiveCells = null;
                if (SkipFogged) Required(map.fogGrid, "the fog");
            }

            public List<IntVec3> HiveCells() => hiveCells ??= ReadHiveCells(Map);
        }
    }

    // Up to four distinct names in the order first seen, then an ellipsis.
    internal sealed class NameList
    {
        private const int MaxNames = 4;
        private const string Ellipsis = "…";

        private readonly string[] kept = new string[MaxNames];
        private int count;
        private bool overflow;

        // Adds a name; the list itself is created with its first name.
        public static void Offer(ref NameList names, string name)
        {
            if (!string.IsNullOrEmpty(name)) (names ??= new NameList()).Add(name);
        }

        public static void OfferLabel(ref NameList names, string label)
        {
            if (names?.overflow != true && !string.IsNullOrWhiteSpace(label)) Offer(ref names, label);
        }

        private void Add(string name)
        {
            for (int i = 0; i < count; i++)
            {
                if (kept[i] == name) return;
            }
            if (count < kept.Length) kept[count++] = name;
            else overflow = true;
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(kept[i]);
            }
            if (overflow) sb.Append(", ").Append(Ellipsis);
            return sb.ToString();
        }
    }
}
