using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.ConversationService;
using SWLOR.Game.Server.Service.KeyItemService;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.ShuttleService;

namespace SWLOR.Game.Server.Tests.Feature;

public sealed partial class QuestConversationTests
{
    [TestCase("new")]
    [TestCase("active")]
    [TestCase("complete")]
    public void RoyMoss_TicketsAreIndependentOfHisDeliveryAndStore(string delivery)
    {
        var purchases = 0;
        var session = TalkToRoy(delivery, purchase: () => ++purchases == 1);
        session.VisibleChoices.Any(choice => choice.Actions.Any(action => action.Key == "action-open-store"))
            .Should().Be(delivery == "complete");
        PickRoyReply(session, "ask-nar-ticket");
        session.CurrentText.Single().Text.Should().Contain("2,500");
        purchases.Should().Be(0);
        PickRoyReply(session, "buy-nar-ticket");
        purchases.Should().Be(1);
        session.CurrentNode.Id.Should().Be("nar-ticket-sold");
        session.VisibleChoices.Should().BeEmpty();
    }

    [TestCase("new")]
    [TestCase("active")]
    [TestCase("complete")]
    public void RoyMoss_RepeatingTheQuestionRowCannotBuyATicket(string delivery)
    {
        var purchases = 0;
        var session = TalkToRoy(delivery, purchase: () => ++purchases == 1);
        var question = session.VisibleChoices.ToList().FindIndex(choice => choice.Id == "ask-nar-ticket");
        question.Should().BeGreaterThanOrEqualTo(0);
        session.SelectChoice(question);
        session.VisibleChoices.Should().Contain(choice => choice.Id == "buy-nar-ticket");
        session.SelectChoice(question);
        purchases.Should().Be(0);
    }

    [TestCase(true, "entry-00006")]
    [TestCase(false, "missing-permit")]
    public void SmugglerJoe_CompletedQuestOnlyGivesTravelDirectionsWithTheActualPass(bool permit, string page)
    {
        var graph = ReadGraphs().Single(g => g.Id == "tatsmugglerquest");
        var runtime = new ConversationRuntime();
        runtime.RegisterCondition("condition-completed-quest", (_, args) => args.Single() == "smuggler_favor");
        runtime.RegisterCondition("condition-all-key-items", (_, args) =>
            (KeyItemType)int.Parse(args.Single()) == KeyItemType.SmugglerPass && permit);
        var session = new ConversationSession(graph, new ConversationContext(1, 2), runtime);
        session.Start().Should().BeTrue();
        session.CurrentNode.Id.Should().Be(page);
        session.CurrentText.Single().Text.Contains("ride to Nar Shaddaa for free").Should().Be(permit);
        session.VisibleChoices.Should().BeEmpty("a completed quest must not offer a second reward");
    }

    [TestCase(false, false, false, 2500, "nar-ticket-orientation")]
    [TestCase(true, true, false, 2500, "nar-ticket-permit")]
    [TestCase(true, false, true, 2500, "nar-ticket-booked")]
    [TestCase(true, false, false, 2499, "nar-ticket-offer")]
    public void RoyMoss_DoesNotOfferAnInvalidSale(bool oriented, bool permit, bool booked, int credits, string expected)
    {
        var session = TalkToRoy("new", oriented, permit, booked, credits);
        PickRoyReply(session, "ask-nar-ticket");
        session.CurrentNode.Id.Should().Be(expected);
        session.VisibleChoices.Should().NotContain(c => c.Actions.Any(a => a.Key == "action-buy-nar-ticket"));
    }

    [TestCase(ShuttleRideStatus.PurchasePending, true, "nar-ticket-booked")]
    [TestCase(ShuttleRideStatus.PurchasePending, false, "nar-ticket-offer")]
    [TestCase(ShuttleRideStatus.RefundPending, true, "nar-ticket-offer")]
    [TestCase(ShuttleRideStatus.RefundPending, false, "nar-ticket-booked")]
    public void RoyMoss_ChecksInterruptedPaymentBeforeOfferingAnotherSeat(
        ShuttleRideStatus pending, bool transferred, string expected)
    {
        var ride = new ShuttleRide(Guid.NewGuid().ToString()) { Status = pending };
        ShuttlePayment.HasBooking(ride).Should().BeFalse();
        if (transferred)
            ShuttleReceipt.Load(ride.PlayerId, $"{ride.Id}:{(int)pending}");

        var checkedPayment = false;
        var session = TalkToRoy("new", checkTicket: () =>
        {
            ShuttlePayment.Settle(ride, () => Assert.Fail("Already saved."), _ => { });
            checkedPayment = true;
            return true;
        }, hasBooking: () => ShuttlePayment.HasBooking(ride));

        PickRoyReply(session, "ask-nar-ticket");
        checkedPayment.Should().BeTrue();
        session.CurrentNode.Id.Should().Be(expected);
        session.VisibleChoices.Any(c => c.Id == "buy-nar-ticket").Should().Be(expected == "nar-ticket-offer");
    }

    [Test]
    public void RoyMoss_DoesNotOfferOrConfirmATicketWhenReconciliationFails()
    {
        var session = TalkToRoy("new", checkTicket: () => false);
        PickRoyReply(session, "ask-nar-ticket");
        session.HasEnded.Should().BeTrue();
    }

    [Test]
    public void RoyMoss_DecliningDoesNotBookAndAFailedPurchaseCannotShowConfirmation()
    {
        var session = TalkToRoy("new");
        PickRoyReply(session, "ask-nar-ticket");
        PickRoyReply(session, "reply-00005");
        session.HasEnded.Should().BeTrue();

        var failed = TalkToRoy("new", purchase: () => false);
        PickRoyReply(failed, "ask-nar-ticket");
        PickRoyReply(failed, "buy-nar-ticket");
        failed.HasEnded.Should().BeTrue();
        failed.CurrentNode.Id.Should().NotBe("nar-ticket-sold");
    }

    private static void PickRoyReply(ConversationSession session, string id)
    {
        var index = session.VisibleChoices.ToList().FindIndex(choice => choice.Id == id);
        index.Should().BeGreaterThanOrEqualTo(0, $"Roy should offer {id}");
        session.SelectChoice(index);
    }

    private static ConversationSession TalkToRoy(string delivery, bool oriented = true, bool permit = false,
        bool booked = false, int credits = 2500, Func<bool>? purchase = null,
        Func<bool>? checkTicket = null, Func<bool>? hasBooking = null)
    {
        var graph = ReadGraphs().Single(g => g.Id == "roy_moss");
        var runtime = new ConversationRuntime();
        runtime.RegisterCondition("condition-completed-quest", (_, args) => args.Single() == "smuggle_roy_moss" && delivery == "complete");
        runtime.RegisterCondition("condition-has-quest", (_, args) => args.Single() == "smuggle_roy_moss" && delivery == "active");
        runtime.RegisterAction("action-check-shuttle-ticket", (_, _) => checkTicket?.Invoke() ?? true);
        runtime.RegisterCondition("condition-has-shuttle-ticket", (_, _) => hasBooking?.Invoke() ?? booked);
        runtime.RegisterCondition("condition-player-credits", (_, args) => credits >= int.Parse(args.Single()));
        runtime.RegisterCondition("condition-all-key-items", (_, args) => (KeyItemType)int.Parse(args.Single()) switch
        {
            KeyItemType.CZ220ShuttlePass => oriented,
            KeyItemType.SmugglerPass => permit,
            _ => throw new InvalidOperationException("Unexpected pass")
        });
        runtime.RegisterAction("action-buy-nar-ticket", (_, _) => purchase?.Invoke() ?? throw new InvalidOperationException("Unexpected booking"));
        runtime.RegisterAction("system.execute-owner-script", (_, _) => true);
        var session = new ConversationSession(graph, new ConversationContext(1, 2), runtime);
        session.Start().Should().BeTrue();
        return session;
    }
}
