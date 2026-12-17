using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.PazaakService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class PazaakViewModel : GuiViewModelBase<PazaakViewModel, GuiPayloadBase>,
        IGuiRefreshable<PazaakRefreshEvent>
    {
        private const int TableTabId = 0;
        private const int SideDeckTabId = 1;
        public const string TabContentElement = "pazaak_tab_content";
        public const string TablePartial = "PAZAAK_TAB_TABLE";
        public const string SideDeckPartial = "PAZAAK_TAB_SIDE_DECK";

        private static readonly GuiTabGroup<PazaakViewModel, GuiPayloadBase> Tabs =
            new GuiTabGroup<PazaakViewModel, GuiPayloadBase>()
                .AddTab(TableTabId, TablePartial, m => m.RefreshTable())
                .AddTab(SideDeckTabId, SideDeckPartial, m => m.RefreshSideDeck());

        private static readonly GuiToggleGroupSync TabToggles = new(TableTabId, SideDeckTabId);

        private readonly List<PazaakCardType> _deck = new();
        private IReadOnlyDictionary<PazaakCardType, int> _collection = new Dictionary<PazaakCardType, int>();
        private readonly bool[] _handNegative = new bool[PazaakCards.HandSize];
        private bool _isModalOpen;
        private PazaakInvite _promptedInvite;

        public int SelectedTabId { get => Get<int>(); set => Set(value); }

        public int TabToggleValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                TabToggles.HandleClientChange(value, SelectTab);
            }
        }

        public string StatusText { get => Get<string>(); set => Set(value); }
        public string LastSetText { get => Get<string>(); set => Set(value); }
        public bool IsTurnActionEnabled { get => Get<bool>(); set => Set(value); }
        public bool IsForfeitEnabled { get => Get<bool>(); set => Set(value); }
        public bool IsChallengeVisible { get => Get<bool>(); set => Set(value); }
        public string ChallengeText { get => Get<string>(); set => Set(value); }

        public string DeckHeader { get => Get<string>(); set => Set(value); }
        public string DeckStatusText { get => Get<string>(); set => Set(value); }
        public bool IsSaveEnabled { get => Get<bool>(); set => Set(value); }
        public GuiBindingList<string> CardNames { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> CardDescriptions { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> CardOwnedCounts { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> CardImages { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<bool> CardAddEnabled { get => Get<GuiBindingList<bool>>(); set => Set(value); }

        public string OpponentSlot0 { get => Get<string>(); set => Set(value); }
        public string OpponentSlot1 { get => Get<string>(); set => Set(value); }
        public string OpponentSlot2 { get => Get<string>(); set => Set(value); }
        public string OpponentSlot3 { get => Get<string>(); set => Set(value); }
        public string OpponentSlot4 { get => Get<string>(); set => Set(value); }
        public string OpponentSlot5 { get => Get<string>(); set => Set(value); }
        public string OpponentSlot6 { get => Get<string>(); set => Set(value); }
        public string OpponentSlot7 { get => Get<string>(); set => Set(value); }
        public string OpponentSlot8 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot0 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot1 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot2 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot3 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot4 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot5 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot6 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot7 { get => Get<string>(); set => Set(value); }
        public string PlayerSlot8 { get => Get<string>(); set => Set(value); }
        public string Hand0Tooltip { get => Get<string>(); set => Set(value); }
        public string Hand1Tooltip { get => Get<string>(); set => Set(value); }
        public string Hand2Tooltip { get => Get<string>(); set => Set(value); }
        public string Hand3Tooltip { get => Get<string>(); set => Set(value); }
        public bool IsHand0Enabled { get => Get<bool>(); set => Set(value); }
        public bool IsHand1Enabled { get => Get<bool>(); set => Set(value); }
        public bool IsHand2Enabled { get => Get<bool>(); set => Set(value); }
        public bool IsHand3Enabled { get => Get<bool>(); set => Set(value); }
        public string DeckSlot0 { get => Get<string>(); set => Set(value); }
        public string DeckSlot1 { get => Get<string>(); set => Set(value); }
        public string DeckSlot2 { get => Get<string>(); set => Set(value); }
        public string DeckSlot3 { get => Get<string>(); set => Set(value); }
        public string DeckSlot4 { get => Get<string>(); set => Set(value); }
        public string DeckSlot5 { get => Get<string>(); set => Set(value); }
        public string DeckSlot6 { get => Get<string>(); set => Set(value); }
        public string DeckSlot7 { get => Get<string>(); set => Set(value); }
        public string DeckSlot8 { get => Get<string>(); set => Set(value); }
        public string DeckSlot9 { get => Get<string>(); set => Set(value); }

        private Action<string>[] OpponentSlotSetters => new Action<string>[] { v => OpponentSlot0 = v, v => OpponentSlot1 = v, v => OpponentSlot2 = v, v => OpponentSlot3 = v, v => OpponentSlot4 = v, v => OpponentSlot5 = v, v => OpponentSlot6 = v, v => OpponentSlot7 = v, v => OpponentSlot8 = v };
        private Action<string>[] PlayerSlotSetters => new Action<string>[] { v => PlayerSlot0 = v, v => PlayerSlot1 = v, v => PlayerSlot2 = v, v => PlayerSlot3 = v, v => PlayerSlot4 = v, v => PlayerSlot5 = v, v => PlayerSlot6 = v, v => PlayerSlot7 = v, v => PlayerSlot8 = v };
        private Action<string>[] HandTooltipSetters => new Action<string>[] { v => Hand0Tooltip = v, v => Hand1Tooltip = v, v => Hand2Tooltip = v, v => Hand3Tooltip = v };
        private Action<bool>[] HandEnabledSetters => new Action<bool>[] { v => IsHand0Enabled = v, v => IsHand1Enabled = v, v => IsHand2Enabled = v, v => IsHand3Enabled = v };
        private Action<string>[] DeckSlotSetters => new Action<string>[] { v => DeckSlot0 = v, v => DeckSlot1 = v, v => DeckSlot2 = v, v => DeckSlot3 = v, v => DeckSlot4 = v, v => DeckSlot5 = v, v => DeckSlot6 = v, v => DeckSlot7 = v, v => DeckSlot8 = v, v => DeckSlot9 = v };
        public string OpponentSlot0Image { get => Get<string>(); set => Set(value); }
        public string OpponentSlot1Image { get => Get<string>(); set => Set(value); }
        public string OpponentSlot2Image { get => Get<string>(); set => Set(value); }
        public string OpponentSlot3Image { get => Get<string>(); set => Set(value); }
        public string OpponentSlot4Image { get => Get<string>(); set => Set(value); }
        public string OpponentSlot5Image { get => Get<string>(); set => Set(value); }
        public string OpponentSlot6Image { get => Get<string>(); set => Set(value); }
        public string OpponentSlot7Image { get => Get<string>(); set => Set(value); }
        public string OpponentSlot8Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot0Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot1Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot2Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot3Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot4Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot5Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot6Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot7Image { get => Get<string>(); set => Set(value); }
        public string PlayerSlot8Image { get => Get<string>(); set => Set(value); }
        public string Hand0Image { get => Get<string>(); set => Set(value); }
        public string Hand1Image { get => Get<string>(); set => Set(value); }
        public string Hand2Image { get => Get<string>(); set => Set(value); }
        public string Hand3Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot0Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot1Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot2Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot3Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot4Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot5Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot6Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot7Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot8Image { get => Get<string>(); set => Set(value); }
        public string DeckSlot9Image { get => Get<string>(); set => Set(value); }

        private Action<string>[] OpponentSlotImageSetters => new Action<string>[] { v => OpponentSlot0Image = v, v => OpponentSlot1Image = v, v => OpponentSlot2Image = v, v => OpponentSlot3Image = v, v => OpponentSlot4Image = v, v => OpponentSlot5Image = v, v => OpponentSlot6Image = v, v => OpponentSlot7Image = v, v => OpponentSlot8Image = v };
        private Action<string>[] PlayerSlotImageSetters => new Action<string>[] { v => PlayerSlot0Image = v, v => PlayerSlot1Image = v, v => PlayerSlot2Image = v, v => PlayerSlot3Image = v, v => PlayerSlot4Image = v, v => PlayerSlot5Image = v, v => PlayerSlot6Image = v, v => PlayerSlot7Image = v, v => PlayerSlot8Image = v };
        private Action<string>[] HandImageSetters => new Action<string>[] { v => Hand0Image = v, v => Hand1Image = v, v => Hand2Image = v, v => Hand3Image = v };
        private Action<string>[] DeckSlotImageSetters => new Action<string>[] { v => DeckSlot0Image = v, v => DeckSlot1Image = v, v => DeckSlot2Image = v, v => DeckSlot3Image = v, v => DeckSlot4Image = v, v => DeckSlot5Image = v, v => DeckSlot6Image = v, v => DeckSlot7Image = v, v => DeckSlot8Image = v, v => DeckSlot9Image = v };

        public string PlayerTitle { get => Get<string>(); set => Set(value); }
        public string OpponentTitle { get => Get<string>(); set => Set(value); }
        public string PlayerTotal { get => Get<string>(); set => Set(value); }
        public string OpponentTotal { get => Get<string>(); set => Set(value); }
        public string PlayerTurnLight { get => Get<string>(); set => Set(value); }
        public string OpponentTurnLight { get => Get<string>(); set => Set(value); }
        public string PlayerSetLight0 { get => Get<string>(); set => Set(value); }
        public string PlayerSetLight1 { get => Get<string>(); set => Set(value); }
        public string PlayerSetLight2 { get => Get<string>(); set => Set(value); }
        public string OpponentSetLight0 { get => Get<string>(); set => Set(value); }
        public string OpponentSetLight1 { get => Get<string>(); set => Set(value); }
        public string OpponentSetLight2 { get => Get<string>(); set => Set(value); }
        public string OpponentHand0Image { get => Get<string>(); set => Set(value); }
        public string OpponentHand1Image { get => Get<string>(); set => Set(value); }
        public string OpponentHand2Image { get => Get<string>(); set => Set(value); }
        public string OpponentHand3Image { get => Get<string>(); set => Set(value); }
        public string HandSign0 { get => Get<string>(); set => Set(value); }
        public string HandSign1 { get => Get<string>(); set => Set(value); }
        public string HandSign2 { get => Get<string>(); set => Set(value); }
        public string HandSign3 { get => Get<string>(); set => Set(value); }
        public bool IsHandSign0Enabled { get => Get<bool>(); set => Set(value); }
        public bool IsHandSign1Enabled { get => Get<bool>(); set => Set(value); }
        public bool IsHandSign2Enabled { get => Get<bool>(); set => Set(value); }
        public bool IsHandSign3Enabled { get => Get<bool>(); set => Set(value); }

        private Action<string>[] PlayerSetLightSetters => new Action<string>[] { v => PlayerSetLight0 = v, v => PlayerSetLight1 = v, v => PlayerSetLight2 = v };
        private Action<string>[] OpponentSetLightSetters => new Action<string>[] { v => OpponentSetLight0 = v, v => OpponentSetLight1 = v, v => OpponentSetLight2 = v };
        private Action<string>[] OpponentHandImageSetters => new Action<string>[] { v => OpponentHand0Image = v, v => OpponentHand1Image = v, v => OpponentHand2Image = v, v => OpponentHand3Image = v };
        private Action<string>[] HandSignSetters => new Action<string>[] { v => HandSign0 = v, v => HandSign1 = v, v => HandSign2 = v, v => HandSign3 = v };
        private Action<bool>[] HandSignEnabledSetters => new Action<bool>[] { v => IsHandSign0Enabled = v, v => IsHandSign1Enabled = v, v => IsHandSign2Enabled = v, v => IsHandSign3Enabled = v };

        public Action OnClickFlipHand0() => () => FlipHandCard(0);
        public Action OnClickFlipHand1() => () => FlipHandCard(1);
        public Action OnClickFlipHand2() => () => FlipHandCard(2);
        public Action OnClickFlipHand3() => () => FlipHandCard(3);

        public Action OnClickHand0() => () => PlayHandCard(0);
        public Action OnClickHand1() => () => PlayHandCard(1);
        public Action OnClickHand2() => () => PlayHandCard(2);
        public Action OnClickHand3() => () => PlayHandCard(3);
        public Action OnClickDeckSlot0() => () => RemoveDeckCard(0);
        public Action OnClickDeckSlot1() => () => RemoveDeckCard(1);
        public Action OnClickDeckSlot2() => () => RemoveDeckCard(2);
        public Action OnClickDeckSlot3() => () => RemoveDeckCard(3);
        public Action OnClickDeckSlot4() => () => RemoveDeckCard(4);
        public Action OnClickDeckSlot5() => () => RemoveDeckCard(5);
        public Action OnClickDeckSlot6() => () => RemoveDeckCard(6);
        public Action OnClickDeckSlot7() => () => RemoveDeckCard(7);
        public Action OnClickDeckSlot8() => () => RemoveDeckCard(8);
        public Action OnClickDeckSlot9() => () => RemoveDeckCard(9);

        protected override void Initialize(GuiPayloadBase initialPayload)
        {
            _deck.Clear();
            _deck.AddRange(Pazaak.GetSideDeck(Player));
            _collection = Pazaak.GetCollection(Player);
            Array.Clear(_handNegative);
            _isModalOpen = false;
            _promptedInvite = null;

            var cardNames = new GuiBindingList<string>();
            var cardDescriptions = new GuiBindingList<string>();
            foreach (var card in PazaakCards.All)
            {
                cardNames.Add(card.Label);
                cardDescriptions.Add(card.Description);
            }
            CardNames = cardNames;
            CardDescriptions = cardDescriptions;
            var cardImages = new GuiBindingList<string>();
            foreach (var card in PazaakCards.All)
            {
                cardImages.Add(PazaakCards.GetImage(card.Type));
            }
            CardImages = cardImages;
            DeckStatusText = string.Empty;
            TabToggleValue = TableTabId;

            RefreshTable();
            RefreshSideDeck();

            WatchOnClient(model => model.TabToggleValue);

            SelectTab(TableTabId);
            PromptPendingChallenge();
        }

        public void Refresh(PazaakRefreshEvent payload)
        {
            if (payload.MatchStarted)
            {
                Array.Clear(_handNegative);
                if (_isModalOpen)
                    SelectedTabId = TableTabId;
                else
                    SelectTab(TableTabId);
            }

            _collection = Pazaak.GetCollection(Player);
            RefreshTable();
            RefreshSideDeck();
            PromptPendingChallenge();
        }

        public override Action OnWindowClosed() => () =>
        {
            if (Pazaak.IsInActiveMatch(Player))
                SendMessageToPC(Player, "Your Pazaak match continues. Use /pazaak to return to the table.");
        };

        private void SelectTab(int tabId)
        {
            SelectedTabId = tabId;
            TabToggles.SyncTo(tabId, v => TabToggleValue = v);
            Tabs.Select(this, TabContentElement, tabId);
        }

        protected override void OnModalClosedRestore()
        {
            _isModalOpen = false;
            TabToggles.SyncTo(SelectedTabId, v => TabToggleValue = v);
            Tabs.Select(this, TabContentElement, SelectedTabId);

            // A challenge that arrived while a prompt was open is shown now.
            PromptPendingChallenge();
        }

        private void PromptPendingChallenge()
        {
            var invite = Pazaak.GetPendingInvite(Player);
            if (invite == null || invite == _promptedInvite || _isModalOpen)
                return;

            // Accept and Decline answer this invitation only, never one that replaced it.
            _promptedInvite = invite;
            _isModalOpen = true;
            ShowModal(
                $"{PlayerName.GetDisplayName(Player, invite.Challenger)} challenges you to a game of Pazaak. Do you accept?",
                () =>
                {
                    var error = Pazaak.AcceptChallenge(Player, invite);
                    if (!string.IsNullOrEmpty(error))
                        SendMessageToPC(Player, ColorToken.Red(error));
                },
                () => Pazaak.DeclineChallenge(Player, invite),
                "Accept",
                "Decline");
        }

        private void RefreshTable()
        {
            var match = Pazaak.GetMatch(Player);

            // Players see their own character name; only the opponent's name is observer-specific.
            PlayerTitle = GetName(Player);

            if (match == null)
            {
                OpponentTitle = "Opponent";
                PlayerTotal = "0";
                OpponentTotal = "0";
                PlayerTurnLight = PazaakCards.LightOffImage;
                OpponentTurnLight = PazaakCards.LightOffImage;
                for (var index = 0; index < PazaakMatch.SetsToWin; index++)
                {
                    PlayerSetLightSetters[index](PazaakCards.LightOffImage);
                    OpponentSetLightSetters[index](PazaakCards.LightOffImage);
                }

                StatusText = "No match in progress.";
                LastSetText = string.Empty;
                for (var index = 0; index < PazaakMatch.TableSize; index++)
                {
                    OpponentSlotSetters[index](string.Empty);
                    PlayerSlotSetters[index](string.Empty);
                    OpponentSlotImageSetters[index](PazaakCards.EmptySlotImage);
                    PlayerSlotImageSetters[index](PazaakCards.EmptySlotImage);
                }

                for (var index = 0; index < PazaakCards.HandSize; index++)
                {
                    HandImageSetters[index](PazaakCards.EmptySlotImage);
                    HandTooltipSetters[index](string.Empty);
                    HandEnabledSetters[index](false);
                    HandSignSetters[index](string.Empty);
                    HandSignEnabledSetters[index](false);
                    OpponentHandImageSetters[index](PazaakCards.EmptySlotImage);
                }

                IsTurnActionEnabled = false;
                IsForfeitEnabled = false;
                IsChallengeVisible = true;
                ChallengeText = "Challenge a nearby player to start a match.";
                return;
            }

            var seatIndex = Pazaak.GetSeatIndex(match, Player);
            var mySeat = match.Seats[seatIndex];
            var opponentSeat = match.Seats[PazaakMatch.GetOpponent(seatIndex)];
            var opponentName = GetIsObjectValid(opponentSeat.Player)
                ? PlayerName.GetDisplayName(Player, opponentSeat.Player)
                : "Your opponent";
            var isMyTurn = !match.IsFinished && match.CurrentSeat == seatIndex;

            OpponentTitle = opponentSeat.IsStanding ? $"{opponentName} (Standing)" : opponentName;
            if (mySeat.IsStanding)
                PlayerTitle = $"{PlayerTitle} (Standing)";
            PlayerTotal = mySeat.Total.ToString();
            OpponentTotal = opponentSeat.Total.ToString();
            PlayerTurnLight = isMyTurn ? PazaakCards.LightOnImage : PazaakCards.LightOffImage;
            OpponentTurnLight = !match.IsFinished && !isMyTurn ? PazaakCards.LightOnImage : PazaakCards.LightOffImage;
            for (var index = 0; index < PazaakMatch.SetsToWin; index++)
            {
                PlayerSetLightSetters[index](index < mySeat.SetsWon ? PazaakCards.LightOnImage : PazaakCards.LightOffImage);
                OpponentSetLightSetters[index](index < opponentSeat.SetsWon ? PazaakCards.LightOnImage : PazaakCards.LightOffImage);
            }

            for (var index = 0; index < PazaakMatch.TableSize; index++)
            {
                OpponentSlotSetters[index](index < opponentSeat.Table.Count ? opponentSeat.Table[index].Label : string.Empty);
                PlayerSlotSetters[index](index < mySeat.Table.Count ? mySeat.Table[index].Label : string.Empty);
                OpponentSlotImageSetters[index](index < opponentSeat.Table.Count ? opponentSeat.Table[index].Image : PazaakCards.EmptySlotImage);
                PlayerSlotImageSetters[index](index < mySeat.Table.Count ? mySeat.Table[index].Image : PazaakCards.EmptySlotImage);
            }

            var canPlaySide = isMyTurn && !mySeat.HasPlayedSideCardThisTurn && mySeat.Table.Count < PazaakMatch.TableSize;
            for (var index = 0; index < PazaakCards.HandSize; index++)
            {
                if (index < mySeat.Hand.Count)
                {
                    var card = PazaakCards.Get(mySeat.Hand[index]);
                    HandImageSetters[index](PazaakCards.GetImage(card.Type));
                    HandTooltipSetters[index]($"{card.Name}: {card.Description}");
                    HandEnabledSetters[index](canPlaySide);
                    HandSignSetters[index](card.HasSignChoice ? (_handNegative[index] ? "-" : "+") : string.Empty);
                    HandSignEnabledSetters[index](card.HasSignChoice && !match.IsFinished);
                }
                else
                {
                    HandImageSetters[index](PazaakCards.EmptySlotImage);
                    HandTooltipSetters[index](string.Empty);
                    HandEnabledSetters[index](false);
                    HandSignSetters[index](string.Empty);
                    HandSignEnabledSetters[index](false);
                }

                // The opponent's remaining side cards are shown face down.
                OpponentHandImageSetters[index](index < opponentSeat.Hand.Count ? PazaakCards.CardBackImage : PazaakCards.EmptySlotImage);
            }

            if (match.IsFinished)
            {
                StatusText = match.WinnerSeat == seatIndex
                    ? "You win the match!"
                    : $"{opponentName} wins the match.";
            }
            else if (isMyTurn)
            {
                StatusText = opponentSeat.IsStanding
                    ? $"Set {match.SetNumber} - Your turn. {opponentName} stands at {opponentSeat.Total}."
                    : $"Set {match.SetNumber} - Your turn.";
            }
            else
            {
                StatusText = $"Set {match.SetNumber} - {opponentName}'s turn.";
            }

            LastSetText = Pazaak.DescribeSetResult(match, seatIndex, Player);
            IsTurnActionEnabled = isMyTurn;
            IsForfeitEnabled = !match.IsFinished;
            IsChallengeVisible = match.IsFinished;
            ChallengeText = "Challenge a nearby player to play again.";
        }

        private void RefreshSideDeck()
        {
            for (var index = 0; index < PazaakCards.SideDeckSize; index++)
            {
                DeckSlotSetters[index](index < _deck.Count ? PazaakCards.Get(_deck[index]).Label : string.Empty);
                DeckSlotImageSetters[index](index < _deck.Count ? PazaakCards.GetImage(_deck[index]) : PazaakCards.EmptySlotImage);
            }

            var cardAddEnabled = new GuiBindingList<bool>();
            var cardOwnedCounts = new GuiBindingList<string>();
            foreach (var card in PazaakCards.All)
            {
                var owned = PazaakCards.GetOwnedCopies(card.Type, _collection);
                cardAddEnabled.Add(CanAddCard(card.Type));
                cardOwnedCounts.Add($"{_deck.Count(x => x == card.Type)}/{owned}");
            }
            CardAddEnabled = cardAddEnabled;
            CardOwnedCounts = cardOwnedCounts;

            DeckHeader = $"Your side deck ({_deck.Count}/{PazaakCards.SideDeckSize})";
            IsSaveEnabled = _deck.Count == PazaakCards.SideDeckSize;
        }

        private bool CanAddCard(PazaakCardType type) =>
            _deck.Count < PazaakCards.SideDeckSize &&
            _deck.Count(x => x == type) < PazaakCards.GetOwnedCopies(type, _collection);

        private void PlayHandCard(int handIndex)
        {
            var error = Pazaak.PlaySideCard(Player, handIndex, _handNegative[handIndex]);
            if (!string.IsNullOrEmpty(error))
            {
                SendMessageToPC(Player, ColorToken.Red(error));
                return;
            }

            // The played card left the hand, so each later card's chosen sign moves down one slot.
            for (var index = handIndex; index < _handNegative.Length - 1; index++)
            {
                _handNegative[index] = _handNegative[index + 1];
            }
            _handNegative[^1] = false;
            RefreshTable();
        }

        private void FlipHandCard(int handIndex)
        {
            _handNegative[handIndex] = !_handNegative[handIndex];
            RefreshTable();
        }

        private void RemoveDeckCard(int index)
        {
            if (index >= _deck.Count)
                return;

            _deck.RemoveAt(index);
            DeckStatusText = "Unsaved changes.";
            RefreshSideDeck();
        }

        public Action OnClickAddCard() => () =>
        {
            var index = NuiGetEventArrayIndex();
            if (index < 0 || index >= PazaakCards.All.Count || !CanAddCard(PazaakCards.All[index].Type))
                return;

            _deck.Add(PazaakCards.All[index].Type);
            DeckStatusText = "Unsaved changes.";
            RefreshSideDeck();
        };

        public Action OnClickSaveDeck() => () =>
        {
            DeckStatusText = Pazaak.SaveSideDeck(Player, _deck)
                ? "Side deck saved. It is used in your next match."
                : $"Your side deck needs exactly {PazaakCards.SideDeckSize} cards you own.";
        };

        public Action OnClickDefaultDeck() => () =>
        {
            _deck.Clear();
            _deck.AddRange(PazaakCards.DefaultSideDeck);
            DeckStatusText = "Unsaved changes.";
            RefreshSideDeck();
        };

        public Action OnClickEndTurn() => () =>
        {
            var error = Pazaak.EndTurn(Player);
            if (!string.IsNullOrEmpty(error))
                SendMessageToPC(Player, ColorToken.Red(error));
        };

        public Action OnClickStand() => () =>
        {
            var error = Pazaak.Stand(Player);
            if (!string.IsNullOrEmpty(error))
                SendMessageToPC(Player, ColorToken.Red(error));
        };

        public Action OnClickForfeit() => () =>
        {
            var match = Pazaak.GetMatch(Player);
            if (match == null || match.IsFinished)
                return;

            _isModalOpen = true;
            ShowModal("Forfeit this Pazaak match?", () => Pazaak.Forfeit(Player, match));
        };

        public Action OnClickChallenge() => () =>
        {
            Targeting.EnterTargetingMode(Player, ObjectType.Creature, "Click the player you want to challenge to Pazaak.",
                target =>
                {
                    var error = Pazaak.Challenge(Player, target);
                    if (!string.IsNullOrEmpty(error))
                        SendMessageToPC(Player, ColorToken.Red(error));
                });
        };
    }
}
