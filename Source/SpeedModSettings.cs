using UnityEngine;
using Verse;

namespace OOCSpeedBoost
{
    // The mod settings. The class name and the saved keys with their defaults are what existing
    // settings files hold; the fields behind them are named for what they mean here. Values are
    // taken as loaded, without clamping.
    public class SpeedModSettings : ModSettings
    {
        public const float DefaultWalkMultiplier = 8f;
        public const int DefaultThreatCheckTicks = 30;
        public const int DefaultHeartbeatTicks = 30;

        // speed
        public float walkMultiplier = DefaultWalkMultiplier;
        public bool shortenWaits = true;
        public bool includeFriendlyVisitors = true;

        // drafting and threat filters
        public bool draftedIsThreat = true;
        public bool dormantIsThreat = true;
        public bool loneInsectIsThreat = true;
        public bool skipFogged = true;

        // controls
        public bool showButton = true;
        public bool reenableByHand = false;

        // timing and diagnostics
        public int threatCheckTicks = DefaultThreatCheckTicks;
        public int heartbeatTicks = DefaultHeartbeatTicks;
        public bool logDetails = false;

        // Saved in alphabetical order of the keys.
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref includeFriendlyVisitors, "boostNeutralPawns", true);
            Scribe_Values.Look(ref threatCheckTicks, "checkCombatTicks", DefaultThreatCheckTicks);
            Scribe_Values.Look(ref dormantIsThreat, "countDormantPawnsAsHostile", true);
            Scribe_Values.Look(ref loneInsectIsThreat, "countSolitaryInsectsAsHostile", true);
            Scribe_Values.Look(ref draftedIsThreat, "disableWhenDrafted", true);
            Scribe_Values.Look(ref skipFogged, "ignoreFoggedHostiles", true);
            Scribe_Values.Look(ref reenableByHand, "manualReactivation", false);
            Scribe_Values.Look(ref heartbeatTicks, "refreshTicks", DefaultHeartbeatTicks);
            Scribe_Values.Look(ref showButton, "showBoostToggle", true);
            Scribe_Values.Look(ref walkMultiplier, "speedBoostMult", DefaultWalkMultiplier);
            Scribe_Values.Look(ref shortenWaits, "speedUpTransitions", true);
            Scribe_Values.Look(ref logDetails, "verboseLogging", false);
        }
    }

    // The Mod class. Its type name is part of the settings file name.
    public class SpeedModMod : Mod
    {
        public SpeedModSettings Settings { get; }

        public SpeedModMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<SpeedModSettings>();
        }

        public override string SettingsCategory() => "PeacetimePace.Options.PageTitle".Translate();

        // Four titled sections: drafting and threats, button and re-enabling, speed, timing and diagnostics.
        // Inside a section the checkboxes come in alphabetical order of their English labels.
        public override void DoSettingsWindowContents(Rect inRect)
        {
            SpeedModSettings s = Settings;
            if (s == null) return;
            var page = new Listing_Standard();
            page.Begin(inRect);
            try
            {
                Section(page, "PeacetimePace.Options.SectionThreats".Translate());
                page.CheckboxLabeled("PeacetimePace.Options.DraftedIsThreat".Translate(), ref s.draftedIsThreat);
                page.CheckboxLabeled("PeacetimePace.Options.LoneInsectIsThreat".Translate(), ref s.loneInsectIsThreat);
                page.CheckboxLabeled("PeacetimePace.Options.SkipFogged".Translate(), ref s.skipFogged,
                    "PeacetimePace.Options.SkipFoggedTip".Translate());
                page.CheckboxLabeled("PeacetimePace.Options.DormantIsThreat".Translate(), ref s.dormantIsThreat);

                Section(page, "PeacetimePace.Options.SectionControls".Translate());
                page.CheckboxLabeled("PeacetimePace.Options.ReenableByHand".Translate(), ref s.reenableByHand);
                page.CheckboxLabeled("PeacetimePace.Options.ShowButton".Translate(), ref s.showButton);

                Section(page, "PeacetimePace.Options.SectionSpeed".Translate());
                page.CheckboxLabeled("PeacetimePace.Options.ShortenWaits".Translate(), ref s.shortenWaits,
                    "PeacetimePace.Options.ShortenWaitsTip".Translate());
                page.CheckboxLabeled("PeacetimePace.Options.FriendlyVisitors".Translate(), ref s.includeFriendlyVisitors,
                    "PeacetimePace.Options.FriendlyVisitorsTip".Translate());
                page.Label("PeacetimePace.Options.WalkMultiplier".Translate(s.walkMultiplier.ToString("0.0")));
                float moved = page.Slider(s.walkMultiplier, 1f, 20f);
                if (moved != s.walkMultiplier) s.walkMultiplier = Mathf.Round(moved * 10f) / 10f;

                Section(page, "PeacetimePace.Options.SectionTiming".Translate());
                page.CheckboxLabeled("PeacetimePace.Options.LogDetails".Translate(), ref s.logDetails,
                    "PeacetimePace.Options.LogDetailsTip".Translate());
                page.Label("PeacetimePace.Options.HeartbeatTicks".Translate(s.heartbeatTicks));
                s.heartbeatTicks = WholeNumberSlider(page, s.heartbeatTicks, 5, 120);
                page.Label("PeacetimePace.Options.ThreatCheckTicks".Translate(s.threatCheckTicks));
                s.threatCheckTicks = WholeNumberSlider(page, s.threatCheckTicks, 10, 300);
            }
            finally
            {
                BoostDriver.CheckSettings();
                Text.Font = GameFont.Small;
                page.End();
            }
        }

        // A section title in the larger font, with a line under it.
        private static void Section(Listing_Standard page, string title)
        {
            page.Gap(8f);
            Text.Font = GameFont.Medium;
            page.Label(title);
            Text.Font = GameFont.Small;
            page.GapLine(6f);
        }

        // A whole-number slider; the value only changes when the slider was moved.
        private static int WholeNumberSlider(Listing_Standard page, int value, int min, int max)
        {
            float moved = page.Slider(value, min, max);
            return moved == value ? value : Mathf.RoundToInt(moved);
        }
    }
}
