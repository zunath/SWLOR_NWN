using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.World
{
    /// <summary>The game-engine side of a bite and its fight. The rules it carries out are in <see cref="FishingFightLifecycle"/>.</summary>
    public sealed class NwnFishingFightWorld : IFishingFightWorld
    {
        private readonly IActivityService _activity;
        private readonly IGuiService _gui;
        private readonly IMessagingService _messaging;
        private readonly INamedAnimationService _namedAnimation;
        private readonly ISkillXPService _skillXP;

        /// <summary>The world <see cref="FishingFightsService"/> builds with the services it takes.</summary>
        public NwnFishingFightWorld(
            IActivityService activity,
            IGuiService gui,
            IMessagingService messaging,
            INamedAnimationService namedAnimation,
            ISkillXPService skillXP)
        {
            _activity = activity;
            _gui = gui;
            _messaging = messaging;
            _namedAnimation = namedAnimation;
            _skillXP = skillXP;
        }

        public void SetRemainingBait(uint rod, int remaining)
        {
            SetLocalInt(rod, Domain.World.FishingService.RemainingBaitVariable, remaining);
        }

        public void SetFishingPointAttempts(uint fishingPoint, int remaining)
        {
            SetLocalInt(fishingPoint, Domain.World.FishingService.FishingPointRemainingAttemptsVariable, remaining);
        }

        public void ExhaustFishingPoint(uint fishingPoint)
        {
            // DestroyObject bypasses the OnDeath event, and removes the object so we can't send events.
            // Use EffectDeath to ensure that we trigger death processing.
            SetPlotFlag(fishingPoint, false);
            ApplyEffectToObject(DurationType.Instant, EffectDeath(), fishingPoint);

            _messaging.SendMessageNearbyToPlayers(fishingPoint, "The fishing point has been exhausted.");
        }

        public void GiveAgricultureXp(uint player, int xp)
        {
            _skillXP.GiveSkillXP(player, SkillType.Agriculture, xp, false, false);
        }

        public void Message(uint player, string text)
        {
            SendMessageToPC(player, text);
        }

        public void PlayAnimation(uint player, AnimationClip clip)
        {
            if (GetIsObjectValid(player) && !GetIsDead(player))
                _namedAnimation.Play(player, clip);
        }

        public void CreateFish(uint player, string resref)
        {
            CreateItemOnObject(resref, player);
        }

        public void BeginFight(uint player)
        {
            _activity.SetBusy(player, ActivityStatusType.Fishing);
        }

        public void EndFight(uint player)
        {
            // A replacement activity may already own the player's busy state.
            if (GetIsObjectValid(player) && _activity.GetBusyType(player) == ActivityStatusType.Fishing)
                _activity.ClearBusy(player);
        }

        public bool OpenWindow(uint player, FishingFight fight)
        {
            // The result screen of the last fight may still be open.
            if (_gui.IsWindowOpen(player, GuiWindowType.Line))
                _gui.ClosePlayerWindow(player, GuiWindowType.Line);

            _gui.TogglePlayerWindow(player, GuiWindowType.Line, new LinePayload(fight));
            return _gui.IsWindowOpen(player, GuiWindowType.Line);
        }

        public void CloseWindow(uint player)
        {
            if (_gui.IsWindowOpen(player, GuiWindowType.Line))
                _gui.ClosePlayerWindow(player, GuiWindowType.Line);
        }

        public FishingPlayerState GetPlayerState(uint player)
        {
            if (!GetIsObjectValid(player))
                return default;

            return new FishingPlayerState(
                true,
                GetIsDead(player),
                GetIsInCombat(player),
                GetPosition(player),
                _gui.IsWindowOpen(player, GuiWindowType.Line),
                GetItemInSlot(InventorySlot.RightHand, player),
                _activity.GetBusyType(player) == ActivityStatusType.Fishing);
        }

        public DateTime UtcNow => DateTime.UtcNow;

        public void Schedule(float seconds, Action action)
        {
            AssignCommand(GetModule(), () => DelayCommand(seconds, action));
        }
    }
}
