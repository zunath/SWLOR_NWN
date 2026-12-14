using FluentAssertions;
using NUnit.Framework;
using static SWLOR.Game.Server.Tests.Service.DMPossessionHarness;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Runs the production tome definitions against the engine model of DM possession. A creature a DM possesses
/// passes GetIsPC but has no player record, so XP and refund tokens would be awarded to nothing; each tome must
/// refuse it before the item is spent.
/// </summary>
public class XPTomeDMPossessionTests
{
    private const uint DM = 1;
    private const uint PossessedCreature = 2;
    private const uint Player = 3;
    private const uint Tome = 90;

    private DMPossessionHarness _harness = null!;

    [OneTimeSetUp]
    public void CompileProductionXPTome()
    {
        _harness = Compile($$"""
            public sealed class Location { }
            public delegate string ValidateItemDelegate(uint user, uint item, uint target, Location location, int itemPropertyIndex);
            public delegate void ApplyItemEffectsDelegate(uint user, uint item, uint target, Location location, int itemPropertyIndex);

            public enum CurrencyType { PerkRefundToken, StatRefundToken }
            public static class Currency
            {
                public static int GetCurrency(uint player, CurrencyType type) => 0;
                public static void GiveCurrency(uint player, CurrencyType type, int amount) { }
            }
            public sealed class PerkResetAcquiredRefreshEvent { }
            public static class Gui { public static void PublishRefreshEvent(uint player, object payload) { } }

            public sealed class ItemBuilder
            {
                public static ValidateItemDelegate Validation;
                public ItemBuilder Create(params string[] resrefs) => this;
                public ItemBuilder Delay(float seconds) => this;
                public ItemBuilder ValidationAction(ValidateItemDelegate action) { Validation = action; return this; }
                public ItemBuilder ApplyAction(ApplyItemEffectsDelegate action) => this;
            }

            public sealed class XPTomeDialog { }
            public static class ConversationMenu { public static void Start(uint player, uint talkTo, string dialog) { } }

            public sealed class TomeItemDefinition
            {
                private readonly ItemBuilder _builder = new();
                private static void SetLocalObject(uint obj, string name, uint value) { }
                private static void AssignCommand(uint obj, Action action) { }
                private static void ClearAllActions() { }
                private static void SendMessageToPC(uint player, string message) { }
                private static void DestroyObject(uint obj, float delay = 0f) { }

                public static string Validate(string tome, uint user)
                {
                    var definition = new TomeItemDefinition();
                    if (tome == "XP") definition.XPTomes();
                    else if (tome == "PerkRefund") definition.PerkRefundTome();
                    else definition.StatRefundTome();
                    return ItemBuilder.Validation(user, 90u, OBJECT_INVALID, new Location(), 0);
                }

                {{Method("Feature/ItemDefinition/TomeItemDefinition.cs", "XPTomes")}}
                {{Method("Feature/ItemDefinition/TomeItemDefinition.cs", "PerkRefundTome")}}
                {{Method("Feature/ItemDefinition/TomeItemDefinition.cs", "StatRefundTome")}}
            }
            """);
    }

    [SetUp]
    public void Reset()
    {
        _harness.Reset();
        _harness.AddPlayer(DM, isDM: true);
        _harness.AddPlayer(Player);
    }

    [TestCase("XP")]
    [TestCase("PerkRefund")]
    [TestCase("StatRefund")]
    public void DMPossessedCreature_IsRefusedBeforeTheTomeIsSpent(string tome)
    {
        _harness.Possess(DM, PossessedCreature, DMPossess);

        Validate(tome, PossessedCreature).Should().Be("Only players may use this item.");
        Validate(tome, DM).Should().Be("Only players may use this item.");
    }

    [TestCase("XP")]
    [TestCase("PerkRefund")]
    [TestCase("StatRefund")]
    public void Player_MayUseTheTome(string tome)
    {
        Validate(tome, Player).Should().BeEmpty();
    }

    private string Validate(string tome, uint user) => _harness.Invoke<string>("TomeItemDefinition", "Validate", tome, user);
}
