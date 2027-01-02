using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.ScavengeService;

namespace SWLOR.Game.Server.Tests.Service.Search;

public class ScavengeReceiptTests
{
    private const string Scrap = "scrap_metal";
    private const string Credits = ScavengeLoot.GoldResref;
    private Player _player;
    private string _saved;
    private string _file;
    private Dictionary<string, int> _inventory;
    private Dictionary<string, int> _fileInventory;

    [SetUp]
    public void SetUp()
    {
        _player = new Player(Guid.NewGuid().ToString());
        _file = null;
        _saved = null;
        _inventory = new();
        _fileInventory = new();
    }

    [TearDown]
    public void TearDown() => ScavengeReceipt.Load(_player.Id, null);

    private void Save(Player character) => _saved = JsonConvert.SerializeObject(character);
    private int Count(string key) => _inventory.GetValueOrDefault(key);
    private void Give(string key, int n) => _inventory[key] = Count(key) + n;
    private static void Unexpected(string key, int n) => Assert.Fail($"Unexpected grant of {n} {key}");

    private void Export()
    {
        _file = ScavengeReceipt.ForExport(_player.Id);
        _fileInventory = new(_inventory);
    }

    private void Login(int? sequence = null)
    {
        _player = JsonConvert.DeserializeObject<Player>(_saved)!;
        _inventory = new(_fileInventory);
        ScavengeReceipt.Load(_player.Id, _file, sequence);
    }

    private ScavengeReturnSplit Collect(Action<string, int> give = null, Action<Player> save = null,
        Action export = null, ScavengeFind only = null) =>
        ScavengeReturn.ReturnFinds(_player, Count, give ?? Give, save ?? Save, export ?? Export, only);

    [TestCase(Scrap, 1, false)]
    [TestCase(Credits, 20, false)]
    [TestCase(Credits, 20, true)]
    public void FailedFinalSaveCannotPayTwiceEvenIfRedisAcceptedTheWrite(string resref, int quantity, bool accepted)
    {
        _player.ScavengeFindsAwaitingRoom[resref] = quantity;
        Collect(only: new ScavengeFind(resref, quantity, false));
        _file.Should().NotBeNullOrEmpty();
        Login();
        Assert.Throws<IOException>(() => Collect(Unexpected, row =>
        {
            row.ScavengeReturnId.Should().BeNull();
            if (accepted)
                Save(row);
            throw new IOException();
        }));
        _player.ScavengeReturnId.Should().NotBeNullOrEmpty();
        ScavengeReceipt.ForExport(_player.Id).Should().Be(_file);
        Login();
        Collect(Unexpected).Should().BeNull();
        Collect(Unexpected).Should().BeNull();
        Count(resref).Should().Be(quantity);
        _player.ScavengeFindsAwaitingRoom.Should().BeEmpty();
        _player.ScavengeReturnId.Should().BeNull();
        ScavengeReceipt.ForExport(_player.Id).Should().BeNull();
    }

    [Test]
    public void FailedClaimDoesNotGrantOrLoseTheWaitingFind()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Save(_player);
        Assert.Throws<IOException>(() => Collect(Unexpected, _ => throw new IOException(),
            only: new ScavengeFind(Scrap, 1, false)));
        _player.ScavengeReturnId.Should().BeNull();
        Login();
        Collect().Delivered[Scrap].Should().Be(1);
    }

    [TestCase(0)]
    [TestCase(3)]
    [TestCase(8)]
    public void FailedSaveOnlyConsumesWhatFitAndKeepsOtherWaitingFinds(int received)
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 10;
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Collect((key, _) => Give(key, received), only: new ScavengeFind(Credits, 8, false));
        Login();
        Assert.Throws<IOException>(() => Collect(Unexpected, _ => throw new IOException()));
        Login();
        var retry = Collect();
        retry.Delivered[Credits].Should().Be(10 - received);
        retry.Delivered[Scrap].Should().Be(1);
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(Credits).Should().Be(10);
    }

    [TestCase(Scrap, 1, false)]
    [TestCase(Credits, 20, false)]
    [TestCase(Credits, 20, true)]
    public void MissingExportKeepsClaimForOldFileWithoutPayingTwiceInSession(string key, int n, bool throws)
    {
        _player.ScavengeFindsAwaitingRoom[key] = n;
        var find = new ScavengeFind(key, n, false);
        if (throws)
            Assert.Throws<IOException>(() => Collect(export: () => throw new IOException(), only: find));
        else
            Collect(export: () => { }, only: find);

        Count(key).Should().Be(n);
        ScavengeReceipt.ForExport(_player.Id).Should().NotBeNullOrEmpty();
        Collect(Unexpected).Should().BeNull();
        Collect(Unexpected, only: find).Should().BeNull();
        Login();
        Count(key).Should().Be(0);
        Collect().Delivered[key].Should().Be(n);
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(key).Should().Be(n);
    }

    [TestCase(Scrap, 1, 1)]
    [TestCase(Credits, 20, 20)]
    [TestCase(Credits, 20, 7)]
    public void GrantThatThrowsAfterChangingInventoryIsReceiptedBeforeLaterAutosave(string key, int n, int gained)
    {
        _player.ScavengeFindsAwaitingRoom[key] = n;
        Give(key, 4);
        Assert.Throws<IOException>(() => Collect((resref, _) =>
        {
            Give(resref, gained);
            throw new IOException();
        }, only: new ScavengeFind(key, n, false)));
        Export();
        Login();
        Collect((resref, amount) =>
        {
            amount.Should().Be(n - gained);
            Give(resref, amount);
        });
        Count(key).Should().Be(n + 4);
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(key).Should().Be(n + 4);
    }

    [Test]
    public void SameSessionRetryAfterASecondGrantThrowsKeepsTheFirstGrant()
    {
        _player.PendingScavengeFinds[Scrap] = 2;
        _player.ScavengeFindsAwaitingRoom[Credits] = 5;
        Assert.Throws<IOException>(() => Collect((key, n) =>
        {
            if (key != Scrap)
                throw new IOException();
            Give(key, n);
        }));
        Collect().Delivered.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, int>(Credits, 5));
        _player.PendingScavengeFinds.Should().BeEmpty();
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(Scrap).Should().Be(2);
        Count(Credits).Should().Be(5);
    }

    [Test]
    public void SameFrameRetryAfterFailedAcknowledgementUsesTheCachedReceipt()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Collect();
        Login();
        Assert.Throws<IOException>(() => Collect(Unexpected, _ => throw new IOException()));
        Collect(Unexpected).Should().BeNull();
        Login();
        _player.ScavengeReturnId.Should().BeNull();
        _player.ScavengeFindsAwaitingRoom.Should().BeEmpty();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TwoBinsAndANewBoardPayOnlyWhatTheLastExportMissed(bool saveSecond)
    {
        var find = new ScavengeFind(Credits, 20, false);
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect(only: find);
        _player.ScavengeFindsAwaitingRoom[Credits] += 20;
        Collect(export: () => { }, only: find).Delivered[Credits].Should().Be(20);
        _player.PendingScavengeFinds[Scrap] = 2;
        Collect(export: () => { }).Delivered.Should().ContainSingle().Which.Key.Should().Be(Scrap);
        Count(Credits).Should().Be(40);
        if (saveSecond)
            Export();

        Login();
        Count(Credits).Should().Be(saveSecond ? 40 : 20);
        Collect();
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(Credits).Should().Be(40);
        Count(Scrap).Should().Be(2);
    }

    [Test]
    public void ReentrantRecoveryCannotGrantDuringDelivery()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Collect((key, n) =>
        {
            Give(key, n);
            Collect(Unexpected).Should().BeNull();
        });
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(Scrap).Should().Be(1);
    }

    [Test]
    public void FailedInventoryReadAfterGrantCannotTurnIntoASecondPayment()
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player,
            key => Count(key) == 0 ? 0 : throw new IOException(), Give, Save, Export));

        Export();
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(Credits).Should().Be(20);
        _player.ScavengeReturnId.Should().NotBeNullOrEmpty();
    }

    [TestCase("")]
    [TestCase("{")]
    [TestCase("null")]
    [TestCase("{}")]
    [TestCase("{\"ReturnId\":\"ID\"}")]
    [TestCase("{\"ReturnId\":\"ID\",\"Received\":null}")]
    [TestCase("{\"ReturnId\":\"ID\",\"Received\":{}}")]
    [TestCase("{\"ReturnId\":\"ID\",\"Received\":{\"nw_it_gold001\":-5}}")]
    [TestCase("{\"ReturnId\":\"ID\",\"Received\":{\"nw_it_gold001\":0}}")]
    [TestCase("{\"ReturnId\":\"ID\",\"Received\":{\"nw_it_gold001\":21}}")]
    [TestCase("{\"ReturnId\":\"ID\",\"Received\":{\"nw_it_gold001\":2.5}}")]
    [TestCase("{\"ReturnId\":\"ID\",\"Received\":{\"nw_it_gold001\":20,\"nw_it_gold001\":2}}")]
    [TestCase("{\"ReturnId\":\"ID\",\"Received\":{\"scrap_metal\":1}}")]
    public void DamagedReceiptHoldsTheClaimWithoutPayingOrDiscardingIt(string data)
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect();
        var claim = _player.ScavengeReturnId;
        var damaged = data.Replace("ID", claim);
        ScavengeReceipt.Load(_player.Id, damaged);
        Collect(Unexpected, _ => Assert.Fail("claim overwritten"), () => Assert.Fail("file overwritten")).Should().BeNull();
        _player.ScavengeReturnId.Should().Be(claim);
        _player.ScavengeFindsAwaitingRoom[Credits].Should().Be(20);
        ScavengeReceipt.ForExport(_player.Id).Should().Be(damaged);
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(Credits).Should().Be(20);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void PendingBoardLootSurvivesAReplacementBoardWhileAnotherClaimIsDamaged(int room)
    {
        const string electronics = "elec_imperfect";
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect();
        var claim = _player.ScavengeReturnId;
        _file = "{";
        _player.PendingScavengeFinds[electronics] = 2;
        Save(_player);
        Login();

        var first = Collect((key, amount) =>
        {
            key.Should().Be(electronics);
            amount.Should().Be(2);
            Give(key, room);
        });
        first.Remainder.GetValueOrDefault(electronics).Should().Be(2 - room);
        _player.PendingScavengeFinds.Should().BeEmpty();
        _player.ScavengeReturnId.Should().NotBe(claim);
        _player.PendingScavengeFinds = new() { [Scrap] = 1 };
        Save(_player);
        Collect();
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(electronics).Should().Be(2);
        Count(Scrap).Should().Be(1);
        Count(Credits).Should().Be(20);
        var held = _player.HeldScavengeReturns.Should().ContainSingle().Which;
        held.ReturnId.Should().Be(claim);
        held.Receipt.Should().Be("{");
        held.Finds.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, int>(Credits, 20));
    }

    [TestCase(false, 0, false)]
    [TestCase(true, 0, false)]
    [TestCase(false, 41, false)]
    [TestCase(true, 41, false)]
    [TestCase(false, 41, true)]
    [TestCase(true, 41, true)]
    public void RestartBeforeTheNextExportDoesNotHoldAnUnpaidFind(bool board, int sequence, bool craftExport)
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect();
        var oldClaim = _player.ScavengeReturnId;
        _file = "{";
        Login(sequence);

        var fileSequence = sequence;
        if (craftExport)
        {
            Export();
            fileSequence = ScavengeReceipt.SequenceForExport(_player.Id, sequence + 1);
            fileSequence.Should().Be(sequence);
        }

        var find = new ScavengeFind(Scrap, 1, false);
        if (board)
            _player.PendingScavengeFinds[Scrap] = 1;
        else
            ScavengeReturn.QueueFind(_player, find);
        Save(_player);

        Collect((_, _) => { }, only: board ? null : find).Remainder[Scrap].Should().Be(1);
        _player.HeldScavengeReturns.Should().ContainSingle().Which.ReturnId.Should().Be(oldClaim);

        // No room, then a restart before the character file could be rewritten.
        Login(fileSequence);
        var recovered = Collect();
        recovered.Should().NotBeNull();
        recovered.Delivered[Scrap].Should().Be(1);
        var paidSequence = ScavengeReceipt.SequenceForExport(_player.Id, sequence + 2);
        paidSequence.Should().Be(sequence + 2);
        Login(paidSequence);
        Collect(Unexpected).Should().BeNull();
        Count(Scrap).Should().Be(1);
        Count(Credits).Should().Be(20);
        _player.HeldScavengeReturns.Should().ContainSingle().Which.ReturnId.Should().Be(oldClaim);
    }

    [Test]
    public void MissedExportAfterANewGrantRecoversOnlyTheMissingGrant()
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect();
        _file = "{";
        Login(41);
        var find = new ScavengeFind(Scrap, 1, false);
        ScavengeReturn.QueueFind(_player, find);
        Collect(export: () => { }, only: find);
        Collect(Unexpected).Should().BeNull();

        Login(41);
        Count(Scrap).Should().Be(0);
        Collect().Delivered[Scrap].Should().Be(1);
        Login(42);
        Collect(Unexpected).Should().BeNull();
        Count(Scrap).Should().Be(1);
        Count(Credits).Should().Be(20);
        _player.HeldScavengeReturns.Should().ContainSingle();
    }

    [TestCase(42, "{")]
    [TestCase(41, "null")]
    [TestCase(null, "{")]
    public void UnconfirmedDamageMustNotReplayTheSecondPayout(int? sequence, string damaged)
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect();
        _file = "{";
        Login(41);
        _player.PendingScavengeFinds[Credits] = 3;
        Collect();
        var second = _player.ScavengeReturnId;
        _file = damaged;
        Login(sequence);
        Collect(Unexpected).Should().BeNull();
        ScavengeReturn.QueueFind(_player, new ScavengeFind(Scrap, 1, false));
        _player.HeldScavengeReturns.Should().HaveCount(2);
        _player.HeldScavengeReturns.Last().ReturnId.Should().Be(second);
        Count(Credits).Should().Be(23);
    }

    [TestCase(false, 0)]
    [TestCase(false, 41)]
    [TestCase(true, 41)]
    public void UnexportedHoldCannotHideTheDamagedFileBehindAnUnpaidFind(bool board, int sequence)
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect();
        var first = _player.ScavengeReturnId;
        _file = "{";
        Login(sequence);

        // A failed recount creates another hold in memory. The vault still contains the first receipt.
        var uncertain = new ScavengeFind("elec_imperfect", 1, false);
        ScavengeReturn.QueueFind(_player, uncertain);
        Save(_player);
        Assert.Throws<IOException>(() => ScavengeReturn.ReturnFinds(_player,
            key => Count(key) == 0 ? 0 : throw new IOException(), Give, Save, Export, uncertain));
        var second = _player.ScavengeReturnId;

        var find = new ScavengeFind(Scrap, 1, false);
        if (board)
            _player.PendingScavengeFinds[Scrap] = 1;
        else
            ScavengeReturn.QueueFind(_player, find);
        Save(_player);
        Collect((_, _) => { }, only: board ? null : find).Remainder[Scrap].Should().Be(1);
        _file.Should().Be("{");

        Login(sequence);
        _player.HeldScavengeReturns.Select(held => held.ReturnId).Should().Equal(first, second);
        _player.HeldScavengeReturns[0].FileSequence.Should().Be(sequence);
        _player.HeldScavengeReturns[1].FileSequence.Should().BeNull();
        var recovered = Collect();
        recovered.Should().NotBeNull();
        recovered.Delivered.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, int>(Scrap, 1));
        Collect(Unexpected).Should().BeNull();
        Login(sequence + 1);
        Collect(Unexpected).Should().BeNull();
        Count(Scrap).Should().Be(1);
        Count(Credits).Should().Be(20);
        Count(uncertain.Resref).Should().Be(0);
        _player.HeldScavengeReturns.Select(held => held.ReturnId).Should().Equal(first, second);
    }

    [Test]
    public void OlderMatchingDamageCannotBypassANewerFileHold()
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect();
        _file = "{";
        Login(41);
        _player.PendingScavengeFinds[Credits] = 3;
        Collect();
        _file = "null";
        Login(42);
        _player.PendingScavengeFinds[Scrap] = 1;
        Collect();
        var latest = _player.ScavengeReturnId;

        // A file with a rolled-back stamp cannot prove the most recent payout is missing.
        _file = "{";
        Login(41);
        Collect(Unexpected).Should().BeNull();
        _player.ScavengeReturnId.Should().Be(latest);
        Count(Scrap).Should().Be(1);
        _player.HeldScavengeReturns.Should().HaveCount(2);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SlowLogoutKeepsCheckingUntilRemovalOrReconnect(bool reconnect)
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Collect(export: () => { });
        var pending = new Queue<Action>();
        var present = true;
        var delays = new List<double>();
        ScavengeReceipt.ReleaseOnExit(_player.Id, () => present, (action, delay) =>
        {
            delays.Add(delay.TotalSeconds);
            pending.Enqueue(action);
        });
        for (var i = 0; i < 6; i++)
        {
            pending.Should().ContainSingle();
            pending.Dequeue()();
        }
        delays.Should().Equal(2, 4, 8, 16, 32, 60, 60);

        Export();
        _file.Should().NotBeNullOrEmpty();
        present = false;
        if (reconnect)
            Login(1);

        pending.Dequeue()();
        pending.Should().BeEmpty();
        ScavengeReceipt.ForExport(_player.Id).Should().Be(reconnect ? _file : null);
        if (!reconnect)
            Login(1);
        Collect(Unexpected).Should().BeNull();
        Count(Scrap).Should().Be(1);
    }

    [Test]
    public void LogoutKeepsReceiptThroughFinalExportThenReleasesIt()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Collect(export: () => { });
        var pending = new Queue<Action>();
        var present = true;
        ScavengeReceipt.ReleaseOnExit(_player.Id, () => present, (action, _) => pending.Enqueue(action));
        pending.Dequeue()();
        Export();
        _file.Should().NotBeNullOrEmpty();
        present = false;
        pending.Dequeue()();
        pending.Should().BeEmpty();
        ScavengeReceipt.ForExport(_player.Id).Should().BeNull();
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(Scrap).Should().Be(1);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LateLogoutCannotClearAReconnectedCharactersReceipt(bool newGrant)
    {
        ScavengeReceipt.Load(_player.Id, "{");
        Action cleanup = null;
        ScavengeReceipt.ReleaseOnExit(_player.Id, () => false, (action, _) => cleanup = action);
        ScavengeReceipt.Load(_player.Id, "{");
        if (newGrant)
        {
            _player.ScavengeFindsAwaitingRoom[Credits] = 8;
            Collect();
        }

        var latest = ScavengeReceipt.ForExport(_player.Id);
        latest.Should().NotBeNullOrEmpty();
        cleanup();
        ScavengeReceipt.ForExport(_player.Id).Should().Be(latest);
    }

    [Test]
    public void LogoutWithoutAReceiptDoesNotScheduleWork()
    {
        ScavengeReceipt.ReleaseOnExit(_player.Id, () => false, (_, _) => Assert.Fail("No receipt to release."));
    }

    [Test]
    public void SuccessiveDamagedClaimsStaySeparateAcrossLogins()
    {
        _player.ScavengeFindsAwaitingRoom[Credits] = 20;
        Collect();
        var first = _player.ScavengeReturnId;
        _file = "{";
        Login();
        _player.PendingScavengeFinds[Credits] = 3;
        Collect();
        var second = _player.ScavengeReturnId;
        _file = "{";
        Login();

        Collect(Unexpected).Should().BeNull();
        _player.PendingScavengeFinds[Credits] = 7;
        Collect().Delivered[Credits].Should().Be(7);
        Login();
        Collect(Unexpected).Should().BeNull();
        _player.HeldScavengeReturns.Select(held => held.ReturnId).Should().Equal(first, second);
        _player.HeldScavengeReturns.Select(held => held.Finds[Credits]).Should().Equal(20, 3);
        Count(Credits).Should().Be(30);
    }

    [Test]
    public void FailedHoldSaveRestoresBothClaimsAndRetryPaysOnlyTheBoard()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Collect();
        var claim = _player.ScavengeReturnId;
        _player.PendingScavengeFinds[Scrap] = 2;
        ScavengeReceipt.Load(_player.Id, "{");
        Assert.Throws<IOException>(() => Collect(Unexpected, _ => throw new IOException()));
        _player.ScavengeReturnId.Should().Be(claim);
        _player.ScavengeFindsAwaitingRoom[Scrap].Should().Be(1);
        _player.PendingScavengeFinds[Scrap].Should().Be(2);
        _player.HeldScavengeReturns.Should().BeNullOrEmpty();
        ScavengeReceipt.ForExport(_player.Id).Should().Be("{");

        Collect().Delivered[Scrap].Should().Be(2);
        Login();
        Collect(Unexpected).Should().BeNull();
        Count(Scrap).Should().Be(3);
        _player.HeldScavengeReturns.Should().ContainSingle().Which.Finds[Scrap].Should().Be(1);
    }

    [Test]
    public void AnUnrelatedReceiptCannotSuppressAnotherCharactersFind()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Collect();
        var other = new Player(Guid.NewGuid().ToString()) { ScavengeReturnId = _player.ScavengeReturnId };
        other.ScavengeFindsAwaitingRoom[Scrap] = 1;
        try
        {
            ScavengeReceipt.ForExport(other.Id).Should().BeNull();
            ScavengeReturn.ReturnFinds(other, Count, Give, _ => { }, () => { }).Delivered[Scrap].Should().Be(1);
            ScavengeReceipt.ForExport(_player.Id).Should().NotBeNullOrEmpty();
        }
        finally
        {
            ScavengeReceipt.Load(other.Id, null);
        }
    }

    [Test]
    public void OlderReceiptCannotCancelANewFindOfTheSameType()
    {
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Collect();
        Login();
        Collect(Unexpected);
        _player.ScavengeFindsAwaitingRoom[Scrap] = 1;
        Assert.Throws<IOException>(() => Collect((_, _) => throw new IOException()));
        Login();
        Collect().Delivered[Scrap].Should().Be(1);
        Count(Scrap).Should().Be(2);
    }
}
