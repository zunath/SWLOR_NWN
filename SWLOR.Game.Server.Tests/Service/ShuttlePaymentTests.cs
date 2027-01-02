using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.ShuttleService;

namespace SWLOR.Game.Server.Tests.Service;

[NonParallelizable]
public class ShuttlePaymentTests
{
    private const string PlayerId = "ticket-test";
    private ShuttleRide _savedRide = null!;
    private int _credits;
    private int _savedCredits;
    private string? _fileReceipt;

    [SetUp]
    public void SetUp()
    {
        _credits = _savedCredits = 5000;
        _fileReceipt = null;
        ShuttleReceipt.Load(PlayerId, null);
    }

    [TearDown]
    public void TearDown() => ShuttleReceipt.Load(PlayerId, null);

    private static ShuttleRide Ticket(bool refund) => new(PlayerId)
    {
        Status = refund ? ShuttleRideStatus.Ticketed : ShuttleRideStatus.Invalid,
        FarePaid = 2500,
        TaxPaid = 100
    };

    // Redis returns a fresh object. A failed write must not change the last committed snapshot.
    private static ShuttleRide Copy(ShuttleRide ride) =>
        JsonConvert.DeserializeObject<ShuttleRide>(JsonConvert.SerializeObject(ride))!;

    private void Store(ShuttleRide ride) => _savedRide = Copy(ride);

    private void SaveCharacter()
    {
        _fileReceipt = ShuttleReceipt.ForExport(PlayerId);
        _savedCredits = _credits;
    }

    private void Login()
    {
        _credits = _savedCredits;
        ShuttleReceipt.Load(PlayerId, _fileReceipt);
    }

    private void Start(ShuttleRide ride)
    {
        ShuttlePayment.Start(ride, Store, () => _credits, amount => _credits = amount);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void IntentFailureCannotMoveCreditsEvenIfRedisAcceptedTheWrite(bool refund)
    {
        var ride = Ticket(refund);
        var transfers = 0;
        Assert.Throws<TimeoutException>(() => ShuttlePayment.Start(ride, pending =>
        {
            Store(pending);
            throw new TimeoutException();
        }, () => _credits, _ => transfers++));

        transfers.Should().Be(0);
        Login();
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        _savedRide.Status.Should().Be(refund ? ShuttleRideStatus.Ticketed : ShuttleRideStatus.Cancelled);
        _credits.Should().Be(5000);
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void FailedCharacterSaveUsesTheFileActuallyLoadedOnLogin(bool refund, bool exported)
    {
        var ride = Ticket(refund);
        Start(ride);
        Assert.Throws<TimeoutException>(() => ShuttlePayment.Settle(ride, () =>
        {
            if (exported)
                SaveCharacter();
            throw new TimeoutException();
        }, Store));

        _savedRide.Status.Should().Be(refund ? ShuttleRideStatus.RefundPending : ShuttleRideStatus.PurchasePending);
        Login();
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        _savedRide.Status.Should().Be(refund == exported ? ShuttleRideStatus.Cancelled : ShuttleRideStatus.Ticketed);
        _credits.Should().Be(exported ? (refund ? 7500 : 2400) : 5000);
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void FinalWriteTimeoutDoesNotRepeatChargeOrRefund(bool refund, bool committed)
    {
        var ride = Ticket(refund);
        Start(ride);
        Assert.Throws<TimeoutException>(() => ShuttlePayment.Settle(ride, SaveCharacter, final =>
        {
            if (committed)
                Store(final);
            throw new TimeoutException();
        }));

        Login();
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        _credits.Should().Be(refund ? 7500 : 2400);
        _savedRide.Status.Should().Be(refund ? ShuttleRideStatus.Cancelled : ShuttleRideStatus.Ticketed);
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void CityAndPassengerSettleExactlyOnceWhenAWriteTimesOut(bool finalWrite, bool committed)
    {
        var city = new WorldProperty { Treasury = 50 };
        var ride = Ticket(false);
        ride.CityPropertyId = city.Id;
        Start(ride);

        WorldProperty ReadCity() =>
            JsonConvert.DeserializeObject<WorldProperty>(JsonConvert.SerializeObject(city))!;

        void Deposit(ShuttleRide pending)
        {
            pending.Status.Should().Be(ShuttleRideStatus.PurchasePending);
            _savedCredits.Should().Be(2400);
            ShuttlePayment.DepositTax(pending, ReadCity(), _ => false, update =>
            {
                if (finalWrite || committed)
                    city = update;
                if (!finalWrite)
                    throw new TimeoutException();
            });
        }

        Assert.Throws<TimeoutException>(() => ShuttlePayment.Settle(ride, SaveCharacter, final =>
        {
            city.Treasury.Should().Be(150);
            if (committed)
                Store(final);
            throw new TimeoutException();
        }, Deposit));

        Login();
        var next = Ticket(false);
        next.CityPropertyId = city.Id;
        next.Status = ShuttleRideStatus.PurchasePending;
        ShuttlePayment.DepositTax(next, ReadCity(), id =>
            id == ride.Id && _savedRide.Status == ShuttleRideStatus.PurchasePending, update => city = update);

        for (var retry = 0; retry < 2; retry++)
            ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store, pending =>
                ShuttlePayment.DepositTax(pending, ReadCity(), _ => false, update => city = update));

        _savedRide.Status.Should().Be(ShuttleRideStatus.Ticketed);
        _credits.Should().Be(2400);
        city.Treasury.Should().Be(250);
        city.PendingShuttleTaxReceipts.Should().ContainSingle();
    }

    [Test]
    public void CityWriteFailureRetriesTheCachedCreditWithoutAddingItAgain()
    {
        var city = new WorldProperty();
        var ride = Ticket(false);
        ride.CityPropertyId = city.Id;
        Start(ride);
        Assert.Throws<TimeoutException>(() => ShuttlePayment.Settle(ride, SaveCharacter, Store, pending =>
            ShuttlePayment.DepositTax(pending, city, _ => false, _ => throw new TimeoutException())));
        _savedRide.Status.Should().Be(ShuttleRideStatus.PurchasePending);

        long savedTreasury = 0;
        ShuttlePayment.Settle(ride, SaveCharacter, Store, pending =>
            ShuttlePayment.DepositTax(pending, city, _ => false, updated => savedTreasury = updated.Treasury));
        savedTreasury.Should().Be(100);
        _savedRide.Status.Should().Be(ShuttleRideStatus.Ticketed);
    }

    [TestCase(false, true)]
    [TestCase(true, true)]
    [TestCase(true, false)]
    public void AnUnpaidPurchaseOrRefundDoesNotCreditTax(bool refund, bool reloadUnchangedFile)
    {
        var ride = Ticket(refund);
        ride.CityPropertyId = "city";
        Start(ride);
        if (reloadUnchangedFile)
            Login();

        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store, _ => Assert.Fail("Unexpected city credit."));
        _savedRide.Status.Should().Be(refund && reloadUnchangedFile
            ? ShuttleRideStatus.Ticketed : ShuttleRideStatus.Cancelled);
    }

    [Test]
    public void UndeletedCancellationCannotBeRefundedTwice()
    {
        var ride = Ticket(true);
        Start(ride);
        ShuttlePayment.Settle(ride, SaveCharacter, Store);
        // Simulate cleanup failing. The database still contains the complete cancelled ride.
        Login();
        Assert.Throws<InvalidOperationException>(() => Start(Copy(_savedRide)));
        _credits.Should().Be(7500);
    }

    [Test]
    public void InterruptedRefundCannotUseThePurchaseReceiptOnTheSameTicket()
    {
        var ride = Ticket(false);
        Start(ride);
        ShuttlePayment.Settle(ride, SaveCharacter, Store);
        Start(ride);
        Login();
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        _savedRide.Status.Should().Be(ShuttleRideStatus.Ticketed);
        _credits.Should().Be(2400);
    }

    [Test]
    public void ReceiptFromAnotherTicketDoesNotConfirmANewPurchase()
    {
        _credits = 6000;
        var first = Ticket(false);
        Start(first);
        ShuttlePayment.Settle(first, SaveCharacter, Store);
        Start(Ticket(false));
        Login();
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        _savedRide.Status.Should().Be(ShuttleRideStatus.Cancelled);
        _credits.Should().Be(3400);
    }

    [Test]
    public void SameSessionRetriesCharacterSaveWithoutRepeatingTheTransfer()
    {
        var ride = Ticket(false);
        Start(ride);
        Assert.Throws<TimeoutException>(() => ShuttlePayment.Settle(ride, () => throw new TimeoutException(), Store));
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        _savedRide.Status.Should().Be(ShuttleRideStatus.Ticketed);
        _credits.Should().Be(2400);
        _savedCredits.Should().Be(2400);
        ShuttleReceipt.ForExport(PlayerId).Should().BeNull();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TransferErrorAfterTheBalanceChangedCannotRepeatTheTransfer(bool refund)
    {
        var ride = Ticket(refund);
        Assert.Throws<InvalidOperationException>(() => ShuttlePayment.Start(ride, Store, () => _credits, amount =>
        {
            _credits = amount;
            throw new InvalidOperationException();
        }));

        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        Login();
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        _credits.Should().Be(refund ? 7500 : 2400);
        _savedRide.Status.Should().Be(refund ? ShuttleRideStatus.Cancelled : ShuttleRideStatus.Ticketed);
    }

    [Test]
    public void InsufficientFundsCannotLeaveAnIntentOrStartAPayment()
    {
        _credits = 2599;
        var writes = 0;
        Assert.Throws<InvalidOperationException>(() => ShuttlePayment.Start(Ticket(false),
            _ => writes++, () => _credits, amount => _credits = amount));
        writes.Should().Be(0);
        _credits.Should().Be(2599);
        ShuttleReceipt.ForExport(PlayerId).Should().BeNull();
    }

    [Test]
    public void NoOpChargeCannotCreateATicket()
    {
        var ride = Ticket(false);
        Assert.Throws<InvalidOperationException>(() => ShuttlePayment.Start(ride, Store, () => _credits, _ => { }));
        ShuttlePayment.Settle(Copy(_savedRide), SaveCharacter, Store);
        _savedRide.Status.Should().Be(ShuttleRideStatus.Cancelled);
        _credits.Should().Be(5000);
    }
}
