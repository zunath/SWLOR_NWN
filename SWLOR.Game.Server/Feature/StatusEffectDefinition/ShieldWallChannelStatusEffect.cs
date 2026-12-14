using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Feature.AbilityDefinition.Vibroblade;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>
    /// The channeler's half of Shield Wall. While the channel lasts, the channeler and party members
    /// within <see cref="RadiusMeters"/> carry <see cref="ShieldWallStatusEffect"/>: it is granted on
    /// entering the radius and taken away on leaving it, checked every second, and a ground circle marks
    /// the radius. Creatures inside several walls take only the strongest. Its own icon shows the
    /// channeler how long the channel has left; its stats stay empty, because the channeler takes its
    /// reduction from <see cref="ShieldWallStatusEffect"/> like everyone else.
    /// </summary>
    public sealed class ShieldWallChannelStatusEffect : StatusEffectBase
    {
        public const float RadiusMeters = 5f;
        private const float IndicatorMoveToleranceMeters = 0.5f;

        // Each wall outlasts the channel slightly, so the channel's end, not the wall's own timer,
        // takes it away. The margin only matters if the channeler vanishes without ending its channel.
        private const float CoverGraceSeconds = 2f;

        private readonly HashSet<uint> _covered = new();
        private readonly HashSet<uint> _announced = new();
        private string _indicatorId = string.Empty;
        private Location _indicatorLocation;
        private bool _interrupted;

        public int DamageReductionPercent { get; }

        public override string Name => "Shield Wall Channel";
        public override EffectIconType Icon => EffectIconType.ShieldWallChannelStatusEffect;
        public override bool SendsApplicationMessage => false;
        public override bool SendsWornOffMessage => false;
        public override bool PersistsOnLogout => false;
        public override float Frequency => 1f;

        public ShieldWallChannelStatusEffect() : this(20)
        {
        }

        public ShieldWallChannelStatusEffect(int damageReductionPercent)
        {
            DamageReductionPercent = damageReductionPercent;
        }

        public override IStatusEffect Clone()
        {
            return new ShieldWallChannelStatusEffect(DamageReductionPercent);
        }

        /// <summary>
        /// Ends the channeler's Shield Wall early, releasing everyone it covers without a worn-off notice.
        /// </summary>
        public static void Interrupt(uint channeler)
        {
            var channel = StatusEffect.GetStatusEffect<ShieldWallChannelStatusEffect>(channeler);
            if (channel == null)
                return;

            channel._interrupted = true;
            StatusEffect.RemoveStatusEffect(channeler, typeof(ShieldWallChannelStatusEffect), false);
        }

        protected override void Apply(uint creature, int durationTicks)
        {
            ShowIndicator(creature);
            Pulse(creature);
        }

        protected override void Tick(uint creature)
        {
            // The last tick of the channel is followed by Remove, which releases everyone it covers.
            if (IsFlaggedForRemoval)
                return;

            // Channelers stand still, but a pushed or pulled one takes its circle along.
            if (GetAreaFromLocation(_indicatorLocation) != GetArea(creature) ||
                GetDistanceBetweenLocations(GetLocation(creature), _indicatorLocation) > IndicatorMoveToleranceMeters)
            {
                ShowIndicator(creature);
            }

            Pulse(creature);
        }

        protected override void Remove(uint creature)
        {
            CancelIndicator();

            // A channel that runs out tells everyone their wall is gone, as an expiring buff would, whether
            // its last tick or its native timer ended it. An interrupted channel already announced the
            // interruption.
            var sendsWornOffMessage = !_interrupted;
            foreach (var recipient in _covered.ToList())
                Reconcile(creature, recipient, includeSelf: false, sendsWornOffMessage);

            StatusEffect.RemoveStatusEffectFromAllTargetsBySource(typeof(ShieldWallStatusEffect), creature, sendsWornOffMessage);
            _covered.Clear();
        }

        private void Pulse(uint channeler)
        {
            var inRange = AbilityTargeting
                .GetFriendlyTargetsNearLocation(channeler, GetLocation(channeler), RadiusMeters)
                .ToHashSet();

            // Leaving the radius is silent: the icon disappears and the circle shows where the wall stands.
            foreach (var recipient in inRange.Union(_covered).ToList())
                Reconcile(channeler, recipient, includeSelf: true, sendsWornOffMessage: false);

            // Everyone holding this wall stays on the list, so the next pulse notices when they leave.
            _covered.RemoveWhere(recipient => StatusEffect.GetStatusEffect<ShieldWallStatusEffect>(recipient)?.Source != channeler);
        }

        /// <summary>
        /// Gives the recipient the strongest wall whose radius holds it, or takes its wall away when none does.
        /// </summary>
        private void Reconcile(uint channeler, uint recipient, bool includeSelf, bool sendsWornOffMessage)
        {
            if (!GetIsObjectValid(recipient))
                return;

            var current = StatusEffect.GetStatusEffect<ShieldWallStatusEffect>(recipient);
            var channels = GetCoveringChannels(channeler, recipient, includeSelf);
            var selected = ShieldWallCoverPolicy.SelectCover(
                channels.Select(entry => (entry.Channeler, entry.Channel.DamageReductionPercent)).ToList(),
                current?.Source ?? OBJECT_INVALID);

            if (selected < 0)
            {
                if (current != null)
                    StatusEffect.RemoveStatusEffect(recipient, typeof(ShieldWallStatusEffect), current.Source, sendsWornOffMessage);

                return;
            }

            var (coveringChanneler, coveringChannel) = channels[selected];
            if (current != null &&
                current.Source == coveringChanneler &&
                current.DamageReductionPercent == coveringChannel.DamageReductionPercent)
            {
                return;
            }

            coveringChannel.Cover(coveringChanneler, recipient, current == null);
        }

        private void Cover(uint channeler, uint recipient, bool isNewlyCovered)
        {
            var remainingSeconds = GetRemainingDurationSeconds(DateTime.UtcNow);
            if (remainingSeconds <= 0f)
                return;

            var applied = StatusEffect.ApplyStatusEffect(
                channeler,
                recipient,
                new ShieldWallStatusEffect(DamageReductionPercent)
                {
                    OriginatingAbility = OriginatingAbility,
                    AnnouncesApplication = !_announced.Contains(recipient)
                },
                remainingSeconds + CoverGraceSeconds);

            if (!applied)
                return;

            _covered.Add(recipient);
            _announced.Add(recipient);
            if (isNewlyCovered)
                PlayCoverVisualEffect(recipient);
        }

        /// <summary>
        /// Finds the Shield Wall channels whose radius holds the recipient: its own and those of party
        /// members within range. The radius is symmetric, so searching around the recipient finds them.
        /// </summary>
        private List<(uint Channeler, ShieldWallChannelStatusEffect Channel)> GetCoveringChannels(
            uint channeler,
            uint recipient,
            bool includeSelf)
        {
            var channels = new List<(uint, ShieldWallChannelStatusEffect)>();
            if (GetIsDead(recipient) || GetCurrentHitPoints(recipient) <= 0)
                return channels;

            void AddChannel(uint creature)
            {
                // This channel is not tracked yet while its first pulse runs, and no longer counts once it ends.
                var channel = creature == channeler
                    ? includeSelf ? this : null
                    : StatusEffect.GetStatusEffect<ShieldWallChannelStatusEffect>(creature);
                if (channel != null && !channel.IsFlaggedForRemoval)
                    channels.Add((creature, channel));
            }

            AddChannel(recipient);
            foreach (var creature in ObjectSnapshot.InShape(Shape.Sphere, RadiusMeters, GetLocation(recipient), true))
            {
                if (creature != recipient && Party.IsInParty(creature, recipient))
                    AddChannel(creature);
            }

            return channels;
        }

        private void PlayCoverVisualEffect(uint recipient)
        {
            var visualEffect = OriginatingAbility?.SuccessfulImpactVisualEffect ?? VisualEffect.None;
            if (visualEffect == VisualEffect.None)
                return;

            // A hidden creature sees its own feedback without marking its position for anyone else.
            if (Stealth.IsConcealed(recipient))
            {
                Ability.ShowVisualEffectToPlayer(recipient, recipient, visualEffect);
                return;
            }

            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(visualEffect), recipient);
        }

        private void ShowIndicator(uint channeler)
        {
            CancelIndicator();

            _indicatorLocation = GetLocation(channeler);
            var remainingSeconds = GetRemainingDurationSeconds(DateTime.UtcNow);
            if (remainingSeconds <= 0f)
                return;

            _indicatorId = AbilityAreaEffects.CreatePersistentSphereIndicator(
                channeler,
                _indicatorLocation,
                RadiusMeters,
                remainingSeconds,
                false);
        }

        private void CancelIndicator()
        {
            if (string.IsNullOrWhiteSpace(_indicatorId))
                return;

            Telegraph.CancelTelegraph(_indicatorId);
            _indicatorId = string.Empty;
        }
    }
}
