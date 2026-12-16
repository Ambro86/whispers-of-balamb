#include <Windows.h>
#include <MinHook.h>
#include <cstddef>
#include <cstdint>
#include <cstring>

namespace {
using GuestRoutine = void (__cdecl *)(uint32_t*);

// FFVIII_EFIGS.dll from Steam build 8131267. The managed loader verifies the
// image hash before it supplies the loaded image base.
constexpr uint32_t PageTableRva = 0x0188edd0;
constexpr uint32_t DrawMenuStackRva = 0x003a1680; // Guest 004be4d0
constexpr uint32_t DrawMenuTextRva = 0x0039fd30;  // Guest 004bde30
constexpr uint32_t DrawMenuGlyphRva = 0x0039fad0; // Guest 004bdd60
constexpr uint32_t DrawMenuNumberRva = 0x003301f0; // Guest 004a3400
constexpr uint32_t DrawMenuSmallTextRva = 0x00320780; // Guest 0049f850
constexpr uint32_t DrawPageTextRva = 0x003274b0;    // Guest 004a1200
constexpr uint32_t BattleFrameRva = 0x002a1c30;    // Guest 0047cf60
constexpr uint32_t BattleResultsRva = 0x0032c020;  // Guest 004a2690
constexpr uint32_t ResultsTextRva = 0x00326cd0;   // Guest 004a1020
constexpr uint32_t BattleTextRva = 0x00342ac0;     // Guest 004a7250
constexpr uint32_t BattleCursorRva = 0x003446f0;   // Guest 004a78e0
constexpr uint32_t BattleSpriteRva = 0x00385b10;   // Guest 004b77c0
constexpr uint32_t BattleCommandsRva = 0x0039bd90; // Guest 004bce10
constexpr uint32_t BattlePopupRva = 0x007ec150;    // Guest 005069b0
constexpr uint32_t GameContext = 0x01a79d88;
constexpr uint32_t MenuHead = 0x01d76b48;
constexpr uint32_t CursorCount = 0x01d76aa8;
constexpr uint32_t CursorQueue = 0x01d77080;
constexpr uint32_t TextPrimitiveQueue = 0x01d2b800;
constexpr uint32_t MenuPool = 0x01d76bc8;
constexpr uint32_t MenuStride = 0x78;
constexpr uint32_t BattleUi = 0x01d6d490;
constexpr uint32_t EngineMode = 0x01cd8fc6;
constexpr uint32_t ActiveBattleCharacter = 0x01d76844;
constexpr uint32_t BattleTargets = 0x01d76884;
constexpr uint32_t BattleCombatants = 0x01d27b10;
constexpr uint32_t BattleVisibleModels = 0x01d97704;
constexpr uint32_t BattleMainLoop = 0x0047cf60;
constexpr uint32_t BattleResultsLoop = 0x004a2690;
constexpr uint32_t VictoryContext = 0x01a78c88;
constexpr uint32_t StatusUpdate = 0x004ce080;
constexpr uint32_t StatusElementalDefense = 0x01d7d954;
constexpr uint32_t JunctionUpdate = 0x004da9b0;
constexpr uint32_t JunctionElementalDefense = 0x01cff194;
constexpr uint32_t MaxGlyphs = 1024;
constexpr uint32_t MaxCursors = 12;
constexpr uint32_t MaxBattlePopups = 24;

struct Cursor {
    int16_t x;
    int16_t y;
    uint8_t type;
    uint8_t reserved;
    uint16_t brightness;
};

struct Glyph {
    int16_t x;
    int16_t y;
    uint16_t cell;
    uint16_t palette;
    uint32_t run;
};

struct BattleTarget {
    int16_t x;
    int16_t y;
    uint8_t mask;
    uint8_t list;
};

struct BattlePopup {
    uint64_t time;
    uint16_t amount;
    uint8_t slot;
    uint8_t recovery;
    uint32_t combatant;
};

struct Frame {
    uint64_t time;
    uint32_t owner;
    uint32_t menu;
    uint32_t update;
    uint32_t state;
    uint32_t cursorCount;
    uint32_t glyphCount;
    Cursor cursors[MaxCursors];
    Glyph glyphs[MaxGlyphs];
    BattleTarget target;
    uint8_t elementalAbsorbMask;
    uint8_t reserved;
};

static_assert(sizeof(Cursor) == 8 && sizeof(Glyph) == 12);
static_assert(sizeof(BattleTarget) == 6 && sizeof(Frame) == 12424);
static_assert(sizeof(BattlePopup) == 16 && offsetof(BattlePopup, slot) == 10);
static_assert(offsetof(BattlePopup, combatant) == 12);
static_assert(offsetof(Frame, elementalAbsorbMask) == 12422);

const uint32_t* pages;
GuestRoutine originalDrawMenuStack;
GuestRoutine originalDrawMenuText;
GuestRoutine originalDrawMenuGlyph;
GuestRoutine originalDrawMenuNumber;
GuestRoutine originalDrawMenuSmallText;
GuestRoutine originalDrawPageText;
GuestRoutine originalBattleFrame;
GuestRoutine originalBattleResults;
GuestRoutine originalResultsText;
GuestRoutine originalBattleText;
GuestRoutine originalBattleCursor;
GuestRoutine originalBattleSprite;
GuestRoutine originalBattleCommands;
GuestRoutine originalBattlePopup;
SRWLOCK frameLock = SRWLOCK_INIT;
SRWLOCK popupLock = SRWLOCK_INIT;
Frame lastFrame{};
BattlePopup battlePopups[MaxBattlePopups]{};
uint32_t battlePopupCount;
volatile LONG enabled;
__declspec(thread) Frame* drawing;
__declspec(thread) bool drawingBattle;
__declspec(thread) bool drawingHand;
__declspec(thread) uint32_t textRun;

bool readGuest(uint32_t address, void* target, size_t count) noexcept {
    if (address < 0x00400000 || address >= 0x80000000 || count > 0x80000000 - address) {
        return false;
    }
    auto* output = static_cast<uint8_t*>(target);
    __try {
        while (count != 0) {
            const size_t offset = address & 0xfff;
            const size_t remaining = 0x1000 - offset;
            const size_t part = count < remaining ? count : remaining;
            const uint32_t page = pages[address >> 12];
            if (page == 0) return false;
            std::memcpy(output, reinterpret_cast<const void*>(page + offset), part);
            output += part;
            address += static_cast<uint32_t>(part);
            count -= part;
        }
        return true;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return false;
    }
}

template <typename T> T valueAt(uint32_t address) noexcept {
    T result{};
    readGuest(address, &result, sizeof(result));
    return result;
}

void captureGlyphs(Frame& frame, uint32_t first, uint32_t end, uint32_t run, bool battle = false) noexcept {
    // The menu renderer writes a PS1-style sprite command per drawn glyph.
    // Read only those commands it emitted. This accounts for horizontal
    // clipping and for text buffers that end in engine formatting controls.
    if (first == 0 || end <= first || end - first > 0x4000) return;
    uint32_t commands[0x4000 / sizeof(uint32_t)];
    const uint32_t size = end - first;
    if ((size & 3) != 0 || !readGuest(first, commands, size)) return;
    const uint32_t spriteWords = battle ? 6 : 5;
    for (uint32_t i = 0; i < size / 4;) {
        const uint32_t words = (commands[i] >> 24) + 1;
        if (words > size / 4 - i) break;
        if (words == spriteWords && commands[i + words - 1] == 0x000c000c &&
            (!battle || commands[i + 1] == 0xe100041f)) {
            const uint32_t xy = commands[i + words - 3];
            const uint32_t uv = commands[i + words - 2];
            const uint32_t u = uv & 0xff;
            const uint32_t v = (uv >> 8) & 0xff;
            const auto x = static_cast<int16_t>(xy & 0xffff);
            const auto y = static_cast<int16_t>(xy >> 16);
            if (u % 12 == 0 && v % 12 == 0 && u / 12 < 21 && v / 12 < 12 &&
                x >= -8 && x < 384 && y >= 0 && y < 240 && frame.glyphCount < MaxGlyphs) {
                frame.glyphs[frame.glyphCount++] = {
                    x, y, static_cast<uint16_t>((v / 12) * 21 + u / 12),
                    static_cast<uint16_t>(uv >> 16), run
                };
            }
        }
        i += words;
    }
}

void publish(Frame& destination, Frame& frame) noexcept {
    frame.time = GetTickCount64();
    if (TryAcquireSRWLockExclusive(&frameLock)) {
        destination = frame;
        ReleaseSRWLockExclusive(&frameLock);
    }
}

void __cdecl drawMenuText(uint32_t* cpu) {
    Frame* frame = drawing;
    if (frame == nullptr) {
        originalDrawMenuText(cpu);
        return;
    }

    // WEEP stores guest ESP in CPU slot 11 and the guest return value in
    // slot 0. The second guest argument points at the first draw command.
    const uint32_t first = valueAt<uint32_t>(cpu[11] + 8);
    const uint32_t run = ++textRun;
    originalDrawMenuText(cpu);
    captureGlyphs(*frame, first, cpu[0], run);
}

void __cdecl drawMenuGlyph(uint32_t* cpu) {
    Frame* frame = drawing;
    if (frame == nullptr) {
        originalDrawMenuGlyph(cpu);
        return;
    }

    const uint32_t first = valueAt<uint32_t>(cpu[11] + 8);
    originalDrawMenuGlyph(cpu);
    captureGlyphs(*frame, first, first + 20, ++textRun);
}

void __cdecl drawMenuNumber(uint32_t* cpu) {
    Frame* frame = drawing;
    if (frame == nullptr) {
        originalDrawMenuNumber(cpu);
        return;
    }

    const uint32_t first = valueAt<uint32_t>(cpu[11] + 8);
    originalDrawMenuNumber(cpu);
    captureGlyphs(*frame, first, cpu[0], ++textRun);
}

void __cdecl drawMenuSmallText(uint32_t* cpu) {
    Frame* frame = drawing;
    if (frame != nullptr) {
        // The numeric font uses the menu sprite atlas rather than sysfnt.
        // The renderer forwards codes 20h through 2Fh to atlas sprites 100h
        // through 10Fh, advancing by eight pixels for each printable cell.
        const uint32_t sp = cpu[11];
        int x = valueAt<int32_t>(sp + 12);
        const int y = valueAt<int32_t>(sp + 16);
        const uint32_t text = valueAt<uint32_t>(sp + 20);
        const uint32_t atlas = valueAt<uint32_t>(0x01d2bae8);
        const uint32_t color = valueAt<uint32_t>(sp + 24);
        if (text != 0 && atlas != 0 && x >= -128 && x < 384 && y >= 0 && y < 240 && color < 16) {
            const uint32_t run = ++textRun;
            for (uint32_t i = 0; i < 24 && x < 384; ++i) {
                const uint8_t code = valueAt<uint8_t>(text + i);
                if (code == 0) break;
                if (code < 0x19) continue;
                if (code < 0x20) {
                    ++i;
                } else if (code < 0x30 && x >= -8 && frame->glyphCount < MaxGlyphs &&
                    valueAt<uint16_t>(atlas + 6 + 4 * (code + 0xe0)) != 0) {
                    frame->glyphs[frame->glyphCount++] = {
                        static_cast<int16_t>(x), static_cast<int16_t>(y), static_cast<uint16_t>(code - 0x20),
                        static_cast<uint16_t>(0x3812 + color * 0x40), run
                    };
                }
                x += 8;
            }
        }
    }
    originalDrawMenuSmallText(cpu);
}

void __cdecl drawMenuStack(uint32_t* cpu) {
    if (InterlockedCompareExchange(&enabled, 0, 0) == FALSE || drawing != nullptr) {
        originalDrawMenuStack(cpu);
        return;
    }

    const uint32_t context = valueAt<uint32_t>(GameContext);
    const uint32_t owner = valueAt<uint32_t>(context + 0xb40);
    const uint32_t menu = valueAt<uint32_t>(MenuHead);
    if (menu < MenuPool || menu >= MenuPool + 10 * MenuStride || (menu - MenuPool) % MenuStride != 0 ||
        valueAt<uint8_t>(menu + 0x12) != 1) {
        originalDrawMenuStack(cpu);
        return;
    }

    Frame frame{};
    frame.owner = owner;
    frame.menu = menu;
    frame.update = valueAt<uint32_t>(menu + 8);
    frame.state = valueAt<uint16_t>(menu + 0x10);
    const auto count = valueAt<uint16_t>(CursorCount);
    if (count > 0 && count <= MaxCursors && readGuest(CursorQueue, frame.cursors, count * sizeof(Cursor))) {
        frame.cursorCount = count;
    }

    drawing = &frame;
    textRun = 0;
    originalDrawMenuStack(cpu);
    drawing = nullptr;

    uint32_t elementalDefense = 0;
    if (frame.update == StatusUpdate && frame.state == 3 && valueAt<uint8_t>(menu + 0x39) == 1) {
        elementalDefense = StatusElementalDefense;
    } else if (frame.update == JunctionUpdate && (frame.state == 0x34 || frame.state == 0x3b) &&
        valueAt<uint8_t>(menu + 0x42) == 6 && valueAt<uint16_t>(menu + 0x36) == 0) {
        const auto cell = valueAt<uint8_t>(menu + 0x58);
        if (cell >= 6 && cell <= 9) elementalDefense = JunctionElementalDefense;
    }
    // Both elemental defense panels use these same words for their
    // percentages and green absorption stars.
    uint16_t affinity[8]{};
    if (elementalDefense != 0 && readGuest(elementalDefense, affinity, sizeof(affinity))) {
        for (uint8_t i = 0; i < 8; ++i) {
            if (affinity[i] > 900) frame.elementalAbsorbMask |= static_cast<uint8_t>(1u << i);
        }
    }
    publish(lastFrame, frame);
}

void __cdecl drawBattleText(uint32_t* cpu) {
    Frame* frame = drawingBattle ? drawing : nullptr;
    if (frame == nullptr) {
        originalBattleText(cpu);
        return;
    }

    const uint32_t first = valueAt<uint32_t>(cpu[11] + 8);
    const uint32_t run = ++textRun;
    originalBattleText(cpu);
    captureGlyphs(*frame, first, cpu[0], run, true);
}

void __cdecl drawResultsText(uint32_t* cpu) {
    Frame* frame = drawing;
    if (frame == nullptr || frame->owner != BattleResultsLoop) {
        originalResultsText(cpu);
        return;
    }

    const uint32_t first = valueAt<uint32_t>(cpu[11] + 8);
    const uint32_t run = ++textRun;
    originalResultsText(cpu);
    captureGlyphs(*frame, first, cpu[0], run, true);
}

void __cdecl drawPageText(uint32_t* cpu) {
    Frame* frame = drawing;
    if (frame == nullptr) {
        originalDrawPageText(cpu);
        return;
    }

    const uint32_t queue = valueAt<uint32_t>(TextPrimitiveQueue);
    const uint32_t first = valueAt<uint32_t>(queue);
    const uint32_t run = ++textRun;
    originalDrawPageText(cpu);
    if (queue != 0 && queue == valueAt<uint32_t>(TextPrimitiveQueue))
        captureGlyphs(*frame, first, valueAt<uint32_t>(queue), run | 0x80000000u, true);
}

void __cdecl drawBattleSprite(uint32_t* cpu) {
    Frame* frame = drawingHand ? drawing : nullptr;
    if (frame != nullptr) {
        const uint32_t stack = cpu[11];
        const auto sprite = valueAt<uint16_t>(stack + 12);
        const auto x = valueAt<int16_t>(stack + 16);
        const auto y = valueAt<int16_t>(stack + 20);
        if (x >= -32 && x < 384 && y >= 0 && y < 240) {
            uint32_t battle = valueAt<uint32_t>(BattleUi);
            bool partyTarget = sprite == 0 && battle != 0 && valueAt<uint8_t>(battle + 0x2b) != 0xff &&
                valueAt<int16_t>(battle + 0x54) == x && valueAt<int16_t>(battle + 0x56) == y;
            if (sprite == 0 && !partyTarget && frame->cursorCount < MaxCursors)
                frame->cursors[frame->cursorCount++] = {x, y, 0, 0, 0x1000};
            if (sprite == 1 || partyTarget) {
                frame->target.x = x;
                frame->target.y = y;
                frame->target.mask = valueAt<uint8_t>(BattleTargets);
            }
        }
    }
    originalBattleSprite(cpu);
}

void __cdecl drawBattleCursor(uint32_t* cpu) {
    drawingHand = drawingBattle;
    originalBattleCursor(cpu);
    drawingHand = false;
}

void __cdecl drawBattleCommands(uint32_t* cpu) {
    Frame* frame = drawing;
    const uint32_t battle = drawingBattle ? valueAt<uint32_t>(BattleUi) : 0;
    if (battle != 0 && frame != nullptr && valueAt<uint8_t>(battle + 0x2d) == 2) {
        // The engine still submits the command window behind the foreground
        // list. Its text is covered even when the list has no entries.
        frame->target.list = 1;
        drawing = nullptr;
        originalBattleCommands(cpu);
        drawing = frame;
        return;
    }
    originalBattleCommands(cpu);
}

void __cdecl drawBattlePopup(uint32_t* cpu) {
    // The first draw still has the combatant slot. The renderer replaces it
    // with screen coordinates and advances the popup age as it submits glyphs.
    const uint32_t task = drawingBattle ? valueAt<uint32_t>(cpu[11] + 4) : 0;
    uint8_t data[16]{};
    bool firstDraw = task != 0 && readGuest(task + 0xc, data, sizeof(data)) && data[1] == 0;
    originalBattlePopup(cpu);
    if (!firstDraw || data[0] > 1 || data[12] >= 8 || data[13] != 0 ||
        valueAt<uint8_t>(task + 0xd) != 1) return;

    // These are the native font codes for the digits in the drawn HP number.
    uint32_t amount = 0;
    uint32_t digit = 4;
    for (; digit < 9 && data[digit] != 0; ++digit) {
        if (data[digit] < 0x38 || data[digit] > 0x41) return;
        amount = 10 * amount + data[digit] - 0x38;
    }
    if (digit == 4 || data[digit] != 0 || amount > 65535) return;

    const uint8_t slot = data[12];
    // Enemy and guest combatants have a descriptor owned by the drawn model.
    const uint32_t combatant = slot >= 3 && (valueAt<uint8_t>(BattleVisibleModels) & (1u << slot)) != 0
        ? valueAt<uint32_t>(BattleCombatants + slot * 0xd0u) : 0;
    AcquireSRWLockExclusive(&popupLock);
    if (battlePopupCount == MaxBattlePopups) {
        std::memmove(battlePopups, battlePopups + 1, (MaxBattlePopups - 1) * sizeof(BattlePopup));
        --battlePopupCount;
    }
    battlePopups[battlePopupCount++] = {GetTickCount64(), static_cast<uint16_t>(amount), slot, data[0], combatant};
    ReleaseSRWLockExclusive(&popupLock);
}

void __cdecl drawBattleFrame(uint32_t* cpu) {
    if (InterlockedCompareExchange(&enabled, 0, 0) == FALSE || drawing != nullptr) {
        originalBattleFrame(cpu);
        return;
    }

    const uint32_t context = valueAt<uint32_t>(GameContext);
    const uint32_t owner = valueAt<uint32_t>(context + 0xb40);
    if (owner != BattleMainLoop) {
        originalBattleFrame(cpu);
        return;
    }

    Frame frame{};
    frame.owner = owner;
    frame.update = BattleUi;
    drawing = &frame;
    drawingBattle = true;
    textRun = 0;
    originalBattleFrame(cpu);
    drawingBattle = false;
    drawing = nullptr;

    frame.menu = valueAt<uint32_t>(BattleUi);
    frame.state = static_cast<uint32_t>(valueAt<uint16_t>(EngineMode)) << 16 |
        static_cast<uint32_t>(valueAt<uint8_t>(frame.menu + 0x2d)) << 8 |
        valueAt<uint8_t>(ActiveBattleCharacter);
    if (frame.menu != 0) publish(lastFrame, frame);
}

void __cdecl drawBattleResults(uint32_t* cpu) {
    if (InterlockedCompareExchange(&enabled, 0, 0) == FALSE || drawing != nullptr) {
        originalBattleResults(cpu);
        return;
    }

    const uint32_t context = valueAt<uint32_t>(GameContext);
    if (valueAt<uint32_t>(context + 0xb40) != BattleResultsLoop) {
        originalBattleResults(cpu);
        return;
    }

    Frame frame{};
    frame.owner = BattleResultsLoop;
    frame.menu = VictoryContext;
    frame.update = BattleResultsLoop;
    drawing = &frame;
    textRun = 0;
    originalBattleResults(cpu);
    drawing = nullptr;
    frame.state = valueAt<uint16_t>(VictoryContext + 0x22);
    publish(lastFrame, frame);
}

}

extern "C" int __cdecl FF8MenuCaptureStart(HMODULE engine) {
    if (engine == nullptr) return -1;
    const auto* image = reinterpret_cast<uint8_t*>(engine);
    auto* stack = const_cast<uint8_t*>(image + DrawMenuStackRva);
    auto* text = const_cast<uint8_t*>(image + DrawMenuTextRva);
    auto* glyph = const_cast<uint8_t*>(image + DrawMenuGlyphRva);
    auto* number = const_cast<uint8_t*>(image + DrawMenuNumberRva);
    auto* smallText = const_cast<uint8_t*>(image + DrawMenuSmallTextRva);
    auto* pageText = const_cast<uint8_t*>(image + DrawPageTextRva);
    auto* battle = const_cast<uint8_t*>(image + BattleFrameRva);
    auto* results = const_cast<uint8_t*>(image + BattleResultsRva);
    auto* resultsText = const_cast<uint8_t*>(image + ResultsTextRva);
    auto* battleText = const_cast<uint8_t*>(image + BattleTextRva);
    auto* battleCursor = const_cast<uint8_t*>(image + BattleCursorRva);
    auto* battleSprite = const_cast<uint8_t*>(image + BattleSpriteRva);
    auto* battleCommands = const_cast<uint8_t*>(image + BattleCommandsRva);
    constexpr uint8_t stackPrologue[] = {0x55, 0x8b, 0xec, 0x56, 0x8b, 0x75, 0x08};
    constexpr uint8_t textPrologue[] = {0x55, 0x8b, 0xec, 0xa1};
    constexpr uint8_t battlePrologue[] = {0x55, 0x8b, 0xec, 0x83, 0xec, 0x08, 0x56};
    constexpr uint8_t battleTextPrologue[] = {0x55, 0x8b, 0xec, 0x83, 0xec, 0x08, 0x56, 0x8b, 0x75, 0x08};
    constexpr uint8_t battleSpritePrologue[] = {0x55, 0x8b, 0xec, 0x56, 0x6a, 0x0c};
    constexpr uint8_t battleCommandsPrologue[] = {0x55, 0x8b, 0xec, 0x56, 0x8b, 0x75, 0x08, 0x68, 0x40, 0x68, 0xd7, 0x01};
    constexpr uint8_t resultsPrologue[] = {0x55, 0x8b, 0xec, 0x83, 0xec, 0x08, 0x57, 0x68};
    if (std::memcmp(stack, stackPrologue, sizeof(stackPrologue)) != 0 ||
        std::memcmp(text, textPrologue, sizeof(textPrologue)) != 0 ||
        std::memcmp(glyph, textPrologue, sizeof(textPrologue)) != 0 ||
        std::memcmp(number, textPrologue, sizeof(textPrologue)) != 0 ||
        std::memcmp(smallText, textPrologue, sizeof(textPrologue)) != 0 ||
        std::memcmp(pageText, stackPrologue, sizeof(stackPrologue)) != 0 ||
        std::memcmp(battle, battlePrologue, sizeof(battlePrologue)) != 0 ||
        std::memcmp(results, resultsPrologue, sizeof(resultsPrologue)) != 0 ||
        std::memcmp(resultsText, battleTextPrologue, sizeof(battleTextPrologue)) != 0 ||
        std::memcmp(battleText, battleTextPrologue, sizeof(battleTextPrologue)) != 0 ||
        std::memcmp(battleCursor, stackPrologue, sizeof(stackPrologue)) != 0 ||
        std::memcmp(battleSprite, battleSpritePrologue, sizeof(battleSpritePrologue)) != 0 ||
        std::memcmp(battleCommands, battleCommandsPrologue, sizeof(battleCommandsPrologue)) != 0) return -2;

    pages = reinterpret_cast<const uint32_t*>(image + PageTableRva);
    MH_STATUS status = MH_Initialize();
    if (status != MH_OK) return status;
    status = MH_CreateHook(stack, &drawMenuStack, reinterpret_cast<void**>(&originalDrawMenuStack));
    if (status == MH_OK) {
        status = MH_CreateHook(text, &drawMenuText, reinterpret_cast<void**>(&originalDrawMenuText));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(glyph, &drawMenuGlyph, reinterpret_cast<void**>(&originalDrawMenuGlyph));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(number, &drawMenuNumber, reinterpret_cast<void**>(&originalDrawMenuNumber));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(smallText, &drawMenuSmallText, reinterpret_cast<void**>(&originalDrawMenuSmallText));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(pageText, &drawPageText, reinterpret_cast<void**>(&originalDrawPageText));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(battle, &drawBattleFrame, reinterpret_cast<void**>(&originalBattleFrame));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(results, &drawBattleResults, reinterpret_cast<void**>(&originalBattleResults));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(resultsText, &drawResultsText, reinterpret_cast<void**>(&originalResultsText));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(battleText, &drawBattleText, reinterpret_cast<void**>(&originalBattleText));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(battleCursor, &drawBattleCursor, reinterpret_cast<void**>(&originalBattleCursor));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(battleSprite, &drawBattleSprite, reinterpret_cast<void**>(&originalBattleSprite));
    }
    if (status == MH_OK) {
        status = MH_CreateHook(battleCommands, &drawBattleCommands, reinterpret_cast<void**>(&originalBattleCommands));
    }
    if (status == MH_OK) status = MH_QueueEnableHook(stack);
    if (status == MH_OK) status = MH_QueueEnableHook(text);
    if (status == MH_OK) status = MH_QueueEnableHook(glyph);
    if (status == MH_OK) status = MH_QueueEnableHook(number);
    if (status == MH_OK) status = MH_QueueEnableHook(smallText);
    if (status == MH_OK) status = MH_QueueEnableHook(pageText);
    if (status == MH_OK) status = MH_QueueEnableHook(battle);
    if (status == MH_OK) status = MH_QueueEnableHook(results);
    if (status == MH_OK) status = MH_QueueEnableHook(resultsText);
    if (status == MH_OK) status = MH_QueueEnableHook(battleText);
    if (status == MH_OK) status = MH_QueueEnableHook(battleCursor);
    if (status == MH_OK) status = MH_QueueEnableHook(battleSprite);
    if (status == MH_OK) status = MH_QueueEnableHook(battleCommands);
    if (status == MH_OK) status = MH_ApplyQueued();
    if (status != MH_OK) return status;

    InterlockedExchange(&enabled, TRUE);
    return 0;
}

extern "C" void __cdecl FF8MenuCaptureStop() {
    // The helper stays loaded in the game process. Any in-flight detour can
    // return normally after the worker stops reading observations.
    InterlockedExchange(&enabled, FALSE);
}

extern "C" int __cdecl FF8BattlePopupsStart(HMODULE engine) {
    if (engine == nullptr || InterlockedCompareExchange(&enabled, 0, 0) == FALSE) return -1;
    auto* address = reinterpret_cast<uint8_t*>(engine) + BattlePopupRva;
    constexpr uint8_t prologue[] = {0x55, 0x8b, 0xec, 0x56, 0x8b, 0x75, 0x08, 0x68, 0xc4, 0x99, 0xd9, 0x01};
    if (std::memcmp(address, prologue, sizeof(prologue)) != 0) return -2;
    const auto status = MH_CreateHook(address, &drawBattlePopup, reinterpret_cast<void**>(&originalBattlePopup));
    return status == MH_OK ? MH_EnableHook(address) : status;
}

extern "C" int __cdecl FF8BattlePopupsRead(BattlePopup* destination, uint32_t size) {
    if (destination == nullptr || size != sizeof(battlePopups) || !TryAcquireSRWLockExclusive(&popupLock)) return 0;
    const uint32_t count = battlePopupCount;
    std::memcpy(destination, battlePopups, count * sizeof(BattlePopup));
    battlePopupCount = 0;
    ReleaseSRWLockExclusive(&popupLock);
    return static_cast<int>(count);
}

extern "C" int __cdecl FF8MenuCaptureRead(Frame* destination, uint32_t size) {
    if (destination == nullptr || size != sizeof(Frame) || !TryAcquireSRWLockShared(&frameLock)) return 0;
    *destination = lastFrame;
    ReleaseSRWLockShared(&frameLock);
    return destination->time == 0 ? 0 : 1;
}
