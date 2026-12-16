using System;
using System.Collections.Generic;
using Ff8.Accessibility.Navigation;

namespace Ff8.Accessibility.Menus;

internal sealed class TripleTriadSpeech
{
    internal const uint UpdateRoutine = 0x00534560;
    private const uint ActiveScreen = 0x01dcd6f0;
    private const uint ScreenFlags = 0x01dcd790;
    private const uint Rules = 0x01dcd794;
    private const uint DeckScreen = 0x01dce0e8;
    private const uint DeckCursor = 0x01dce434;
    private const uint ChosenCount = 0x01dce2cc;
    private const uint DeckCardList = 0x0209cfd8;
    private const uint DeckLayout = 0x0209d05c;
    private const int CardsPerPage = 11;
    private const uint MatchScreen = 0x01dcdc50;
    private const uint TradeScreen = 0x01dcd7c0;
    private const uint TradeTask = 0x01dcda54;
    private const uint TradeReceiptUpdate = 0x00535ae0;
    private const uint TradeReceiptText = 0x01dcd918;
    private const uint TradeReceiptState = 1;
    private const uint TradeCards = 0x01dcd7d8;
    private const uint TradeOffer = 0x01dcd7d4;
    private const uint TradeSelectedCount = 0x01dcda80;
    private const uint TradeCursor = 0x01dee6cc;
    private const uint Turn = 0x01dcdc70;
    private const uint Outcome = 0x01dcdc74;
    private const uint OutcomeBanner = 0x01dcdc64;
    private const uint BoardInput = 0x01dee69c;
    private const uint BoardCursor = 0x01dee6d0;
    private const uint CursorPositions = 0x01dee6a4;
    private const uint FirstCard = 0x01dfeea8;
    private const uint BoardCells = 0x01dff040;
    private const uint CardNames = 0x00c75074;
    private const uint CardRanks = 0x00c74d00;
    private const uint CollectionCounts = 0x01cfef38;
    private const uint SeenRareCards = 0x01cfefa6;
    private const int CardCount = 110;
    private static readonly string[] Elements = { "Fire", "Ice", "Thunder", "Earth", "Poison", "Wind", "Water", "Holy" };
    private static readonly string[] Columns = { "left", "middle", "right" };

    private readonly GuestMemory memory;
    private readonly TextWindowReader text;
    private readonly byte[] attributes = new byte[5];
    private readonly byte[] cardPosition = new byte[12];
    private readonly byte[] boardCell = new byte[8];
    private readonly byte[] deckLayout = new byte[0x15];
    private readonly byte[] deckLayoutRecheck = new byte[0x15];

    internal bool TradeActive { get; private set; }

    internal static bool IsTradeReceipt(MenuFocus focus) =>
        focus.Owner is { Module: TradeScreen, Update: UpdateRoutine, State: TradeReceiptState };

    internal TripleTriadSpeech(GuestMemory memory, TextWindowReader text)
    {
        this.memory = memory;
        this.text = text;
    }

    internal MenuFocus? Read(uint loop)
    {
        TradeActive = false;
        if (!memory.Dword(ActiveScreen, out uint screen)) return null;
        TradeActive = screen == TradeScreen;
        var owner = new MenuOwner(loop, screen, UpdateRoutine, 0);
        MenuFocus? focus = screen switch
        {
            DeckScreen => ReadDeck(owner),
            MatchScreen => ReadOutcome(owner) ?? ReadMatch(owner),
            TradeScreen => ReadTrade(owner),
            _ => null
        };
        return focus != null && memory.Dword(ActiveScreen, out uint active) && active == screen ? focus : null;
    }

    private MenuFocus? ReadDeck(MenuOwner owner)
    {
        if (!memory.Byte(ScreenFlags, out byte flags) || (flags & 8) == 0 ||
            !memory.Read(DeckLayout, deckLayout, deckLayout.Length) || !memory.Dword(DeckCursor, out uint id) ||
            !memory.Dword(ChosenCount, out uint selected) || selected > 5) return null;

        // The renderer uses the current page during slides. Wait for a settled
        // page and a drawn cursor before describing its focused row.
        int count = deckLayout[0x14];
        int page = deckLayout[2];
        int cursor = BitConverter.ToUInt16(deckLayout, 0x0a);
        if (count is < 1 or > CardCount || page > (count - 1) / CardsPerPage || cursor / CardsPerPage != page ||
            BitConverter.ToUInt16(deckLayout, 0) != 0 || BitConverter.ToUInt16(deckLayout, 4) != 0x1000 ||
            deckLayout[0x0e] != 1 || deckLayout[0x10] == 0) return null;

        string context = count > CardsPerPage ? $"Cards page {page + 1}." : null;
        string description;
        if (cursor >= count && id == uint.MaxValue - 1)
        {
            description = "Empty card row";
        }
        else
        {
            if (cursor >= count || id >= CardCount || !memory.Byte(DeckCardList + (uint)cursor, out byte visibleId) ||
                visibleId != id || !TryDescribe(id, out var card) || !TryGetCollectionQuantity(id, out int quantity))
                return null;
            description = $"{card}. {quantity} available. {selected} of 5 selected";
        }

        if (!memory.Dword(DeckCursor, out uint current) || current != id ||
            !memory.Byte(ScreenFlags, out byte currentFlags) || (currentFlags & 8) == 0 ||
            !memory.Dword(ChosenCount, out uint currentSelected) || currentSelected != selected ||
            !memory.Read(DeckLayout, deckLayoutRecheck, deckLayoutRecheck.Length) ||
            !deckLayout.AsSpan().SequenceEqual(deckLayoutRecheck)) return null;
        return new MenuFocus(owner, cursor, (int)selected, description, context);
    }

    private MenuFocus? ReadMatch(MenuOwner owner)
    {
        if (!memory.Dword(Turn, out uint turn) || turn != 1 ||
            !memory.Byte(BoardInput, out byte input) || input != 1 ||
            !memory.Byte(BoardCursor, out byte zone) || zone is < 1 or > 3 ||
            !memory.Word(CursorPositions + (uint)zone * 4, out ushort column) ||
            !memory.Word(CursorPositions + (uint)zone * 4 + 2, out ushort row) ||
            !memory.Dword(Rules, out uint rules)) return null;

        bool open = (rules & 1) != 0;
        bool elemental = (rules & 0x80) != 0;
        var board = new BoardCard?[9];
        var hand = new BoardCard?[5];
        var opponent = new BoardCard?[5];
        int score = 0;
        int opponentCount = 0;
        for (uint i = 0; i < 10; i++)
        {
            uint address = FirstCard + i * 0x24;
            if (!memory.Read(address + 4, cardPosition, cardPosition.Length) || (cardPosition[0] & 1) == 0)
                return null;
            bool yours = (cardPosition[4] & 1) != 0;
            if (yours) score++;
            int area = cardPosition[8], x = cardPosition[9], y = cardPosition[10];
            if (area > 2 || y > 4 || (area == 2 && (x > 2 || y > 2))) return null;
            if (area == 0) opponentCount++;
            // The Open rule and the native face orientation govern what can be seen.
            if (area == 0 && (!open || !memory.Word(address + 0x16, out ushort facing) || facing != 0)) continue;
            if (!memory.Byte(address, out byte id) || id >= CardCount) return null;
            bool showModifier = area == 2 && elemental && memory.Byte(address + 1, out byte animation) && animation == 0;
            var card = new BoardCard(id, yours, showModifier);
            if (area == 2) board[y * 3 + x] = card;
            else (area == 1 ? hand : opponent)[y] = card;
        }

        string selection;
        if (zone == 3 && column < 3 && row < 3)
        {
            var card = board[row * 3 + column];
            string location = CellName(column, row);
            if (card is BoardCard placed && TryDescribePlaced(placed, column, row, out string label))
                selection = $"{location}. {OwnerName(placed)} {label}";
            else if (card == null)
            {
                if (!memory.Byte(BoardCells + 0x28u * row + 8u * column + 5, out byte element)) return null;
                selection = $"{location}, empty";
                if (ElementName(element) is string name) selection += ", " + name;
            }
            else return null;
        }
        else if (zone is 1 or 2 && row < 5)
        {
            var card = (zone == 2 ? hand : opponent)[row];
            string title = zone == 2 ? "Your card" : "Opponent card";
            if (zone == 1 && !open) selection = $"{title} {row + 1}, face down";
            else if (card is BoardCard focus && TryDescribe(focus.Id, out string label))
                selection = $"{title} {row + 1}. {label}";
            else return null;
        }
        else return null;

        var context = new List<string> { $"Your turn. Score {score} to {10 - score}." };
        if (!open) context.Add($"Opponent has {opponentCount} face-down {(opponentCount == 1 ? "card" : "cards")}.");
        else
        {
            var visibleHand = new List<string>();
            for (int i = 0; i < opponent.Length; i++)
            {
                if (opponent[i] is BoardCard card && TryDescribe(card.Id, out string label))
                    visibleHand.Add($"Card {i + 1}. {label}.");
            }
            if (visibleHand.Count != 0) context.Add("Opponent's hand. " + string.Join(" ", visibleHand));
        }
        for (int i = 0; i < board.Length; i++)
        {
            if (board[i] is BoardCard card && TryDescribePlaced(card, i % 3, i / 3, out string label))
                context.Add($"{CellName(i % 3, i / 3)}. {OwnerName(card)} {label}.");
        }
        if (!memory.Dword(Rules, out uint currentRules) || currentRules != rules ||
            !memory.Dword(Turn, out uint currentTurn) || currentTurn != turn ||
            !memory.Byte(BoardInput, out byte currentInput) || currentInput != input ||
            !memory.Byte(BoardCursor, out byte currentZone) || currentZone != zone ||
            !memory.Word(CursorPositions + (uint)zone * 4, out ushort currentColumn) || currentColumn != column ||
            !memory.Word(CursorPositions + (uint)zone * 4 + 2, out ushort currentRow) || currentRow != row)
            return null;

        return new MenuFocus(owner, column, row, selection, string.Join(" ", context));
    }

    private bool TryDescribePlaced(BoardCard card, int column, int row, out string description)
    {
        if (!TryDescribe(card.Id, out description)) return false;
        // The placed card displays its printed ranks and the cell's signed modifier.
        if (card.ShowModifier && memory.Read(BoardCells + (uint)(0x28 * row + 8 * column), boardCell, boardCell.Length) &&
            (boardCell[0] & 2) != 0 && boardCell[2] == card.Id)
        {
            if (boardCell[6] == 1) description += ". Elemental modifier plus one";
            if (boardCell[6] == 0xff) description += ". Elemental modifier minus one";
        }
        return true;
    }

    private MenuFocus? ReadOutcome(MenuOwner owner)
    {
        if (!memory.Dword(MatchScreen, out uint task) || task != 0x01dcdb88 ||
            !memory.Dword(task + 8, out uint update) || update != 0x00535d00 ||
            !memory.Byte(task + 0x10, out byte step) || step != 8 ||
            !memory.Dword(OutcomeBanner, out uint banner) || banner == 0 ||
            !memory.Byte(Outcome, out byte outcome) || outcome > 2) return null;
        int score = 0;
        for (uint i = 0; i < 10; i++)
        {
            if (!memory.Byte(FirstCard + i * 0x24 + 8, out byte color)) return null;
            score += color & 1;
        }
        if (!memory.Dword(OutcomeBanner, out uint current) || current != banner) return null;
        string result = outcome switch { 0 => "You lose", 1 => "You win", _ => "Draw" };
        return new MenuFocus(owner with { State = 8 }, 0, 0, $"{result}. Score {score} to {10 - score}.");
    }

    private MenuFocus? ReadTrade(MenuOwner owner)
    {
        if (memory.Dword(TradeTask, out uint receiptTask) && receiptTask == 1 &&
            memory.Dword(TradeTask + 8, out uint receiptUpdate) && receiptUpdate == TradeReceiptUpdate)
            return ReadTradeReceipt(owner);

        // The trade animation opens a passive information window and leaves
        // the previous Yes/No window in the engine's keyboard focus slot.
        MenuFocus? notice = text.ReadVisible(owner.Loop, 1);
        if (memory.Dword(TradeTask, out uint active) && active == 1 &&
            memory.Dword(TradeTask + 8, out uint update) && update == 0x00535550 &&
            memory.Word(TradeTask + 0xc, out ushort phase) && phase == 0x0101 &&
            memory.Byte(BoardInput, out byte input) && input == 1 &&
            memory.Word(TradeCursor, out ushort index) && index < 5 &&
            memory.Byte(TradeCards + (uint)index * 0x20, out byte id) && TryDescribe(id, out string card) &&
            memory.Byte(TradeCards + (uint)index * 0x20 + 0xa, out byte side) && side <= 1 &&
            memory.Dword(TradeOffer, out uint offer) && offer is > 0 and < 5 &&
            memory.Dword(TradeSelectedCount, out uint count) && count <= offer &&
            memory.Word(TradeCursor, out ushort current) && current == index)
        {
            string selected = side == 1 ? ", selected" : "";
            return new MenuFocus(owner, (int)index, (int)count,
                $"{card}{selected}. {count} of {offer} selected", notice?.Text);
        }
        return notice is MenuFocus line ? line with { Owner = owner } : null;
    }

    private MenuFocus? ReadTradeReceipt(MenuOwner owner)
    {
        // The renderer shows each transferred card in the same text buffer.
        // The receipt task identifies the side and ordinal of the card on screen.
        if (!memory.Dword(TradeTask + 0xc, out uint state) ||
            (state & 0xffff) is not (0x0101 or 0x0102) || (state >> 24) is < 1 or > 5 ||
            text.ReadVisible(owner.Loop, 1) is not { Owner.Update: TradeReceiptText } receipt ||
            !memory.Dword(TradeTask, out uint active) || active != 1 ||
            !memory.Dword(TradeTask + 8, out uint update) || update != TradeReceiptUpdate ||
            !memory.Dword(TradeTask + 0xc, out uint current) || current != state)
            return null;

        return receipt with { Owner = owner with { State = TradeReceiptState }, X = (int)(state & 0xff), Y = (int)(state >> 24) };
    }

    private bool TryGetCollectionQuantity(uint id, out int quantity)
    {
        quantity = 0;
        if (!memory.Byte(CollectionCounts + id, out byte count)) return false;
        if (id < 77)
        {
            quantity = count & 0x7f;
            return (count & 0x80) != 0;
        }

        uint rare = id - 77;
        quantity = count == 0xf0 ? 1 : 0;
        return memory.Byte(SeenRareCards + rare / 8, out byte seen) && (seen & (1 << (int)(rare % 8))) != 0;
    }

    internal bool TryDescribe(uint id, out string description)
    {
        description = null;
        if (id >= CardCount || !memory.Word(CardNames, out ushort count) || count != CardCount ||
            !memory.Word(CardNames + 2 + id * 2, out ushort offset) || offset is < 222 or > 4096 ||
            !text.TryReadLabel(CardNames + offset, out string name) ||
            !memory.Read(CardRanks + id * 8, attributes, attributes.Length)) return false;
        if (attributes[0] is < 1 or > 10 || attributes[1] is < 1 or > 10 ||
            attributes[2] is < 1 or > 10 || attributes[3] is < 1 or > 10) return false;

        description = $"{name}. Top {Rank(attributes[0])}, right {Rank(attributes[3])}, " +
            $"bottom {Rank(attributes[1])}, left {Rank(attributes[2])}";
        if (ElementName(attributes[4]) is string element) description += ", " + element;
        return true;
    }

    private static string Rank(byte value) => value == 10 ? "A" : value.ToString();
    private static string CellName(int column, int row) => $"Row {row + 1}, {Columns[column]}";
    private static string OwnerName(BoardCard card) => card.Yours ? "Your" : "Opponent's";
    private static string ElementName(byte mask)
    {
        for (int i = 0; i < Elements.Length; i++)
            if ((mask & (1 << i)) != 0) return Elements[i];
        return null;
    }

    private readonly record struct BoardCard(byte Id, bool Yours, bool ShowModifier);
}
