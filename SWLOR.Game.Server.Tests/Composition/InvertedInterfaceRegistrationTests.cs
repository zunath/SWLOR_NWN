using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Economy;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.World;

namespace SWLOR.Game.Server.Tests.Composition;

/// <summary>
/// The interfaces a lower domain owns and a higher service implements: the container hands the lower service the
/// same instance the higher service's own interface gives, so a state the service keeps is not split across two objects.
/// </summary>
[TestFixture]
public class InvertedInterfaceRegistrationTests
{
    private static readonly (Type Lower, Type Service)[] Pairs =
    {
        (typeof(IAreaLookup), typeof(IAreaService)),
        (typeof(IHeadScaleAppearance), typeof(IHelmetModelRendererService)),
        (typeof(ICityUpgradeLookup), typeof(IPropertyCityGovernanceService)),
        (typeof(IQuestAdvancer), typeof(IQuestService)),
        (typeof(IConcealmentQuery), typeof(IStealthConcealmentService)),
        (typeof(ICurrencyBalance), typeof(ICurrencyService)),
        (typeof(IPlayerListRefresh), typeof(IPlayerNameListRefreshService)),
        (typeof(IPropertyIdLookup), typeof(IPropertyService)),
        (typeof(IDMActorResolver), typeof(IDMPresenceService)),
        (typeof(IDMWindowPresence), typeof(IDMPresenceControlService)),
        (typeof(IEspionageEnmityQuery), typeof(IEnmityService)),
        (typeof(IEspionageStealthQuery), typeof(IStealthEspionageQueryService)),
        (typeof(IRecastDelays), typeof(IRecastService)),
        (typeof(IBeastCorpseInfo), typeof(IBeastMasteryService)),
        (typeof(IAIProfileDescription), typeof(IAIService)),
        (typeof(IDMSpawnPreparation), typeof(ISpawnObjectService)),
        (typeof(ICombatLeash), typeof(IAIService)),
        (typeof(ICompanionTargetQuery), typeof(ICompanionTargetAuthorityService)),
        (typeof(IDisplayNameLookup), typeof(IPlayerNameService)),
        (typeof(IPortraitTellGuard), typeof(IChatPortraitTellsService)),
        (typeof(IFeatHotBar), typeof(IQuickCastService)),
        (typeof(IStatDrivenTrackerRefresh), typeof(ICombatService)),
        (typeof(IRecastDelayDisplay), typeof(IAbilityCooldownVisualService)),
        (typeof(IMimicryResistanceQuery), typeof(IMimicryService)),
        (typeof(IItemCacheInfo), typeof(IItemDisplayService)),
        (typeof(ITwinPistolPairRules), typeof(ITwinPistolEquipmentService)),
        (typeof(ICraftWindowQuery), typeof(ICraftMinigameRoutingService)),
    };

    private static ContainerHost Build()
    {
        var host = new ContainerHost();
        CompositionRoot.Build(host);
        return host;
    }

    [TestCaseSource(nameof(Pairs))]
    public void The_lower_interface_is_the_instance_of_the_service((Type Lower, Type Service) pair)
    {
        var host = Build();

        pair.Service.Should().BeAssignableTo(pair.Lower, "the service's interface extends the one the lower domain owns");
        host.Provider.GetRequiredService(pair.Lower).Should().BeSameAs(host.Provider.GetRequiredService(pair.Service));
    }

    [Test]
    public void The_space_mode_query_is_answered_by_one_instance_for_every_reader()
    {
        var host = Build();

        host.Provider.GetRequiredService<ISpaceModeQuery>().Should().BeSameAs(host.Provider.GetRequiredService<ISpaceModeQuery>());
    }

    [Test]
    public void The_adapter_in_Creatures_answers_the_item_cache_interface()
    {
        var host = Build();

        host.Provider.GetRequiredService<IItemCacheInfo>().Should().BeOfType<ItemDisplayService>();
    }

    [Test]
    public void The_achievement_notification_is_drawn_by_the_UI_domain()
    {
        var host = Build();

        host.Provider.GetRequiredService<IAchievementNotification>().Should().BeOfType<AchievementNotificationWindow>();
    }
}
