using FluentAssertions;
using NUnit.Framework;
using static SWLOR.Game.Server.Tests.Service.DMPossessionHarness;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Runs the production XP tome definition against the engine model of DM possession. A creature a DM possesses
/// passes GetIsPC but has no player record, so GiveSkillXP awards it nothing; the tome must refuse it before the
/// confirmation dialog spends the item.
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

            public sealed class ItemBuilder
            {
                public static ValidateItemDelegate Validation;
                public ItemBuilder Create(params string[] resrefs) => this;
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

                public static string Validate(uint user)
                {
                    new TomeItemDefinition().XPTomes();
                    return ItemBuilder.Validation(user, 90u, OBJECT_INVALID, new Location(), 0);
                }

                {{Method("Feature/ItemDefinition/TomeItemDefinition.cs", "XPTomes")}}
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

    [Test]
    public void DMPossessedCreature_IsRefusedBeforeTheTomeIsSpent()
    {
        _harness.Possess(DM, PossessedCreature, DMPossess);

        Validate(PossessedCreature).Should().Be("Only players may use this item.");
        Validate(DM).Should().Be("Only players may use this item.");
    }

    [Test]
    public void Player_MayUseTheTome()
    {
        Validate(Player).Should().BeEmpty();
    }

    private string Validate(uint user) => _harness.Invoke<string>("TomeItemDefinition", "Validate", user);
}
