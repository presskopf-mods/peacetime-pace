using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace OOCSpeedBoost
{
    // Code reaches the key binding by its defName.
    [DefOf]
    public static class PaceKeyBindingDefOf
    {
        public static KeyBindingDef MUR_ToggleBoost;

        static PaceKeyBindingDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(PaceKeyBindingDefOf));
        }
    }

    // The play-settings button, its tooltip, and the press shared with the key binding.
    internal static class ToggleButton
    {
        // A fixed tooltip key: the text changes every frame, and a key derived from the text would
        // never let the tooltip show.
        private const int TipKey = 0x50ACE001;

        private static readonly Color PausedTint = new Color(1f, 0.55f, 0.55f, 1f);
        private static readonly Color PausedTintUnderMouse = new Color(1f, 0.75f, 0.75f, 1f);
        private static readonly Func<string> tipGetter = TipText;
        private static int tipFrame = -1;
        private static string tipText;

        // Toggle only when the game and settings are available, both required hooks are healthy and a fresh check succeeds.
        public static void Press()
        {
            if (!PatchHealth.RequiredHealthy) return;
            EvaluationRecord record = BoostDriver.Press();
            if (record == null) return;

            string message = record.Decision.Saved switch
            {
                BoostDisableSource.UserManual when record.AnyUnsafe => "PeacetimePace.Message.StayOff".Translate().Resolve(),
                BoostDisableSource.UserManual => "PeacetimePace.Message.Off".Translate().Resolve(),
                BoostDisableSource.CombatDetected => "PeacetimePace.Message.Pending".Translate().Resolve(),
                _ => "PeacetimePace.Message.On".Translate().Resolve()
            };
            Messages.Message(message, MessageTypeDefOf.SilentInput, false);
        }

        // The row draws the icon untinted. Draw it again over the same rect for a tint.
        public static void Draw(WidgetRow row)
        {
            Texture2D icon = PeacetimePaceStartup.ToggleIcon;
            if (icon == null) icon = BaseContent.WhiteTex;
            Rect rect = row.Icon(icon);
            TooltipHandler.TipRegion(rect, tipGetter, TipKey);
            bool underMouse = Mouse.IsOver(rect);
            if (Widgets.ButtonInvisible(rect)) Press();

            bool applying;
            try
            {
                applying = BoostDriver.Last?.ViewedReason() == BoostReason.On;
            }
            catch (Exception ex)
            {
                PaceLog.HookError("toggle status", ex);
                applying = false;
            }
            if (!applying) DrawTinted(rect, icon, underMouse ? PausedTintUnderMouse : PausedTint);
            else if (underMouse) DrawTinted(rect, icon, GenUI.MouseoverColor);
        }

        private static void DrawTinted(Rect rect, Texture2D icon, Color tint)
        {
            Color before = GUI.color;
            try
            {
                GUI.color = tint;
                GUI.DrawTexture(rect, icon);
            }
            finally
            {
                GUI.color = before;
            }
        }

        private static string TipText()
        {
            try
            {
                // Sizing and drawing can request the same tooltip in one frame.
                int frame = Time.frameCount;
                if (tipFrame != frame)
                {
                    tipFrame = frame;
                    tipText = "Peacetime Pace";
                    tipText = ComposeTip();
                }
                return tipText;
            }
            catch (Exception ex)
            {
                PaceLog.HookError("toggle tooltip", ex);
                return "Peacetime Pace";
            }
        }

        private static string ComposeTip()
        {
            var lines = new List<string>(6);
            EvaluationRecord record = BoostDriver.Last;
            if (record == null && !PatchHealth.RequiredHealthy)
                lines.Add("PeacetimePace.Reason.PatchInactive".Translate().Resolve());
            else if (record == null)
                lines.Add(BoostDriver.CheckFailed
                    ? "PeacetimePace.Status.Unavailable".Translate().Resolve()
                    : "PeacetimePace.Status.Waiting".Translate().Resolve());
            else
            {
                BoostReason reason = record.ViewedReason();
                lines.Add(("PeacetimePace.Reason." + reason).Translate().Resolve());
            }
            lines.Add("PeacetimePace.Status.Factor".Translate(BoostGate.Multiplier.ToString("0.0")).Resolve());

            if (record != null && record.Sequence > 0 &&
                record.TryGetScan(BoostDriver.ViewedMap, out int id, out ThreatScanResult scan))
            {
                int ticksAgo = Find.TickManager.TicksGame - record.Tick;
                lines.Add("PeacetimePace.Status.Checked".Translate(ticksAgo, id).Resolve());
                AddFindings(lines, scan);
            }

            if (PatchHealth.RequiredHealthy && PatchHealth.IsHealthy("hotkey"))
                lines.Add("PeacetimePace.Status.Key".Translate(HotkeyLabel()).Resolve());
            return string.Join("\n", lines);
        }

        // Without a result the tooltip says so, whatever else pauses the boost.
        private static void AddFindings(List<string> lines, ThreatScanResult scan)
        {
            if (scan == null)
            {
                lines.Add("PeacetimePace.Status.CountsUnread".Translate().Resolve());
                return;
            }
            lines.Add("PeacetimePace.Status.Counts".Translate(scan.HostileCount, scan.LordCount, scan.AggressiveCount).Resolve());
            if (scan.Cause.Length > 0) lines.Add("PeacetimePace.Status.Cause".Translate(scan.Cause).Resolve());
        }

        private static string HotkeyLabel()
        {
            KeyBindingDef key = PaceKeyBindingDefOf.MUR_ToggleBoost;
            if (key != null && key.MainKey != KeyCode.None) return key.MainKeyLabel;
            return "PeacetimePace.Status.NoKey".Translate().Resolve();
        }
    }
}
