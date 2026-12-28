using System;
using System.Threading;
using RimWorld;
using Verse;

namespace OOCSpeedBoost
{
    public class OOCGameComponent : GameComponent
    {
        public BoostDisableSource disableSource = BoostDisableSource.None;

        private readonly Game game;
        private BoostDriver driver;
        private int notificationQueued;

        public OOCGameComponent(Game game)
        {
            this.game = game;
        }

        public override void ExposeData()
        {
            try
            {
                base.ExposeData();
                BoostDisableSource saved = disableSource;
                Scribe_Values.Look(ref saved, "disableSource", BoostDisableSource.None);
                if (saved != disableSource) disableSource = saved;
            }
            catch (Exception ex)
            {
                PaceLog.HookError("save data", ex);
            }
        }

        // Updates during loading have no driver. Map ids can be reused by the next game.
        public override void FinalizeInit()
        {
            try
            {
                driver = null;
                base.FinalizeInit();
                driver = new BoostDriver(game, this);
                driver.Initialize();
            }
            catch (Exception ex)
            {
                PaceLog.HookError("game initialization", ex);
            }
        }

        public override void StartedNewGame() => NotifyIfButtonMissing();
        public override void LoadedGame() => NotifyIfButtonMissing();

        private void NotifyIfButtonMissing()
        {
            try
            {
                if (PatchHealth.IsHealthy("toggle") || Interlocked.Exchange(ref notificationQueued, 1) != 0) return;
                LongEventHandler.ExecuteWhenFinished(ShowStartupMessage);
            }
            catch (Exception ex)
            {
                PaceLog.HookError("queuing startup message", ex);
            }
        }

        private void ShowStartupMessage()
        {
            try
            {
                if (!ReferenceEquals(game, Current.Game)) return;
                string message = PatchHealth.RequiredHealthy
                    ? "PeacetimePace.Message.ButtonMissing".Translate().Resolve()
                    : "PeacetimePace.Reason.PatchInactive".Translate().Resolve();
                Messages.Message(message, MessageTypeDefOf.CautionInput, false);
            }
            catch (Exception ex)
            {
                PaceLog.HookError("startup message", ex);
            }
        }

        public override void GameComponentTick() => driver?.Tick();
        public override void GameComponentUpdate() => driver?.Update();
    }
}
