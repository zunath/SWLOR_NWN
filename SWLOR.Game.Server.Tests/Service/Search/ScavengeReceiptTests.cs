using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.ScavengeService;

namespace SWLOR.Game.Server.Tests.Service.Search;

public class ScavengeReceiptTests
{
    private const string Scrap = "scrap_metal";
    private Player _player;
    private string _saved;
    private string _file;

    [SetUp]
    public void SetUp()
    {
        _player = new Player(Guid.NewGuid().ToString());
        _file = null;
        _saved = null;
    }

    [TearDown]
    public void TearDown() => ScavengeReceipt.Load(_player.Id, null);

    private void Save(Player character) => _saved = JsonConvert.SerializeObject(character);
    private void Export() => _file = ScavengeReceipt.ForExport(_player.Id);

    private void Login()
    {
        _player = JsonConvert.DeserializeObject<Player>(_saved)!;
        ScavengeReceipt.Load(_player.Id, _file);
    }

    [TestCase(Scrap, 1, false)]
    [TestCase(ScavengeLoot.GoldResref, 20, false)]
    [TestCase(ScavengeLoot.GoldResref, 20, true)]
    public void FailedFinalSaveCannotPayTwiceEvenIfRedisAcceptedTheWrite(string resref, int quantity, bool accepted)
    {
        var find = new ScavengeFind(resref, quantity, false);
        _player.ScavengeFindsAwaitingRoom[resref] = quantity;
        var granted = 0;
        var writes = 0;
        void SaveWithFault(Player row)
        {
            if (++writes == 1 || accepted)
                Save(row);
            if (writes == 2)
                throw new IOException();
        }

        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player, (_, amount) => granted += amount,
            SaveWithFault, Export, find));
        granted.Should().Be(quantity);
        _file.Should().NotBeNullOrEmpty();
        _player.ScavengeReturnId.Should().NotBeNullOrEmpty();
        Login();
        for (var retry = 0; retry < 2; retry++)
            ScavengeReturn.ReturnFinds(_player, (_, _) => throw new AssertionException("paid twice"), Save, Export);

        _player.ScavengeFindsAwaitingRoom.Should().BeEmpty();
        _player.ScavengeReturnId.Should().BeNull();
        ScavengeReceipt.ForExport(_player.Id).Should().BeNull();
    }

    [Test]
    public void FailedClaimDoesNotGrantOrLoseTheWaitingFind()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Save(_player);
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player,
            (_, _) => throw new AssertionException("paid before saving"), _ => throw new IOException(), Export,
            new ScavengeFind(Scrap, 1, false)));
        _player.ScavengeReturnId.Should().BeNull();
        Login();
        ScavengeReturn.ReturnFinds(_player, (_, n) => n, Save, Export).Delivered[Scrap].Should().Be(1);
    }

    [TestCase(0)]
    [TestCase(3)]
    [TestCase(8)]
    public void FailedSaveOnlyConsumesWhatFitAndKeepsOtherWaitingFinds(int received)
    {
        _player.ScavengeFindsAwaitingRoom[ScavengeLoot.GoldResref] = 10;
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        var find = new ScavengeFind(ScavengeLoot.GoldResref, 8, false);
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player, (_, _) => received,
            row =>
            {
                if (_saved != null)
                    throw new IOException();

                Save(row);
            }, Export, find));

        Login();
        var retry = ScavengeReturn.ReturnFinds(_player, (_, n) => n, Save, Export);
        retry.Delivered[ScavengeLoot.GoldResref].Should().Be(10 - received);
        retry.Delivered[Scrap].Should().Be(1);
        Login();
        ScavengeReturn.ReturnFinds(_player, (_, _) => throw new AssertionException("paid twice"), Save, Export)
            .Should().BeNull();
    }

    [Test]
    public void OldFileWithoutReceiptRetriesInterruptedExportEvenWithStaleSessionState()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player, (_, n) => n, Save, () => throw new IOException()));
        ScavengeReceipt.ForExport(_player.Id).Should().NotBeNullOrEmpty();
        Login();
        ScavengeReturn.ReturnFinds(_player, (_, n) => n, Save, Export).Delivered[Scrap].Should().Be(1);
    }

    [Test]
    public void SameSessionRetryAfterASecondGrantThrowsKeepsTheFirstGrant()
    {
        _player.PendingScavengeFinds[Scrap] = 2;
        _player.ScavengeFindsAwaitingRoom[ScavengeLoot.GoldResref] = 5;
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player,
            (key, n) => key == Scrap ? n : throw new IOException(), Save, Export));
        var retry = ScavengeReturn.ReturnFinds(_player, (_, n) => n, Save, Export);
        retry.Delivered.Should().ContainSingle().Which.Should()
            .Be(new KeyValuePair<string, int>(ScavengeLoot.GoldResref, 5));
        _player.PendingScavengeFinds.Should().BeEmpty();
    }

    [Test]
    public void SameFrameRetryUsesTheReceiptEvenWhenTheCachedPlayerWasMutated()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player, (_, n) => n,
            row =>
            {
                if (row.ScavengeReturnId == null)
                    throw new IOException();

                Save(row);
            }, Export));
        ScavengeReturn.ReturnFinds(_player, (_, _) => throw new AssertionException("paid twice"), Save, Export)
            .Should().BeNull();
        Login();
        _player.ScavengeReturnId.Should().BeNull();
        _player.ScavengeFindsAwaitingRoom.Should().BeEmpty();
    }

    [Test]
    public void AnUnrelatedReceiptCannotSuppressAnotherCharactersFind()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player, (_, n) => n, Save, () => throw new IOException()));
        var other = new Player(Guid.NewGuid().ToString()) { ScavengeReturnId = _player.ScavengeReturnId };
        other.ScavengeFindsAwaitingRoom[Scrap] = 1;
        ScavengeReceipt.ForExport(other.Id).Should().BeNull();
        ScavengeReturn.ReturnFinds(other, (_, n) => n, _ => { }, () => { }).Delivered[Scrap].Should().Be(1);
        ScavengeReceipt.ForExport(_player.Id).Should().NotBeNullOrEmpty();
    }

    [Test]
    public void OlderReceiptCannotCancelANewFindOfTheSameType()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        ScavengeReturn.ReturnFinds(_player, (_, n) => n, Save, Export);
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player, (_, _) => throw new IOException(), Save, Export));
        Login();
        ScavengeReturn.ReturnFinds(_player, (_, n) => n, Save, Export).Delivered[Scrap].Should().Be(1);
    }
}
