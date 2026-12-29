using Microsoft.Extensions.DependencyInjection;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.NativeSinks;

namespace SWLOR.Game.Server.Composition
{
    /// <summary>
    /// The native hook sinks the container builds, one per hook file, and the <see cref="NativeSinkSet"/> built from them.
    /// Each sink is registered by its contract interface; the set is a singleton of the container, so every container
    /// (the server's, the validation build, a reload candidate's) has a set of its own. The three sinks that keep state
    /// take a hook class of <c>Native/</c> (<see cref="VitalityHitPointsHook"/>, <see cref="StaleDriveAfterJumpHook"/>,
    /// <see cref="PlayerSlotAssignmentHook"/>), registered as itself and built once per container, which holds that state.
    /// A sink's or a hook class's constructor only creates its own empty state and calls no engine function, so building
    /// the set at the container build is safe on any thread.
    /// <see cref="ServerBootstrapper"/> binds the set in its <c>BindNativeSinks</c> step (<see cref="INativeSinkBinding"/>), on
    /// the native entry through the process's own hook table and on the host entry through the host's.
    /// </summary>
    internal static class NativeSinkRegistrations
    {
        internal static void Register(IServiceCollection services)
        {
            RegisterHooks(services);
            services.AddSingleton<PlayerSlotAssignmentHook>();
            services.AddSingleton<StaleDriveAfterJumpHook>();
            services.AddSingleton<VitalityHitPointsHook>();
            RegisterInstallClasses(services);
            services.AddSingleton<IChatPortraitSpeakersSink, ChatPortraitSpeakersSink>();
            services.AddSingleton<IClientJsonUtf8GuardSink, ClientJsonUtf8GuardSink>();
            services.AddSingleton<ICombatRecorderEffectHooksSink, CombatRecorderEffectHooksSink>();
            services.AddSingleton<IGetDamageRollSink, GetDamageRollSink>();
            services.AddSingleton<ILegacyItemPropertiesSink, LegacyItemPropertiesSink>();
            services.AddSingleton<INeckAppearanceSerializationSink, NeckAppearanceSerializationSink>();
            services.AddSingleton<IOnAIActionAttackObjectSink, OnAIActionAttackObjectSink>();
            services.AddSingleton<IPlayerCreationSink, PlayerCreationSink>();
            services.AddSingleton<IPlayerFileCheckpointSink, PlayerFileCheckpointSink>();
            services.AddSingleton<IPlayerListNamePrivacySink, PlayerListNamePrivacySink>();
            services.AddSingleton<IPlayerSlotAssignmentSink, PlayerSlotAssignmentSink>();
            services.AddSingleton<IProgFxCoatEffectHooksSink, ProgFxCoatEffectHooksSink>();
            services.AddSingleton<IQuickbarFeatLoadingSink, QuickbarFeatLoadingSink>();
            services.AddSingleton<IResolveAttackRollSink, ResolveAttackRollSink>();
            services.AddSingleton<ISavedPlayerInventorySink, SavedPlayerInventorySink>();
            services.AddSingleton<IStaleDriveAfterJumpSink, StaleDriveAfterJumpSink>();
            services.AddSingleton<IVitalityHitPointsSink, VitalityHitPointsSink>();
            services.AddSingleton<IWeaponAttackAnimationSink, WeaponAttackAnimationSink>();
            services.AddSingleton(provider => new NativeSinkSet(
                provider.GetRequiredService<IChatPortraitSpeakersSink>(),
                provider.GetRequiredService<IClientJsonUtf8GuardSink>(),
                provider.GetRequiredService<ICombatRecorderEffectHooksSink>(),
                provider.GetRequiredService<IGetDamageRollSink>(),
                provider.GetRequiredService<ILegacyItemPropertiesSink>(),
                provider.GetRequiredService<INeckAppearanceSerializationSink>(),
                provider.GetRequiredService<IOnAIActionAttackObjectSink>(),
                provider.GetRequiredService<IPlayerCreationSink>(),
                provider.GetRequiredService<IPlayerFileCheckpointSink>(),
                provider.GetRequiredService<IPlayerListNamePrivacySink>(),
                provider.GetRequiredService<IPlayerSlotAssignmentSink>(),
                provider.GetRequiredService<IProgFxCoatEffectHooksSink>(),
                provider.GetRequiredService<IQuickbarFeatLoadingSink>(),
                provider.GetRequiredService<IResolveAttackRollSink>(),
                provider.GetRequiredService<ISavedPlayerInventorySink>(),
                provider.GetRequiredService<IStaleDriveAfterJumpSink>(),
                provider.GetRequiredService<IVitalityHitPointsSink>(),
                provider.GetRequiredService<IWeaponAttackAnimationSink>()));
        }

        /// <summary>
        /// The install classes of <c>Native/</c> (D16 of the static helpers map), each registered as itself and built once per
        /// container with the container's <see cref="IHookControl"/>. Their <c>[NWNEventHandler]</c> install runs on that
        /// singleton, so each generation enables its hooks through its own control. Two installs are called instead of
        /// handled: <see cref="CombatRecorderEffectHooks"/> by the combat recorder, which takes it through its constructor, and
        /// <see cref="LegacyItemProperties"/> by the module preload through <c>GameServices.LegacyItemProperties</c>. Like a
        /// sink, a constructor only keeps what it was given.
        /// </summary>
        private static void RegisterInstallClasses(IServiceCollection services)
        {
            services.AddSingleton<ChatPortraitSpeakers>();
            services.AddSingleton<ClientJsonUtf8Guard>();
            services.AddSingleton<CombatRecorderEffectHooks>();
            services.AddSingleton<GetDamageRoll>();
            services.AddSingleton<LegacyItemProperties>();
            services.AddSingleton<NeckAppearanceSerialization>();
            services.AddSingleton<OnAIActionAttackObject>();
            services.AddSingleton<PlayerCreation>();
            services.AddSingleton<PlayerFileCheckpoint>();
            services.AddSingleton<PlayerListNamePrivacy>();
            services.AddSingleton<PlayerSlotAssignment>();
            services.AddSingleton<ProgFxCoatEffectHooks>();
            services.AddSingleton<QuickbarFeatLoading>();
            services.AddSingleton<ResolveAttackRoll>();
            services.AddSingleton<SavedPlayerInventory>();
            services.AddSingleton<StaleDriveAfterJump>();
            services.AddSingleton<VitalityHitPoints>();
            services.AddSingleton<WeaponAttackAnimation>();
        }

        /// <summary>
        /// The hook classes of the domains that own the behavior (<c>Domain/&lt;Domain&gt;/*Hook.cs</c>), each built with the
        /// services it reads and taken by its sink through the interface. Like a sink, a hook's constructor only keeps what it
        /// was given.
        /// </summary>
        private static void RegisterHooks(IServiceCollection services)
        {
            services.AddSingleton<IChatPortraitSpeakersHook, ChatPortraitSpeakersHook>();
            services.AddSingleton<IClientJsonUtf8GuardHook, ClientJsonUtf8GuardHook>();
            services.AddSingleton<INeckAppearanceSerializationHook, NeckAppearanceSerializationHook>();
            services.AddSingleton<IPlayerCreationHook, PlayerCreationHook>();
            services.AddSingleton<IPlayerFileCheckpointHook, PlayerFileCheckpointHook>();
            services.AddSingleton<IProgFxCoatEffectHook, ProgFxCoatEffectHook>();
            services.AddSingleton<IQuickbarFeatLoadingHook, QuickbarFeatLoadingHook>();
        }
    }
}
