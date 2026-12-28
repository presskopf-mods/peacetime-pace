using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace OOCSpeedBoost
{
    // ---------------------------------------------------------------------------------------------
    // A roped animal runs JobDriver_FollowRoper, which does all of its work in the
    // interval action of a single toil, and the game gives animals that interval call only a few times
    // per second. Each call picks a spot a little behind the handler in the marching line and walks
    // there. At a high multiplier the handler is several cells further on before the animal decides
    // again, so it lurches, halts and drifts far enough behind to freeze the handler.
    //
    // Fix: one dispatcher per FollowRoper driver. The game's own interval call and an extra check on
    // every tick (Toil.AddPreTickAction, appended, never replacing another mod's tickAction) share one
    // last-decision tick, so the decision runs about M times as often as the game's interval and never
    // twice in one tick (a thing's per-tick work, which carries the pre-tick actions, comes first).
    // While boosted, a decision waits while a path request is still pending, since starting a new path
    // would cancel it, and on the tick a cell was just entered, since the game would take the step as
    // not begun and throw the path away; the next tick catches up.
    // ---------------------------------------------------------------------------------------------
    public static class JobDriver_FollowRoper_MakeNewToils_Patch
    {
        static void Postfix(JobDriver_FollowRoper __instance, ref IEnumerable<Toil> __result)
        {
            try
            {
                if (PatchHealth.RopeHealthy && __result != null) __result = FollowCadence.Wrap(__instance, __result);
            }
            catch (Exception ex)
            {
                PaceLog.HookError("follow cadence", ex);
            }
        }
    }

    internal static class FollowCadence
    {
        public static IEnumerable<Toil> Wrap(JobDriver_FollowRoper driver, IEnumerable<Toil> toils)
        {
            bool attached = false;
            foreach (Toil toil in toils)
            {
                if (!attached && toil != null && toil.tickIntervalAction != null)
                    attached = Attach(driver, toil);
                yield return toil;
            }
        }

        // All or nothing. The extra check goes in first and stays inert until the dispatcher is armed,
        // which happens only after the interval action was rerouted. On any failure, including one
        // raised after the add already appended, both changes are taken back.
        private static bool Attach(JobDriver_FollowRoper driver, Toil toil)
        {
            Action<int> original = toil.tickIntervalAction;
            Action extra = null;
            try
            {
                // Only this driver's own decision may be skipped or repeated.
                if (driver == null || original.GetInvocationList().Length != 1
                    || !ReferenceEquals(original.Target, driver)
                    || original.Method.DeclaringType != typeof(JobDriver_FollowRoper)) return false;
                var dispatcher = new Dispatcher(driver, original);
                extra = dispatcher.ExtraDecision;
                toil.AddPreTickAction(extra);
                toil.tickIntervalAction = dispatcher.VanillaInterval;
                dispatcher.Arm();
                return true;
            }
            catch (Exception ex)
            {
                if (extra != null) toil.preTickActions?.Remove(extra);
                toil.tickIntervalAction = original;
                PaceLog.HookError("follow cadence attach", ex);
                return false;
            }
        }

        private sealed class Dispatcher
        {
            private const int MaxFailuresInRow = 3;

            private readonly JobDriver_FollowRoper driver;
            private readonly Action<int> decide;
            private int lastDecisionTick = int.MinValue / 2;
            private bool armed;          // the toil carries both parts
            private bool extraStopped;   // the extra decision failed too often in a row
            private int failuresInRow;

            public Dispatcher(JobDriver_FollowRoper driver, Action<int> decide)
            {
                this.driver = driver;
                this.decide = decide;
            }

            public void Arm() => armed = true;

            // While the extra check is not active, the dispatcher acts like the game's own interval
            // call alone.
            private bool ExtraActive => armed && !extraStopped;

            // The game's own interval call, routed through the dispatcher.
            public void VanillaInterval(int delta)
            {
                int now = Find.TickManager.TicksGame;
                bool skip;
                try
                {
                    Pawn pawn = driver.pawn;
                    skip = now == lastDecisionTick
                        || (ExtraActive && LiveRope(pawn) && Guarded(pawn) && BoostGate.AppliesTransition(pawn));
                }
                catch (Exception ex)
                {
                    PaceLog.HookError("follow cadence", ex);
                    skip = false;   // never cost vanilla its own decision
                }
                if (skip) return;
                lastDecisionTick = now;
                decide(delta);
            }

            // A failed extra decision must leave the game's own interval call free to run.
            // After a few failures in a row the extra call stops for this toil.
            public void ExtraDecision()
            {
                if (!ExtraActive) return;
                int before = lastDecisionTick;
                try
                {
                    int now = Find.TickManager.TicksGame;
                    float m = BoostGate.Multiplier;
                    if (m <= BoostGate.MinMultiplier) return;
                    int every = Math.Max(1, (int)Math.Ceiling(15f / m));
                    if (now - lastDecisionTick < every) return;
                    Pawn pawn = driver.pawn;
                    if (!LiveRope(pawn) || Guarded(pawn)) return;
                    if (!BoostGate.AppliesTransition(pawn)) return;
                    int delta = Mathf.Clamp(now - lastDecisionTick, 1, 15);
                    lastDecisionTick = now;
                    decide(delta);
                    failuresInRow = 0;
                }
                catch (Exception ex)
                {
                    lastDecisionTick = before;
                    PaceLog.HookError("follow cadence", ex);
                    if (++failuresInRow >= MaxFailuresInRow) extraStopped = true;
                }
            }

            // The animal is still on this job's handler's rope, and the handler is still leading.
            private bool LiveRope(Pawn pawn)
            {
                if (pawn?.roping == null) return false;
                Pawn roper = driver.job?.GetTarget(TargetIndex.A).Thing as Pawn;
                return roper != null
                    && pawn.roping.RopedByPawn == roper
                    && roper.jobs?.curDriver is JobDriver_RopeToDestination;
            }

            private static bool Guarded(Pawn pawn)
            {
                // While the pawn is in a full-body busy stance (for example waiting for a gate to
                // open) it cannot move on, so the decision waits for a later tick.
                if (pawn.stances?.FullBodyBusy == true) return true;
                Pawn_PathFollower pather = pawn.pather;
                if (pather == null) return true;
                if (pather.curPathRequest != null) return true;
                return pather.Moving && Mathf.Approximately(pather.nextCellCostLeft, pather.nextCellCostTotal);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // When a led animal falls too far behind, the game makes the handler stand
    // still for a fixed cooldown, aimed at that animal, as it enters the next cell; the handler does
    // not walk until the cooldown is over. At a high multiplier that pause costs far more ground than
    // at normal speed, so for a boosted handler it is divided by the multiplier like a step.
    // Postfix only: the game skips path following while the pawn's whole body is busy, so a cooldown
    // found right after this method ran was set by it. The checks below recognise the game's rope
    // cooldown by its shape: full length, no verb, aiming suppressed, aimed at one of our ropees.
    // ---------------------------------------------------------------------------------------------
    public static class Pawn_PathFollower_TryEnterNextPathCell_Patch
    {
        static void Postfix(Pawn ___pawn)
        {
            try
            {
                if (!PatchHealth.RopeHealthy) return;
                Pawn_RopeTracker roping = ___pawn?.roping;
                if (roping == null || roping.Ropees.Count == 0) return;
                var cooldown = ___pawn.stances?.curStance as Stance_Cooldown;
                if (cooldown == null || cooldown.ticksLeft != 60 || cooldown.verb != null || !cooldown.neverAimWeapon) return;
                var ropee = cooldown.focusTarg.Thing as Pawn;
                if (ropee == null || !roping.Ropees.Contains(ropee)) return;
                if (!BoostGate.AppliesTransition(___pawn)) return;
                cooldown.ticksLeft = BoostGate.Scale(60);
            }
            catch (Exception ex)
            {
                PaceLog.HookError("rope freeze", ex);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // When the handler ties a rope, the animal waits for the same time. Both waits must scale together.
    // At the destination the handler waits in short blocks until all animals have arrived.
    // Scaled when the toil starts: the game loads the toil's default duration into the driver's
    // remaining-tick counter just before the toil's preInitActions run.
    // ---------------------------------------------------------------------------------------------
    public static class JobDriver_RopeToDestination_MakeNewToils_Patch
    {
        static void Postfix(JobDriver_RopeToDestination __instance, ref IEnumerable<Toil> __result)
        {
            try
            {
                if (PatchHealth.RopeHealthy && __result != null) __result = RopeWaits.Wrap(__instance, __result);
            }
            catch (Exception ex)
            {
                PaceLog.HookError("rope waits", ex);
            }
        }
    }

    internal static class RopeWaits
    {
        // The handler whose RopePawn initAction is running right now; scopes the ForceWait prefix to
        // exactly that call.
        public static Pawn AttachingHandler;

        public static IEnumerable<Toil> Wrap(JobDriver driver, IEnumerable<Toil> toils)
        {
            foreach (Toil toil in toils)
            {
                if (toil != null && toil.defaultCompleteMode == ToilCompleteMode.Delay)
                {
                    if (toil.debugName == "RopePawn") AttachRopePawn(driver, toil);
                    else if (toil.debugName == "Wait" && toil.defaultDuration == 60) AttachScaledStart(driver, toil, "destination wait");
                }
                yield return toil;
            }
        }

        // Both halves or neither. The handler's scaled start goes in unarmed, the animal's half is
        // wired, and only then is the scaled start armed; on any failure both are taken back, so the
        // handler's wait is never shortened alone.
        private static void AttachRopePawn(JobDriver driver, Toil toil)
        {
            ScaledStart start = AddScaledStart(driver, toil, "rope attach");
            if (start == null) return;
            Action init = toil.initAction;
            try
            {
                if (init != null)
                {
                    toil.initAction = () =>
                    {
                        Pawn previous = AttachingHandler;
                        AttachingHandler = driver.pawn;
                        try { init(); }
                        finally { AttachingHandler = previous; }
                    };
                }
                start.Armed = true;
            }
            catch (Exception ex)
            {
                start.TakeBack(toil);
                toil.initAction = init;
                PaceLog.HookError("rope attach", ex);
            }
        }

        public static void AttachScaledStart(JobDriver driver, Toil toil, string what)
        {
            ScaledStart start = AddScaledStart(driver, toil, what);
            if (start != null) start.Armed = true;
        }

        // Adds an unarmed scaled start. Null, with the toil left as it was, when adding fails, also when
        // the failure comes after the action was already appended.
        private static ScaledStart AddScaledStart(JobDriver driver, Toil toil, string what)
        {
            var start = new ScaledStart(driver, what);
            try
            {
                toil.AddPreInitAction(start.Run);
                return start;
            }
            catch (Exception ex)
            {
                start.TakeBack(toil);
                PaceLog.HookError(what + " attach", ex);
                return null;
            }
        }

        // The pre-init action that scales the toil's countdown when the toil starts. It does nothing
        // until armed.
        private sealed class ScaledStart
        {
            private readonly JobDriver driver;
            private readonly string what;
            public readonly Action Run;
            public bool Armed;

            public ScaledStart(JobDriver driver, string what)
            {
                this.driver = driver;
                this.what = what;
                Run = Apply;
            }

            private void Apply()
            {
                if (!Armed) return;
                try
                {
                    if (BoostGate.AppliesTransition(driver.pawn))
                        driver.ticksLeftThisToil = BoostGate.Scale(driver.ticksLeftThisToil);
                }
                catch (Exception ex)
                {
                    PaceLog.HookError(what, ex);
                }
            }

            public void TakeBack(Toil toil) => toil.preInitActions?.Remove(Run);
        }
    }

    // The animal's half of the rope attach: right after tying the rope, the toil's start tells the
    // animal to wait, facing the handler, for as long as the tie takes. Only that wait is scaled:
    // the attaching handler is in scope, it is the face target, and the animal is roped by it.
    public static class PawnUtility_ForceWait_Patch
    {
        static void Prefix(Pawn pawn, ref int ticks, Thing faceTarget)
        {
            try
            {
                if (!PatchHealth.RopeHealthy) return;
                Pawn roper = RopeWaits.AttachingHandler;
                if (roper == null) return;
                if (faceTarget != roper || pawn?.roping?.RopedByPawn != roper) return;
                if (!BoostGate.AppliesTransition(roper)) return;
                ticks = BoostGate.Scale(ticks);
            }
            catch (Exception ex)
            {
                PaceLog.HookError("rope attach wait", ex);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Giddy-Up 2 walks the rider to the mount, then
    // TalkToAnimal() -- the job's only Delay toil, BodySize x Wildness x Animals-skill factors, about
    // 160-225 ticks for a horse and several hundred for big or wild mounts -- and mounts in its finish
    // action. Dismounting is instant in every Giddy-Up path; the walks around it are ordinary rider
    // walking and already boosted. Giddy-Up's auto-mount (trips over 120 cells) compares speeds by
    // the MoveSpeed stat and cannot see the boost, so with only walking boosted the talk alone made
    // riding slower than walking.
    // TalkToAnimal builds the toil when the job is set up (and again when a save loads), before the
    // rider has even walked to the mount, so the postfix only appends a pre-init action and the
    // decision is taken when the talk actually starts. Inert when Giddy-Up is not loaded.
    // ---------------------------------------------------------------------------------------------
    public static class GiddyUp_JobDriver_Mount_TalkToAnimal_Patch
    {
        static void Postfix(JobDriver __instance, Toil __result)
        {
            try
            {
                if (!PatchHealth.RequiredHealthy || !PatchHealth.IsHealthy("giddyup")) return;
                if (__instance == null || __result?.defaultCompleteMode != ToilCompleteMode.Delay) return;
                RopeWaits.AttachScaledStart(__instance, __result, "mount talk");
            }
            catch (Exception ex)
            {
                PaceLog.HookError("mount talk", ex);
            }
        }
    }
}
