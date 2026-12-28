using System;
using System.Collections.Generic;
using System.Text;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace OOCSpeedBoost
{
    // A dev-mode action that writes a threat report for the viewed map to the log. It scans the map
    // afresh, with the same scan the boost goes by, but changes nothing: no cached verdict, no tooltip
    // diagnostics, no saved state.
    public static class PaceDebugActions
    {
        private static readonly char[] lineBreaks = { '\r', '\n' };

        // A literal label: action names are read before translations load.
        [DebugAction("General", "Peacetime Pace: threat report", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void ThreatReport()
        {
            try
            {
                Log.Message(ComposeReport());
            }
            catch (Exception ex)
            {
                Log.Error($"{PaceLog.Prefix} threat report failed: {PaceLog.Describe(ex)}");
            }
        }

        // The report is written part by part, so that one failing part costs neither the parts before it
        // nor those after it.
        private static string ComposeReport()
        {
            var report = new StringBuilder();
            report.AppendLine($"{PaceLog.Prefix} threat report");

            SpeedModSettings s = BoostGate.Settings;
            Part(report, "mod", () => AppendModState(report, s));
            if (s != null) Part(report, "settings", () => AppendSettings(report, s));

            Map map = null;
            Part(report, "viewed map", () =>
            {
                map = Find.CurrentMap;
                report.AppendLine(map == null
                    ? "[viewed map] none"
                    : $"[viewed map] #{map.uniqueID}, {map.Parent?.Label ?? "no parent"}");
            });
            if (map == null) return report.ToString();

            if (s != null) Part(report, "threat scan", () => AppendScan(report, map));
            Part(report, "hostile factions", () => AppendHostileFactions(report, map));
            Part(report, "hostile lords", () => AppendHostileLords(report, map));
            return report.ToString();
        }

        // Writes one part. If it fails, what it wrote so far stays and one line says so.
        private static void Part(StringBuilder report, string name, Action write)
        {
            try
            {
                write();
            }
            catch (Exception ex)
            {
                if (report[report.Length - 1] != '\n') report.AppendLine();   // it broke off inside a line
                report.AppendLine($"  (the part \"{name}\" failed: {FirstLine(PaceLog.Describe(ex))})");
            }
        }

        private static string FirstLine(string text)
        {
            int end = text.IndexOfAny(lineBreaks);
            return end < 0 ? text : text.Substring(0, end);
        }

        private static void AppendModState(StringBuilder report, SpeedModSettings s)
        {
            BoostDisableSource saved = Current.Game.GetComponent<OOCGameComponent>().disableSource;
            report.AppendLine("[mod]");
            report.AppendLine($"  saved state         {saved} (is None: {Flag(saved == BoostDisableSource.None)})");
            report.AppendLine($"  hooks               {PatchHealth.Summary}");
            report.AppendLine($"  forced normal speed {Flag(BoostGate.ForcedSlowdown)}");
            string label = ("OOC.DisableSource." + saved).Translate().Resolve();
            report.AppendLine($"  saved meaning       {label}");
            report.AppendLine($"  boost here          {BoostDriver.Last?.ViewedReason().ToString() ?? "unavailable"}");
            if (s == null) report.AppendLine("  settings            missing");
        }

        private static void AppendSettings(StringBuilder report, SpeedModSettings s)
        {
            report.AppendLine("[settings]");
            foreach ((string key, object value) in SettingRows(s))
                report.AppendLine($"  {key,-30} {value}");
        }

        // The scan's result, or why there is none.
        private static void AppendScan(StringBuilder report, Map map)
        {
            report.AppendLine("  note                a fresh scan; the cached verdict is not changed");
            ThreatScanResult scan;
            try
            {
                scan = ThreatScan.Scan(map);
            }
            catch (Exception ex)
            {
                report.AppendLine($"  verdict now         NOT READABLE, treated as not safe: {FirstLine(PaceLog.Describe(ex))}");
                return;
            }
            report.AppendLine($"  verdict now         {(scan.Unsafe ? "UNSAFE" : "SAFE")}");
            report.AppendLine($"  hostile targets     {scan.HostileCount}");
            report.AppendLine($"  aggressive pawns    {scan.AggressiveCount} (beyond the hostile targets)");
            report.AppendLine($"  hostile lords       {scan.LordCount}");
            report.AppendLine($"  drafted colonist    {(scan.Drafted ? "yes" : "no")}");
            report.AppendLine($"  pawns looked at     {scan.ScannedPawns}");
            if (scan.Reason.Length > 0) report.AppendLine($"  because             {scan.Reason}");
        }

        private static void AppendHostileFactions(StringBuilder report, Map map)
        {
            report.AppendLine("[hostile factions with pawns here]");
            Faction player = Faction.OfPlayer;
            foreach (Faction faction in Find.FactionManager.AllFactionsVisible)
            {
                if (faction == null || !faction.HostileTo(player)) continue;
                List<Pawn> pawns = map.mapPawns.SpawnedPawnsInFaction(faction);
                if (pawns == null || pawns.Count == 0) continue;
                report.AppendLine($"  faction {faction.Name}");
                Field(report, 2, "spawned pawns", pawns.Count);
                foreach (Pawn pawn in pawns)
                {
                    if (pawn == null) continue;
                    report.AppendLine($"    pawn {pawn.LabelShort}");
                    Field(report, 3, "dead", Flag(pawn.Dead));
                    Field(report, 3, "downed", Flag(pawn.Downed));
                    Field(report, 3, "mental state", pawn.MentalStateDef?.defName ?? "none");
                    Field(report, 3, "dormant", Flag(ThreatScan.IsDormant(pawn)));
                    Field(report, 3, "fogged", Flag(ThreatScan.IsFoggedOn(pawn, map)));
                }
            }
        }

        private static void AppendHostileLords(StringBuilder report, Map map)
        {
            report.AppendLine("[hostile lords]");
            Faction player = Faction.OfPlayer;
            List<Lord> lords = map.lordManager?.lords;
            if (lords == null) return;
            foreach (Lord lord in lords)
            {
                if (!ThreatScan.IsHostileLord(lord, player)) continue;
                report.AppendLine($"  lord {lord.LordJob?.GetType().Name ?? "without job"}");
                Field(report, 2, "faction", lord.faction.Name);
                Field(report, 2, "owned pawns", lord.ownedPawns?.Count ?? 0);
                Field(report, 2, "lord toil", lord.CurLordToil?.GetType().Name ?? "none");
                if (lord.ownedPawns == null) continue;
                foreach (Pawn pawn in lord.ownedPawns)
                {
                    if (pawn == null) continue;
                    report.AppendLine($"    member {pawn.LabelShort}");
                    if (pawn.Spawned)
                    {
                        Field(report, 3, "cell", pawn.Position);
                        Field(report, 3, "fogged", Flag(ThreatScan.IsFoggedOn(pawn, map)));
                    }
                    else
                    {
                        Field(report, 3, "held by", pawn.ParentHolder?.GetType().Name ?? "nothing");
                    }
                }
            }
        }

        // Every setting under its saved key.
        private static IEnumerable<(string key, object value)> SettingRows(SpeedModSettings s)
        {
            yield return ("speedBoostMult", s.walkMultiplier);
            yield return ("speedUpTransitions", s.shortenWaits);
            yield return ("boostNeutralPawns", s.includeFriendlyVisitors);
            yield return ("disableWhenDrafted", s.draftedIsThreat);
            yield return ("countDormantPawnsAsHostile", s.dormantIsThreat);
            yield return ("countSolitaryInsectsAsHostile", s.loneInsectIsThreat);
            yield return ("ignoreFoggedHostiles", s.skipFogged);
            yield return ("showBoostToggle", s.showButton);
            yield return ("manualReactivation", s.reenableByHand);
            yield return ("checkCombatTicks", s.threatCheckTicks);
            yield return ("refreshTicks", s.heartbeatTicks);
            yield return ("verboseLogging", s.logDetails);
        }

        private static string Flag(bool value) => value ? "yes" : "no";

        // One "field: value" line, indented two spaces per level.
        private static void Field(StringBuilder report, int level, string name, object value)
            => report.Append(' ', level * 2).Append(name).Append(": ").Append(value).AppendLine();
    }
}
