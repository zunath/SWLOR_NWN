using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// Unit tests of the disguise identity part over <see cref="DisguiseWorld"/>: the identity keys, the active disguise of a player
/// and of a record, and the account name scramble; and the disguise service's identity members, which forward to it.
/// </summary>
[TestFixture]
public class DisguiseIdentityServiceTests
{
    private const uint Owner = DisguiseWorld.Owner;

    private DisguiseWorld _world = null!;
    private DisguiseIdentityService Identity => _world.Identity;

    [SetUp]
    public void SetUp() => _world = new DisguiseWorld();

    [TearDown]
    public void TearDown() => _world.Dispose();

    private PlayerDisguise StoreDisguise(string id, string playerId = DisguiseWorld.OwnerId, bool retired = false, bool scramble = true)
    {
        var disguise = new PlayerDisguise { Id = id, PlayerId = playerId, IsRetired = retired, ScrambleAccountId = scramble };
        _world.Db.With(disguise);
        return disguise;
    }

    private void Wear(string disguiseId) => _world.DbPlayer.ActiveDisguiseId = disguiseId;

    [Test]
    public void The_identity_key_is_the_player_id_until_a_disguise_is_worn()
    {
        Identity.GetIdentityKey(Owner).Should().Be(DisguiseWorld.OwnerId);

        StoreDisguise("mine");
        Wear("mine");

        Identity.GetIdentityKey(Owner).Should().Be(DisguiseService.IdentityKeyPrefix + "mine");
        Identity.BuildIdentityKey("abc").Should().Be("disguise:abc");
    }

    [TestCase("disguise:abc", true)]
    [TestCase("DISGUISE:abc", true)]
    [TestCase("owner-id", false)]
    [TestCase("", false)]
    [TestCase("  ", false)]
    [TestCase(null, false)]
    public void Only_keys_with_the_prefix_are_disguise_identity_keys(string? key, bool expected)
    {
        Identity.IsDisguiseIdentityKey(key!).Should().Be(expected);
    }

    [Test]
    public void The_account_name_is_scrambled_by_the_worn_disguise_or_the_player_setting()
    {
        _world.DbPlayer.Settings.ScrambleAccountName = false;
        Identity.ShouldScrambleAccountName(Owner).Should().BeFalse();
        _world.DbPlayer.Settings.ScrambleAccountName = true;
        Identity.ShouldScrambleAccountName(Owner).Should().BeTrue();

        StoreDisguise("open", scramble: false);
        Wear("open");
        Identity.ShouldScrambleAccountName(Owner).Should().BeFalse("the worn disguise decides");

        Identity.ShouldScrambleAccountName(DisguiseWorld.Staff).Should().BeTrue("a player with no saved record is scrambled");
    }

    [Test]
    public void Only_valid_non_DM_player_characters_have_an_active_disguise()
    {
        StoreDisguise("mine");
        Wear("mine");

        Identity.GetActiveDisguise(Owner)!.Id.Should().Be("mine");
        Identity.GetActiveDisguise(DisguiseWorld.ObjectInvalid).Should().BeNull();
        Identity.GetActiveDisguise(DisguiseWorld.Possessed).Should().BeNull("not a player character");
        Identity.GetActiveDisguise(DisguiseWorld.Dm).Should().BeNull("a DM");
        Identity.GetActiveDisguise(DisguiseWorld.Staff).Should().BeNull("a player with no saved record");
    }

    [Test]
    public void The_active_disguise_of_a_record_must_exist_belong_to_the_player_and_not_be_retired()
    {
        Identity.GetActiveDisguise((Player)null!).Should().BeNull();
        Identity.GetActiveDisguise(new Player("x") { ActiveDisguiseId = "" }).Should().BeNull();
        Identity.GetActiveDisguise(new Player("x") { ActiveDisguiseId = "missing" }).Should().BeNull();

        StoreDisguise("retired", retired: true);
        StoreDisguise("foreign", playerId: "other");
        StoreDisguise("mine");
        Identity.GetActiveDisguise(new Player(DisguiseWorld.OwnerId) { ActiveDisguiseId = "retired" }).Should().BeNull();
        Identity.GetActiveDisguise(new Player(DisguiseWorld.OwnerId) { ActiveDisguiseId = "foreign" }).Should().BeNull();
        Identity.GetActiveDisguise(new Player(DisguiseWorld.OwnerId) { ActiveDisguiseId = "mine" })!.Id.Should().Be("mine");
    }

    [Test]
    public void The_disguise_service_forwards_its_identity_members_to_the_part_and_the_descriptor_to_the_descriptors()
    {
        var worn = new PlayerDisguise { Id = "worn" };
        var record = new Player(DisguiseWorld.OwnerId);
        var identity = ScriptedProxy.Create<IDisguiseIdentityService>(out var identityScript);
        identityScript
            .On("BuildIdentityKey", arguments => "built:" + arguments[0])
            .On("IsDisguiseIdentityKey", arguments => (string)arguments[0]! == "yes")
            .On("GetIdentityKey", _ => "key")
            .On("ShouldScrambleAccountName", _ => false)
            .On("GetActiveDisguise", _ => worn);
        var descriptors = ScriptedProxy.Create<IPlayerDescriptorService>(out var descriptorScript);
        descriptorScript.On("GetDisplayDescriptor", _ => "Hooded");
        var disguises = new DisguiseWorld.BenchDisguises(_world.Db, _world.Cache, _world.Gui, _world.DmPresence, _world.PlayerName,
            _world.PlayerNameOverride, _world.PlayerKnownName, descriptors, identity, _world.Logs);

        disguises.BuildIdentityKey("abc").Should().Be("built:abc");
        disguises.IsDisguiseIdentityKey("yes").Should().BeTrue();
        disguises.GetIdentityKey(Owner).Should().Be("key");
        disguises.ShouldScrambleAccountName(Owner).Should().BeFalse();
        disguises.GetActiveDisguise(Owner).Should().BeSameAs(worn);
        disguises.GetActiveDisguise(record).Should().BeSameAs(worn);
        disguises.GetDisplayDescriptor(Owner).Should().Be("Hooded");

        identityScript.Calls.Select(call => call.Member).Should().Equal(
            "BuildIdentityKey", "IsDisguiseIdentityKey", "GetIdentityKey", "ShouldScrambleAccountName", "GetActiveDisguise", "GetActiveDisguise");
        identityScript.Calls[4].Arguments.Should().Equal(Owner);
        identityScript.Calls[5].Arguments.Should().Equal(record);
        descriptorScript.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Owner);
    }
}
