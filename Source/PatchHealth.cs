using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace OOCSpeedBoost
{
    public static class PatchHealth
    {
        // Resolve signature types separately so a removed game type only affects its own target.
        private static readonly Hook movement = new("movement",
            new Target(typeof(MoveCostHook), "Verse.AI.Pawn_PathFollower", "CostToMoveIntoCell",
                () => (typeof(float), [typeof(IntVec3)])));
        private static readonly Hook driver = new("driver",
            new Target(typeof(BeforeTickHook), "Verse.TickManager", "DoSingleTick", () => (typeof(void), [])));
        private static readonly Hook toggle = new("toggle",
            new Target(typeof(PlaySettingsButtonHook), "RimWorld.PlaySettings", "DoPlaySettingsGlobalControls",
                () => (typeof(void), [typeof(WidgetRow), typeof(bool)])));
        private static readonly Hook hotkey = new("hotkey",
            new Target(typeof(GuiRootHook), "Verse.UIRoot", "UIRootOnGUI", () => (typeof(void), [])));
        private static readonly Hook rope = new("rope",
            new Target(typeof(JobDriver_FollowRoper_MakeNewToils_Patch), "Verse.AI.JobDriver_FollowRoper", "MakeNewToils",
                () => (typeof(IEnumerable<Toil>), [])),
            new Target(typeof(Pawn_PathFollower_TryEnterNextPathCell_Patch), "Verse.AI.Pawn_PathFollower", "TryEnterNextPathCell",
                () => (typeof(void), [])),
            new Target(typeof(JobDriver_RopeToDestination_MakeNewToils_Patch), "RimWorld.JobDriver_RopeToDestination", "MakeNewToils",
                () => (typeof(IEnumerable<Toil>), [])),
            new Target(typeof(PawnUtility_ForceWait_Patch), "RimWorld.PawnUtility", "ForceWait",
                () => (typeof(void), [typeof(Pawn), typeof(int), typeof(Thing), typeof(bool), typeof(bool)]), isStatic: true));
        private static readonly Hook giddyup = new("giddyup",
            new Target(typeof(GiddyUp_JobDriver_Mount_TalkToAnimal_Patch), "GiddyUp.Jobs.JobDriver_Mount", "TalkToAnimal",
                () => (typeof(Toil), [])));

        private static readonly Hook[] hooks = { movement, driver, toggle, hotkey, rope, giddyup };
        private static bool finished;
        internal static string Summary { get; private set; }

        internal static bool RequiredHealthy => finished && movement.Verified && driver.Verified;
        internal static bool RopeHealthy => RequiredHealthy && rope.Verified;

        private sealed class Hook(string id, params Target[] targets)
        {
            internal readonly string Id = id;
            internal readonly Target[] Targets = targets;
            internal bool Verified;
        }

        private sealed class Target(Type patchClass, string typeName, string name,
            Func<(Type returns, Type[] args)> signature, bool isStatic = false)
        {
            internal MethodInfo Resolve(bool external, out MethodInfo patch, out string problem)
            {
                Type type = external ? GenTypes.GetTypeInAnyAssembly(typeName) : typeof(Game).Assembly.GetType(typeName);
                if (type?.FullName != typeName) type = null;
                const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                patch = patchClass.GetMethod("Prefix", flags) ?? patchClass.GetMethod("Postfix", flags)
                    ?? throw new MissingMethodException(patchClass.FullName, "Prefix or Postfix");
                (Type returns, Type[] args) = signature();
                return PatchTargets.Find(type, name, returns, isStatic, args, patch, out problem);
            }

            internal void Apply(Harmony harmony, bool external)
            {
                try
                {
                    MethodInfo original = Resolve(external, out MethodInfo patch, out string problem);
                    if (original == null)
                    {
                        PaceLog.Warning($"{typeName}.{name} skipped. {problem}.");
                        return;
                    }
                    if (patch.Name == "Prefix") harmony.Patch(original, prefix: new HarmonyMethod(patch));
                    else harmony.Patch(original, postfix: new HarmonyMethod(patch));
                }
                catch (Exception ex)
                {
                    PaceLog.Error($"{typeName}.{name} could not be patched. {PaceLog.Describe(ex)}");
                }
            }
        }

        public static bool IsHealthy(string hookId)
        {
            if (!finished) return false;
            foreach (Hook hook in hooks)
                if (hook.Id == hookId) return hook.Verified;
            return false;
        }

        // Other mods can inspect the live patches independently of the result recorded at startup.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool Verify(string hookId)
        {
            foreach (Hook hook in hooks)
            {
                if (hook.Id != hookId) continue;
                foreach (Target target in hook.Targets)
                {
                    MethodInfo original = target.Resolve(hook == giddyup, out MethodInfo patch, out _);
                    if (original == null) return false;
                    Patches info = Harmony.GetPatchInfo(original);
                    var patches = patch.Name == "Prefix" ? info?.Prefixes : info?.Postfixes;
                    if (patches == null || !patches.Any(p => p?.owner == PeacetimePaceStartup.HarmonyId && p.PatchMethod == patch))
                        return false;
                }
                return true;
            }
            return false;
        }

        internal static void Install(Harmony harmony)
        {
            var states = new List<string>();
            foreach (Hook hook in hooks)
            {
                try
                {
                    if (hook == giddyup && ModLister.GetActiveModWithIdentifier("memegoddess.giddyup", ignorePostfix: true) == null)
                        continue;
                    if (harmony != null)
                        foreach (Target target in hook.Targets) target.Apply(harmony, hook == giddyup);
                    hook.Verified = Verify(hook.Id);
                }
                catch (Exception ex)
                {
                    PaceLog.Error($"Could not check {hook.Id}. {PaceLog.Describe(ex)}");
                }
                states.Add(hook.Id + (hook.Verified ? " healthy" : " failed"));
            }

            // Logging can call back into the mod. Publish all results together when startup returns.
            Summary = string.Join(", ", states);
            PaceLog.Detail($"settings {(BoostGate.Settings != null ? "found" : "missing")}, {Summary}");
            finished = true;
        }
    }
}
