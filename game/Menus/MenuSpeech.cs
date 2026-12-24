using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ff8.Accessibility.Navigation;
using Ff8.Launcher.Accessibility;
using static Ff8.Accessibility.Menus.MenuFrameReader;

namespace Ff8.Accessibility.Menus;

internal sealed class MenuSpeech
{
    private const uint GameContext = 0x01a79d88;
    private const uint ActiveLoop = 0xb40;
    private const uint MenuHead = 0x01d76b48;
    private const uint MenuPhase = 0x01d2a280;
    private const uint TitleLoop = 0x004a24b0;
    private const uint StartupLoop = 0x004703b0;
    private const uint HostedMenuLoop = 0x004a22c0;
    private const uint FieldLoop = 0x0046fee0;
    private const uint PartyMenuUpdate = 0x004c0cf0;
    private const uint TutorialUpdate = 0x004c9cb0;
    private const uint StatusMenuUpdate = 0x004ce080;
    private const uint JunctionUpdate = 0x004da9b0;
    private const uint ItemMenuUpdate = 0x004f81f0;
    private const uint ItemTabSelection = 3;
    private const uint ItemAbilityCapacity = 0x13;
    private const uint ItemForgetAbilityConfirmation = 0x4b;
    private const uint BattleItemOrderSource = 0x1e;
    private const uint BattleItemOrderDestination = 0x24;
    private const uint BattleItemOrderEntries = 0x01d8dff4;
    private const uint ConfigUpdate = 0x004ede90;
    private const uint CardAlbumUpdate = 0x004ef6f0;
    private const uint SaveLoadUpdate = 0x004e3090;
    private const uint NameInputUpdate = 0x004e6990;
    private const uint ItemShopUpdate = 0x004ebe40;
    private const uint JunkShopUpdate = 0x004ea890;
    private const uint SaveBlockStatus = 0x01d8cb30;
    private const uint QueryWindowPosition = 0x01d772e8;
    private const uint QueryOptionPosition = 0x01d772f8;
    private const uint BattleUi = 0x01d6d490;
    private const uint BattleLoop = 0x0047cf60;
    private const uint BattleResultsLoop = 0x004a2690;
    private const uint WorldMapLoop = 0x0053f0f0;
    private const uint WorldMapDisplay = 0x00c75cf8;
    private const uint WorldMapPaused = 0x02036ae0;
    private const uint PauseMenuState = 0x01d2b004;
    private const uint CurrentField = 0x01cd2fc0;
    private const uint PreviousField = 0x01cfea0c;
    private const uint StoryProgress = 0x01cfeab8;
    internal const ushort OpeningHallway = 229;
    private const uint HallwayStep = 0x01cfedba;
    private const ushort RagnarokCockpit = 828;
    private const uint DolletPaintingProgress = 0x01cfebce;
    private const uint DelingStudyFlags = 0x01cfeb09;
    private const uint FieldFlow = 0x01ce4a64;
    private const uint FieldTransition = 0x01ce4760;
    private const uint FieldControlOff = 0x01ce4775;
    private const uint FieldPlayerIndex = 0x01cd8fd0;
    private const uint FieldActors = 0x01d9cf88;
    private const uint FieldActorCount = 0x01d9d019;
    private const uint FieldActorSize = 612;
    private const uint FieldHeldButtons = 0x01ce48b0;
    private const uint FieldBackgrounds = 0x01d9cf8c;
    private const uint FieldBackgroundCount = 0x01d9d0e8;
    private const uint FieldActorSlots = 0x01d9cdc8;
    private const uint FieldLineCount = 0x01d9d0e0;
    private const uint FieldEntities = 0x01d9d020;
    private const uint BackgroundSize = 436;
    private const uint BackgroundFlags = 0x160;
    private const uint BackgroundFrame = 0x188;
    private const ushort ResearchCoreField = 846;
    private const ushort TrabiaClassroom = 889;
    private const uint BalambChaseState = 0x01cfec3e;
    private const uint FieldModelInstances = 0x01dcb340;
    private const uint ChocoWhisSelection = 0x01cfedb8;
    private const uint FieldBarDefinition = 0x01d9cf58;
    private const ushort MissileTerminal = 773;
    private const uint MissileRatioScroll = 0x01ce47c0;
    private const uint TombMarkerScrollX = 0x01ce47ac;
    private const uint TombMarkerScrollY = 0x01ce47ae;
    private const uint GardenDirectoryMode = 0x01cfeb6a;
    private const uint GardenDirectorySelection = 0x01cfedb8;
    private const ushort GardenDirectoryField = 177;
    private const ushort StudyPanelHome = 235, StudyPanelFestival = 236;
    private const uint StudyPanelSelection = 0x01cfedb8;
    private const uint StudyPanelInputState = 0x01cfedb9;
    private const uint StudyPanelLagunaLink = 0x01cfedba;
    private const uint EstharDirectorySelection = 0x01cfedc2;
    private const uint EstharLaterDirectorySelection = 0x01cfedbd;
    private const uint VictoryContext = 0x01a78c88;
    private const uint BattleCommandEntries = 0x01d76834;
    private const ushort BattleUnavailablePalette = 0x3812;
    private const uint BattleCommandRow = 0x01d76843;
    private const uint ActiveBattleCharacter = 0x01d76844;
    private const uint LimitCommandSlide = 0x01d7684a;
    private const uint BattleTargets = 0x01d76884;
    private const uint BattleSelectableCombatants = 0x01d97704;
    private const uint BattleEncounter = 0x01cff6e0;
    private const uint BattleModels = 0x01d972c0;
    private const int BattleModelSize = 0x9c;
    private const ushort UltimeciaEncounter = 511;
    private const uint BattlePartyHud = 0x01d76928;
    private const uint BattleStatusWidth = 0x01d76a72;
    private const uint BattleStatusScroll = 0x01d76a74;
    private const uint BattleStatusMode = 0x01d76a76;
    private const uint BattleCombatants = 0x01d27b10;
    private const uint BattleInvincibleStatus = 0x00000800;
    private const uint EngineMode = 0x01cd8fc6;
    private const uint CountdownVisible = 0x01d2b813;
    private const uint CountdownTime = 0x01cfe92c;
    private const uint PandoraPhase = 0x01cfec58;
    private const uint PandoraMapShown = 0x01cfec67;
    private const uint FieldBars = 0x01d2bab2;
    private const ushort RubyDragonDuel = 948;
    private const ushort PrisonBridge = 809;
    private const ushort OdinTower = 285;
    private const uint OdinCodePosition = 0x01cfedbb;
    private const ushort SpaceRescueField = 878;
    private const uint SpaceRescueFinished = 0x01cfedc3;
    private static readonly string[] GardenDirectoryLabels =
    {
        "Dormitory", "Cafeteria", "Parking", "Quad", "Training Center", "Infirmary", "Library", "Front Gate"
    };
    private static readonly string[] EstharDirectoryLabels =
    {
        "Yes", "No", "Rinrin's Store, Pet Shop", "Cloud's Shop, Item Shop",
        "Johnny's Shop, Item Shop", "Don Juan's Shop, Junk Shop", "Karen's Store, Book Store", "Cheryl's Store", "Exit"
    };

    private readonly GuestMemory memory;
    private readonly MenuCapture capture;
    private readonly TextWindowReader windows;
    private readonly TripleTriadSpeech cards;
    private readonly TrainPatrolSpeech trainPatrol;
    private readonly PcSettingsSpeech pcSettings;
    private readonly AccessibilityMenu accessibility;
    internal bool SettingsVisible { get; private set; }
    internal bool InField { get; private set; }
    internal bool CanDescribeRoom { get; private set; }
    internal bool CanBrowseNavigation { get; private set; }
    internal bool DrivingHelpSeen { get; private set; }
    internal string VisibleEnemy { get; private set; }
    private readonly PartyMenuDetails partyDetails;
    private readonly BattleActionSpeech battleAction;
    private readonly GunbladeCue gunblade = new();
    private readonly BattlePartySpeech battleParty;
    private MenuOwner? partyFrame;
    private readonly UfoFlyoverSpeech ufoFlyover;
    private readonly NorgOrbSpeech norgOrbs;
    private readonly LauncherSpeech speech;
    private readonly Action<bool> triggerCue;
    private readonly byte[] battleItemPage = new byte[4];
    private readonly byte[] frame = new byte[MenuCapture.FrameSize];
    private readonly byte[] battlePopups = new byte[MenuCapture.BattlePopupSize * MenuCapture.MaxBattlePopups];
    private readonly byte[] ultimeciaBodyModels = new byte[BattleModelSize + 5];
    private MenuFocus? candidate;
    private MenuFocus? spoken;
    private MenuFocus? spokenMenu;
    private long stableSince;
    private long lastMenu;
    private long retryAfter;
    private int countdownBand = -1;
    private int countdownSeconds = -1;
    private long countdownRetryAfter;
    private readonly byte[] coreShade = new byte[0x11];
    private bool? spokenCoreLight;
    private bool? cuedCoreLight;
    private long coreDarkSince = -1;
    private long coreLightRetryAfter;
    private int spokenCoffinLids = -1;
    private long coffinRetryAfter;
    private bool spokeIrvinePreview;
    private long irvinePreviewRetryAfter;
    private int spokenTrabiaMonitorFrames;
    private readonly byte[] dogCamera = new byte[40];
    private readonly byte[] dogRoot = new byte[12];
    private (uint Owner, int X, int Y)? dogPosition;
    private ushort dogField;
    private bool spokeDogRun;
    private (ushort Field, byte Previous, byte Highlighted)? chocoWhisChoice;
    private string spokenPandoraContact;
    private long pandoraRetryAfter;
    private string spokenBattleNotice;
    private int spokenSonarSignal;
    private long battleNoticeRetryAfter;
    private readonly string[] announcedInvincibility = new string[3];
    private long invincibilityRetryAfter;
    private string spokenBattleStatus;
    private long battleStatusRetryAfter;
    internal TrainInput TrainInput { get; } = new();
    private bool trainDiagramSpoken;
    private bool observedGlassInCase;
    private long glassRetryAfter;
    private int observedClosedGrates;
    private ushort grateField;
    private long grateRetryAfter;
    private readonly byte[] fieldBars = new byte[32];
    private (ushort Field, int Player, int Opponent)? spokenDuelHealth;
    private readonly byte[] dragonCamera = new byte[40];
    private readonly byte[] dragonRoot = new byte[12];
    private bool rubyDuelFastPolling;
    private bool flyingDuelFastPolling;
    private bool tradeFastPolling;
    private (byte Animation, ushort Start)? flyingSoldierPose;
    private readonly byte[] flyingSoldierCamera = new byte[40];
    private readonly byte[] flyingSoldierRoot = new byte[12];
    private int rubyDragonPose;
    private readonly byte[] rescueCamera = new byte[40];
    private readonly byte[] rescueRoot = new byte[12];
    private string rescuePosition;
    private string spokenRescuePosition;
    private long rescueStableSince;
    private long rescueRetryAfter;

    private readonly MenuFocus?[] ragnarokCaptions = new MenuFocus?[3];
    private bool readingRagnarokCaptions;
    private long ragnarokRetryAfter;

    private readonly MenuFocus?[] hallwayCaptions = new MenuFocus?[2];
    private byte? hallwayStep;
    private long hallwayRetryAfter;
    private uint hallwayPlayerX;
    private bool hallwayPromptSpoken;
    private string hallwayPrompt;

    private readonly HashSet<string> spokenScanPages = new(StringComparer.Ordinal);
    private bool readingBattleScan;
    private string spokenScanIntroduction;
    private long scanRetryAfter;

    internal bool NeedsFastPolling => accessibility?.Available == true || gunblade.Pending || battleAction.NeedsFastPolling || rubyDuelFastPolling || flyingDuelFastPolling ||
        tradeFastPolling || readingRagnarokCaptions;

    internal MenuSpeech(GuestMemory memory, MenuCapture capture, LauncherSpeech speech, Action<bool> triggerCue = null,
        AccessibilityMenu accessibility = null)
    {
        this.accessibility = accessibility;
        this.memory = memory;
        this.capture = capture;
        windows = new TextWindowReader(memory);
        cards = new TripleTriadSpeech(memory, windows);
        trainPatrol = new TrainPatrolSpeech(memory, windows, speech);
        pcSettings = new PcSettingsSpeech(memory);
        partyDetails = new PartyMenuDetails(memory, windows);
        battleAction = new BattleActionSpeech(memory, speech, windows, triggerCue);
        battleParty = new BattlePartySpeech(memory, windows, speech);
        ufoFlyover = new UfoFlyoverSpeech(memory, speech);
        norgOrbs = new NorgOrbSpeech(memory, speech);
        this.speech = speech;
        this.triggerCue = triggerCue;
    }

    internal bool Update(long now, Func<bool> hasFocus)
    {
        SettingsVisible = InField = CanDescribeRoom = CanBrowseNavigation = false;
        partyFrame = null;
        VisibleEnemy = null;
        rubyDuelFastPolling = flyingDuelFastPolling = tradeFastPolling = false;
        if (!TryReadLoop(out uint loop))
        {
            trainDiagramSpoken = false;
            observedGlassInCase = false;
            observedClosedGrates = 0;
            spokenDuelHealth = null;
            rubyDragonPose = 0;
            flyingSoldierPose = null;
            spokenTrabiaMonitorFrames = 0;
            spokenPandoraContact = null;
            chocoWhisChoice = null;
            trainPatrol.Reset();
            Clear();
            return false;
        }

        if (loop != BattleLoop) ResetBattleEffects();
        bool pcMenu = pcSettings.TryRead(now, loop, out MenuFocus? focus);
        SettingsVisible = pcMenu;
        InField = !pcMenu && loop == FieldLoop;
        if (accessibility != null && accessibility.Update(pcMenu ? focus : null, now, hasFocus))
        {
            ClearMenuFocus();
            return true;
        }
        if (!pcMenu && loop == BattleLoop && windows.TryReadBattleScan(out string scanIntroduction, out string scanInformation))
        {
            UpdateBattleScan(scanIntroduction, scanInformation, now, hasFocus);
            return true;
        }
        if (readingBattleScan) ClearBattleScan();
        ufoFlyover.Update(loop == BattleLoop, pcMenu, now,
            () => TryReadLoop(out uint currentFlyoverLoop) && currentFlyoverLoop == BattleLoop, hasFocus);
        norgOrbs.Update(!pcMenu && loop == BattleLoop, now,
            () => TryReadLoop(out uint liveNorgLoop) && liveNorgLoop == BattleLoop, hasFocus);
        if (triggerCue != null && loop == BattleLoop && !pcMenu && accessibility?.GunbladeEnabled == true)
        {
            if (gunblade.Read(memory) && hasFocus() && TryReadLoop(out uint stillInBattle) && stillInBattle == BattleLoop)
                triggerCue(true);
        }
        else gunblade.Reset();
        if (battleAction.Update(!pcMenu && loop == BattleLoop, now,
            () => TryReadLoop(out uint liveBattleLoop) && liveBattleLoop == BattleLoop, hasFocus))
        {
            candidate = null;
            return true;
        }
        ushort field = 0;
        bool fieldActive = !pcMenu && loop == FieldLoop && memory.Word(CurrentField, out field);
        if (fieldActive && field == OpeningHallway && TryHallwayStep(out byte step))
        {
            if (UpdateHallway(step, now, hasFocus)) return true;
        }
        else if (hallwayStep != null) ClearHallway();
        if (fieldActive && field == RagnarokCockpit && RagnarokCaptionsActive())
        {
            if (!readingRagnarokCaptions) ClearMenuFocus();
            readingRagnarokCaptions = true;
            UpdateRagnarokCaptions(now, hasFocus);
            return true;
        }
        if (readingRagnarokCaptions) ClearRagnarokCaptions();
        bool trainControls = fieldActive &&
            field is 896 or 902 or 903 or 930 or 931 or 932 &&
            memory.Word(EngineMode, out ushort fieldMode) && fieldMode == 1 &&
            memory.Dword(FieldFlow, out uint fieldFlow) && fieldFlow == 4 &&
            memory.Byte(FieldTransition, out byte transition) && transition == 0;
        if (fieldActive && field is >= 892 and <= 896 or 902 or 903 or 930 or 931 or 932)
            TrainInput.Sample(now);
        if (!pcMenu)
            focus = loop switch
            {
                StartupLoop => pcSettings.ReadTitlePrompt(loop),
                WorldMapLoop => windows.ReadWorldDialogue(),
                _ => windows.Read(loop, pageIcons: loop == FieldLoop)
            };
        bool delingBusField = fieldActive && field is 728 or 731 or 741 or 742 or 743 or 756 or 758 or 761;
        if (focus is MenuFocus dialogue && loop == FieldLoop && dialogue.Owner.State is 7 or 10)
            focus = (delingBusField ? DescribeDelingBusStop(dialogue) : null) ??
                (fieldActive && field == 761 ? DescribeTombGuardControls(dialogue) : null) ?? DescribeDialogueBackdrop(dialogue);
        bool bridgeCall = fieldActive && field == PrisonBridge && focus is MenuFocus bridge &&
            bridge.Owner.State is 7 or 10 && bridge.Text.Contains("Over here!", StringComparison.Ordinal) &&
            bridge.Text.Contains("Hurry!", StringComparison.Ordinal) && FieldSurfaceActive(PrisonBridge);
        if (bridgeCall) focus = focus.Value with { Context = "Hold Right to move toward Rinoa." };
        if (fieldActive && field == 777 && focus is MenuFocus launcher)
            focus = DescribeLauncherPush(launcher);
        if (fieldActive && field == MissileTerminal)
            focus = DescribeMissileTerminal(focus);
        if (fieldActive && field == 197 && focus is MenuFocus valve &&
            valve.Owner is { Module: 0x01d2b330, State: 7 or 10 } && valve.Text.Length == 2 &&
            int.TryParse(valve.Text, out int valveSeconds) && valveSeconds is >= 1 and <= 10 && FieldSurfaceActive(197))
            focus = valve with { Text = valveSeconds == 1 ? "One second." : $"{valveSeconds} seconds." };
        if (fieldActive && field == ResearchCoreField && triggerCue != null && focus is MenuFocus coreWarning &&
            coreWarning.Owner.State is 7 or 10 &&
            coreWarning.Text.StartsWith("The blue light leads all to death.", StringComparison.Ordinal))
            focus = coreWarning with { Context = "High tone when the light goes out. Low tone when it comes back on." };
        if (fieldActive && field == 761 && focus is MenuFocus digits && digits.Owner.State == 13)
            focus = DescribeEnteredDigits(digits);
        focus = UpdateRubyDuel(fieldActive ? field : (ushort)0, focus, hasFocus);
        focus = UpdateFlyingDuel(fieldActive ? field : (ushort)0, focus, hasFocus);
        if (trainControls && focus is MenuFocus trainPrompt)
            focus = trainPrompt with { Text = TrainKeypadPrompt(trainPrompt.Text, TrainInput) };
        bool trainDiagram = trainControls && windows.TrainDiagramVisible(loop);
        if (!trainDiagram) trainDiagramSpoken = false;
        trainPatrol.Update(loop, trainControls ? field : (ushort)0, now, hasFocus);
        UpdateCountdown(loop, pcMenu, now, hasFocus);
        UpdateCoreLight(fieldActive ? field : (ushort)0, focus == null, now, hasFocus);
        UpdateTreasureVault(fieldActive ? field : (ushort)0, focus == null, now, hasFocus);
        UpdateIrvinePreview(fieldActive ? field : (ushort)0, focus == null, now, hasFocus);
        UpdateTrabiaMonitor(fieldActive ? field : (ushort)0, hasFocus);
        UpdateBalambDog(fieldActive ? field : (ushort)0, focus == null, hasFocus);
        UpdateChocoWhis(fieldActive ? field : (ushort)0, focus, hasFocus);
        UpdateChocoSonar(fieldActive && focus == null ? field : (ushort)0, hasFocus);
        UpdateDuelHealth(fieldActive ? field : (ushort)0, hasFocus);
        UpdateSpaceRescue(fieldActive ? field : (ushort)0, now, hasFocus);
        UpdateDelingGlass(fieldActive ? field : (ushort)0, now, hasFocus);
        UpdateDelingGrate(fieldActive ? field : (ushort)0, now, hasFocus);
        if (focus != null && (!TryReadLoop(out uint liveLoop) || liveLoop != loop)) focus = null;
        MenuFocus? busStop = delingBusField && focus == null ? ReadDelingBusStop(field) : null;
        MenuFocus? fieldMenu = fieldActive && focus == null
            ? busStop ?? ReadTombMap(field) ?? ReadGardenDirectory() ?? ReadEstharDirectory(field) ??
                ReadOdinCode(field) ?? ReadGameOver() ?? ReadTimberWindow() ?? ReadStudyPanel(field) ?? ReadIrvineSeated(field) ?? ReadLadder()
            : null;
        bool hosted = loop is TitleLoop or HostedMenuLoop && memory.Dword(MenuPhase, out uint phase) && phase == 1;
        bool battle = loop == BattleLoop;
        bool cardGame = battle && memory.Word(EngineMode, out ushort mode) && mode == 8;
        MenuFocus? cardFocus = cardGame && !pcMenu ? cards.Read(loop) : null;
        tradeFastPolling = cardGame && !pcMenu && cards.TradeActive;
        if (cardFocus is MenuFocus cardReceipt && TripleTriadSpeech.IsTradeReceipt(cardReceipt))
            focus = cardReceipt;
        bool combat = !pcMenu && battle && !cardGame;
        if (!combat) capture?.ReadBattlePopups(battlePopups);
        bool results = loop == BattleResultsLoop;
        bool map = loop == WorldMapLoop && memory.Byte(WorldMapDisplay, out byte display) && display == 3;
        bool paused = loop == WorldMapLoop && memory.Dword(WorldMapPaused, out uint worldPause) && worldPause == 1 &&
            memory.Dword(PauseMenuState, out uint pauseState) && pauseState == 1;
        MenuFocus? driving = !pcMenu && loop == WorldMapLoop && !map && !paused ? ReadDrivingHelp() : null;
        // The car is drawn a couple of seconds before its controls appear.
        // Remember the native help window across its dismissal in any language.
        if (loop != WorldMapLoop) DrivingHelpSeen = false;
        else if (driving != null || memory.Byte(0x02036B70, out byte travel) && travel == 14)
            DrivingHelpSeen = true;
        if (driving != null) focus = driving;
        MenuFocus? station = !pcMenu && focus == null && loop == WorldMapLoop && !map && !paused &&
            windows.ReadWorldStation(loop) is MenuFocus caption && TryReadLoop(out uint stationLoop) && stationLoop == loop
            ? caption : null;
        bool menu = pcMenu || hosted || battle || results || map || paused || fieldMenu != null ||
            driving != null || loop == StartupLoop && focus != null;
        MenuFocus? battleFocus = null;
        MenuOwner? battleFrame = null;
        string battleNotice = null;
        string battleStatus = null;
        if (combat)
        {
            battleFocus = ReadBattleFocus(loop, out battleNotice, out battleFrame, out battleStatus);
            // Native action names and mode changes open window 3 independently of command focus.
            if (windows.ReadVisible(loop, 3) is MenuFocus battleCaption &&
                memory.Word(EngineMode, out ushort captionMode) && captionMode is 3 or 4 &&
                TryReadLoop(out uint captionLoop) && captionLoop == loop)
                battleNotice = battleCaption.Text;
        }
        else
            ResetBattleNotice();
        bool renderedMenu = pcMenu || menu && focus == null;
        if (!menu) spokenMenu = null;
        focus ??= fieldMenu ?? station ?? (pcMenu ? null : paused ? new MenuFocus(new MenuOwner(loop, WorldMapPaused, PauseMenuState, 1), 0, 0, "Paused") :
            hosted ? ReadTutorialCaption(loop) ?? ReadFocus(loop) : cardGame ? cardFocus : battle ? battleFocus :
            results ? ReadBattleResults() : map ? ReadMapFocus() : null);
        if (cardGame && (!TryReadLoop(out uint live) || live != loop ||
            !memory.Word(EngineMode, out ushort liveMode) || liveMode != 8)) focus = null;
        CanDescribeRoom = fieldActive && !menu && focus == null && !readingRagnarokCaptions;
        CanBrowseNavigation = CanDescribeRoom || (loop == WorldMapLoop && !menu && (focus == null || station != null));
        if (combat && focus == battleFocus && battleFocus is MenuFocus displayed &&
            displayed.Text.StartsWith("Target. ", StringComparison.Ordinal) && battleNotice == null &&
            displayed.X >= 8 && (displayed.X & (displayed.X - 1)) == 0)
        {
            string label = displayed.Text.Substring(8);
            int suffix = label.LastIndexOf(", target ", StringComparison.Ordinal);
            VisibleEnemy = suffix < 0 ? label : label.Substring(0, suffix);
        }
        string pandoraContact = fieldActive ? ReadPandoraContact(field) : null;
        if (pandoraContact == null) spokenPandoraContact = null;
        if (focus == null)
        {
            SpeakBattleNotice(battleNotice, null, now, hasFocus);
            if (combat) SpeakBattleEffects(battleFrame, battleStatus, now, hasFocus);
            SpeakPandoraContact(pandoraContact, now, hasFocus);
            candidate = null;
            if (!menu || now - lastMenu > 350) ClearMenuFocus();
            return menu;
        }

        lastMenu = now;
        bool tradeReceipt = TripleTriadSpeech.IsTradeReceipt(focus.Value);
        bool announceFocus = !WasSpoken(focus.Value, renderedMenu);
        bool announceDiagram = trainDiagram && !trainDiagramSpoken;
        if (focus != candidate)
        {
            candidate = focus;
            stableSince = now;
            retryAfter = 0;
        }
        // These completed field messages are already rechecked by the window
        // reader. Confirm can close them before the next speech poll.
        bool shortFieldReceipt = loop == FieldLoop && focus.Value.Owner.State == 7 &&
            (TextWindowReader.IsDrawPointReceipt(focus.Value) ||
             focus.Value.Text.StartsWith("Found an old issue of ", StringComparison.Ordinal) ||
             focus.Value.Text.StartsWith("Received [", StringComparison.Ordinal) ||
             focus.Value.Text == "Laguna lost the [Old Key]!" ||
             field is 676 or 680 or 685 or 693 or 696 or 697 or 699 or 700 or 711 &&
             focus.Value.Text is "Unlocked" or "Lock 1" or "Lock 2" or "Lock 3");
        int delay = bridgeCall || shortFieldReceipt || tradeReceipt || busStop != null ? 0 : results ? 220 : focus.Value.Text == "Empty list" ||
            focus.Value.Text.StartsWith("Target. enemy ", StringComparison.Ordinal) ? 150 : 40;
        if ((announceFocus || announceDiagram) && now - stableSince >= delay &&
            now >= retryAfter && hasFocus())
        {
            MenuFocus? prior = renderedMenu ? spokenMenu : spoken;
            string message = FocusMessage(focus.Value, prior);
            if (focus.Value.Owner is { Update: ItemMenuUpdate, State: 5 } &&
                prior?.Owner is not { Update: ItemMenuUpdate, State: 5 })
                message += ". Use Left and Right to change item pages.";
            if (focus.Value.Owner is { Update: ItemShopUpdate, State: 6 } &&
                prior?.Owner is not { Update: ItemShopUpdate, State: 6 or 0xc } &&
                focus.Value.Context?.StartsWith("Item page ", StringComparison.Ordinal) == true)
                message += ". Use Left and Right to change item pages.";
            if (focus.Value.Owner is { Update: PartyMenuDetails.GuardianForceUpdate, State: 0x14 } &&
                prior?.Owner is not { Update: PartyMenuDetails.GuardianForceUpdate, State: 0x14 } &&
                partyDetails.GuardianForceLearningHasPages())
                message += ". Use Left and Right to change ability pages.";
            if (focus.Value.Owner.Update == BattleUi &&
                focus.Value.Context?.StartsWith("Item page ", StringComparison.Ordinal) == true &&
                (prior?.Owner.Update != BattleUi || prior.Value.Context?.StartsWith("Item page ", StringComparison.Ordinal) != true))
                message += ". Use Left and Right to change item pages.";
            if (announceDiagram)
            {
                string diagram = TrainInput.Italian ? TrainInput.Diagram() : "Train keypad. One, Cancel. Two, Confirm. Three, Triple Triad. Four, Menu.";
                message = announceFocus ? diagram + " " + message : diagram;
            }
            speech.ResetDeduplication();
            if (speech.Speak(message, interrupt: announceFocus && !tradeReceipt))
            {
                spoken = focus;
                if (renderedMenu) spokenMenu = focus;
                if (announceDiagram) trainDiagramSpoken = true;
            }
            else retryAfter = now + 1000;
        }
        // Queue public battle messages behind a newly announced cursor row.
        if (!announceFocus || WasSpoken(focus.Value, renderedMenu))
        {
            SpeakBattleNotice(battleNotice, focus.Value.Text, now, hasFocus);
            if (combat) SpeakBattleEffects(battleFrame, battleStatus, now, hasFocus);
        }
        SpeakPandoraContact(pandoraContact, now, hasFocus);

        // Field dialogue can remain onscreen while the player is walking.
        // The field reader checks native movement locks before exposing targets.
        if (station != null) return false;
        return loop != FieldLoop || menu || focus.Value.Owner.State == 13 ||
            !memory.Byte(FieldControlOff, out byte control) || control != 0;
    }

    private void UpdateBattleScan(string introduction, string information, long now, Func<bool> hasFocus)
    {
        if (!readingBattleScan)
        {
            readingBattleScan = true;
            ClearMenuFocus();
            ResetBattleNotice();
        }
        if (introduction == null || now < scanRetryAfter) return;
        bool announceIntroduction = introduction != spokenScanIntroduction;
        bool announceInformation = information != null && (announceIntroduction || !spokenScanPages.Contains(information));
        if ((!announceIntroduction && !announceInformation) || !hasFocus() ||
            !TryReadLoop(out uint loop) || loop != BattleLoop || !windows.IsBattleScanOpen()) return;

        string message = announceIntroduction ? introduction : information;
        if (announceIntroduction && announceInformation) message += " " + information;
        speech.ResetDeduplication();
        if (!speech.Speak(message, interrupt: announceIntroduction))
        {
            scanRetryAfter = now + 150;
            return;
        }
        if (announceIntroduction)
        {
            spokenScanIntroduction = introduction;
            spokenScanPages.Clear();
        }
        if (announceInformation) spokenScanPages.Add(information);
    }

    private void ClearBattleScan()
    {
        readingBattleScan = false;
        spokenScanIntroduction = null;
        spokenScanPages.Clear();
        scanRetryAfter = 0;
    }

    private bool TryHallwayStep(out byte step)
    {
        step = 0;
        return FieldSurfaceActive(OpeningHallway) &&
            memory.Word(StoryProgress, out ushort story) && story == 7 &&
            memory.Byte(HallwayStep, out step);
    }

    private void ClearHallway()
    {
        hallwayStep = null;
        hallwayPrompt = null;
        hallwayPromptSpoken = false;
        hallwayRetryAfter = 0;
        Array.Clear(hallwayCaptions);
    }

    private bool CanWalkInHallway(out uint x)
    {
        x = 0;
        return memory.Byte(FieldControlOff, out byte off) && off == 0 &&
            windows.IsDismissed(0) && memory.Word(FieldPlayerIndex, out ushort player) &&
            memory.Byte(FieldActorCount, out byte count) && count <= 64 && player < count &&
            memory.Dword(FieldActors, out uint actors) && actors >= 0x00400000 &&
            memory.Dword(actors + FieldActorSize * player + 0x190, out x);
    }

    internal bool RepeatHallwayPrompt()
    {
        if (hallwayPrompt == null || !TryHallwayStep(out byte step) ||
            step != hallwayStep || !CanWalkInHallway(out _)) return false;
        speech.ResetDeduplication();
        hallwayPromptSpoken = speech.Speak(hallwayPrompt);
        return hallwayPromptSpoken;
    }

    private bool UpdateHallway(byte step, long now, Func<bool> hasFocus)
    {
        if (step != hallwayStep)
        {
            ClearHallway();
            hallwayStep = step;
        }

        // bgroad_6 shows Squall in window 1 and Quistis in window 0.
        // The two timed exchanges overlap, and either window can own focus.
        if (step is 1 or 3)
        {
            for (int slot = 1; slot >= 0; --slot)
            {
                if (windows.ReadVisible(FieldLoop, (byte)slot, pageIcons: true) is not MenuFocus line ||
                    line == hallwayCaptions[slot] || now < hallwayRetryAfter ||
                    !TryHallwayStep(out byte current) || current != step || !hasFocus()) continue;

                speech.ResetDeduplication();
                if (speech.Speak(line.Text, interrupt: false)) hallwayCaptions[slot] = line;
                else hallwayRetryAfter = now + 150;
            }
            return true;
        }

        // Both pauses wait for the player to walk down the screen. Never
        // prompt while a box is open, the script has control or Squall is
        // already walking. Page Up, Page Down and Delete can repeat the cue.
        if (step is not (0 or 5) || !CanWalkInHallway(out uint x))
        {
            hallwayPrompt = null;
            return false;
        }
        if (hallwayPrompt == null || hallwayPlayerX != x)
        {
            hallwayPrompt = step == 0 ? "Hold Down to walk with Quistis." : "Hold Down again to continue walking with Quistis.";
            hallwayPlayerX = x;
            hallwayRetryAfter = now + 350;
        }
        if (!hallwayPromptSpoken && now >= hallwayRetryAfter &&
            TryHallwayStep(out byte active) && active == step &&
            CanWalkInHallway(out uint liveX) && liveX == x && hasFocus())
        {
            speech.ResetDeduplication();
            hallwayPromptSpoken = speech.Speak(hallwayPrompt, interrupt: false);
            hallwayRetryAfter = now + 500;
        }
        return false;
    }

    private bool RagnarokCaptionsActive() => FieldSurfaceActive(RagnarokCockpit) &&
        memory.Word(StoryProgress, out ushort story) && story == 3007;

    private void UpdateRagnarokCaptions(long now, Func<bool> hasFocus)
    {
        // The cockpit script displays timed captions in three windows.
        // The last-opened window can own focus while another line remains visible.
        for (byte slot = 0; slot < ragnarokCaptions.Length; slot++)
        {
            if (windows.ReadVisible(FieldLoop, slot, pageIcons: true) is not MenuFocus caption)
            {
                ragnarokCaptions[slot] = null;
                continue;
            }
            if (caption == ragnarokCaptions[slot] || now < ragnarokRetryAfter ||
                !hasFocus() || !RagnarokCaptionsActive()) continue;

            speech.ResetDeduplication();
            if (speech.Speak(caption.Text, interrupt: false)) ragnarokCaptions[slot] = caption;
            else ragnarokRetryAfter = now + 150;
        }
    }

    private void ClearRagnarokCaptions()
    {
        Array.Clear(ragnarokCaptions);
        readingRagnarokCaptions = false;
        ragnarokRetryAfter = 0;
    }

    private void UpdateCountdown(uint loop, bool systemMenu, long now, Func<bool> hasFocus)
    {
        if (!memory.Byte(CountdownVisible, out byte visible) || visible == 0)
        {
            countdownBand = -1;
            countdownSeconds = -1;
            countdownRetryAfter = 0;
            return;
        }

        if (systemMenu || loop is not (FieldLoop or BattleLoop) ||
            !memory.Word(EngineMode, out ushort mode) ||
            (loop == FieldLoop ? mode != 1 : mode is not (3 or 4)) ||
            !memory.Dword(CountdownTime, out uint raw) || !TryReadLoop(out uint currentLoop) || currentLoop != loop ||
            !memory.Byte(CountdownVisible, out byte stillVisible) || stillVisible == 0)
            return;

        // The field HUD subtracts a second before drawing the digits. The
        // battle HUD draws the stored value, with the same bounds.
        long display = (long)unchecked((int)raw) - (loop == FieldLoop ? 1 : 0);
        int seconds = (int)Math.Clamp(display, 0, 0x1797);
        if (seconds > countdownSeconds + 1) countdownBand = -1;
        countdownSeconds = seconds;
        int band = seconds switch
        {
            > 60 => 10 + (seconds - 1) / 60,
            > 30 => 10, > 15 => 9, > 10 => 8, > 5 => 7,
            4 or 5 => 5, 2 or 3 => 3, _ => seconds
        };
        if (band == countdownBand || now < countdownRetryAfter || !hasFocus()) return;

        int minutes = seconds / 60;
        int remainder = seconds % 60;
        string value = minutes > 0 ? minutes + (minutes == 1 ? " minute" : " minutes") : "";
        if (minutes == 0 || remainder > 0)
            value += (minutes > 0 ? " " : "") + remainder + (remainder == 1 ? " second" : " seconds");
        if (speech.Speak("Time remaining. " + value + ".", interrupt: false)) countdownBand = band;
        else countdownRetryAfter = now + 1000;
    }

    private void UpdateCoreLight(ushort field, bool fieldUncovered, long now, Func<bool> hasFocus)
    {
        if (field != ResearchCoreField)
        {
            ResetCoreLight();
            return;
        }

        const uint coreSlot = FieldEntities + 17 * 4;
        if (!fieldUncovered || !hasFocus() || !FieldSurfaceActive(field) ||
            !memory.Byte(FieldControlOff, out byte control) || control != 0 ||
            !memory.Byte(FieldBackgroundCount, out byte count) || count != 1 ||
            !memory.Dword(FieldBackgrounds, out uint core) || core < 0x00400000 ||
            !memory.Dword(coreSlot, out uint owner) || owner != core ||
            !memory.Word(core + 0x178, out ushort script) || script != 153 ||
            !memory.Word(core + BackgroundFlags, out ushort flags) || (flags & 0x3800) == 0 ||
            !memory.Word(core + BackgroundFrame, out ushort frame) || frame > 7 * 64 || frame % 64 != 0 ||
            !memory.Read(core + 0x19c, coreShade, coreShade.Length)) return;

        // The single animated background layer is the additive blue light.
        // The field renderer advances the interpolation counter after drawing.
        int duration = BitConverter.ToInt16(coreShade, 0);
        int elapsed = BitConverter.ToInt16(coreShade, 2);
        int start = coreShade[11];
        int end = coreShade[14];
        if (duration is < 0 or > 60 || elapsed < 0 || elapsed > duration || start > 100 || end > 100 ||
            coreShade[12] != start || coreShade[13] != start || coreShade[15] != end || coreShade[16] != end)
            return;
        int intensity = duration == 0 ? end : start + (end - start) * Math.Max(0, elapsed - 1) / duration;
        bool lit = intensity > 0;
        if (!FieldSurfaceActive(field) || !memory.Dword(coreSlot, out uint live) || live != owner ||
            !memory.Byte(FieldControlOff, out control) || control != 0) return;

        if (lit) coreDarkSince = -1;
        else if (coreDarkSince < 0) coreDarkSince = now;
        // A single dark frame can appear before the core starts its next fade.
        if (!lit && now - coreDarkSince < 100) return;

        if (cuedCoreLight != lit)
        {
            triggerCue?.Invoke(!lit);
            cuedCoreLight = lit;
        }

        if (lit == spokenCoreLight || now < coreLightRetryAfter) return;
        if (speech.Speak(lit ? "Core light on." : "Core light off.", interrupt: true)) spokenCoreLight = lit;
        else coreLightRetryAfter = now + 250;
    }

    private void ResetCoreLight()
    {
        spokenCoreLight = cuedCoreLight = null;
        coreDarkSince = -1;
        coreLightRetryAfter = 0;
    }

    private void UpdateTreasureVault(ushort field, bool fieldUncovered, long now, Func<bool> hasFocus)
    {
        if (field != FieldReader.TreasureVault)
        {
            spokenCoffinLids = -1;
            coffinRetryAfter = 0;
            return;
        }

        if (!fieldUncovered || now < coffinRetryAfter || !FieldSurfaceActive(field) ||
            !memory.Byte(FieldControlOff, out byte control) || control != 0 ||
            !FieldReader.TryReadTreasureLids(memory, out int lids) || lids == spokenCoffinLids ||
            !hasFocus() || !FieldSurfaceActive(field))
            return;

        string Lid(int index) => (lids & (1 << index)) == 0 ? "closed" : "open";
        string state = $"Coffins from left to right, {Lid(0)}, {Lid(1)}, {Lid(2)}, {Lid(3)}.";
        if (speech.Speak(state, interrupt: false)) spokenCoffinLids = lids;
        else coffinRetryAfter = now + 300;
    }

    private void UpdateIrvinePreview(ushort field, bool fieldUncovered, long now, Func<bool> hasFocus)
    {
        const ushort rehearsal = 633;
        const uint concertStep = 0x01cfeb0c;
        const uint acceptedPreview = 0x01cfedbc;
        const uint rinoaSlot = FieldEntities + 3 * 4;
        if (field != rehearsal || !memory.Word(StoryProgress, out ushort story) || story != 692 ||
            !memory.Byte(concertStep, out byte step) || step != 2 ||
            !memory.Byte(acceptedPreview, out byte accepted) || accepted != 0 ||
            !memory.Dword(FieldActors, out uint actors) || actors < 0x00400000 ||
            !memory.Byte(FieldActorCount, out byte count) || count is 0 or > 64 ||
            !memory.Dword(rinoaSlot, out uint rinoa) || rinoa < actors ||
            rinoa - actors >= count * FieldActorSize || (rinoa - actors) % FieldActorSize != 0 ||
            !memory.Word(rinoa + 0x178, out ushort entity) || entity != 15 ||
            !memory.Word(rinoa + 0x218, out ushort model) || model != 3 ||
            !memory.Byte(rinoa + 0x160, out byte visible) || (visible & 8) != 0 ||
            !memory.Word(rinoa + 0x166, out ushort entry) || entry != 98 ||
            !memory.Word(rinoa + 0x176, out ushort instruction) || instruction is < 101 or > 111)
        {
            spokeIrvinePreview = false;
            irvinePreviewRetryAfter = 0;
            return;
        }

        // Rinoa's field script accepts Confirm while movement is disabled for the preview.
        if (spokeIrvinePreview || !fieldUncovered || now < irvinePreviewRetryAfter || !hasFocus() ||
            !FieldSurfaceActive(field) || !memory.Byte(acceptedPreview, out byte liveAccepted) || liveAccepted != 0)
            return;

        if (speech.Speak("Press Confirm to respond to Irvine's preview.", interrupt: false)) spokeIrvinePreview = true;
        else irvinePreviewRetryAfter = now + 300;
    }

    private void UpdateSpaceRescue(ushort field, long now, Func<bool> hasFocus)
    {
        if (field != SpaceRescueField || !SpaceRescueActive())
        {
            rescuePosition = spokenRescuePosition = null;
            rescueRetryAfter = 0;
            return;
        }

        // The model renderer stores the camera-space root after adding the
        // field actor's current animation offsets. Use that drawn position.
        if (!memory.Dword(FieldActors, out uint actors) || actors < 0x00400000 ||
            !memory.Dword(FieldEntities + 2 * 4, out uint actor) || actor != actors + 2 * FieldActorSize ||
            !memory.Word(actor + 0x178, out ushort entity) || entity != 10 ||
            !memory.Word(actor + 0x218, out ushort fieldModel) || fieldModel != 1 ||
            !memory.Byte(actor + 0x256, out byte modelSlot) || modelSlot >= 32 ||
            !memory.Byte(actor + 0x160, out byte flags) || (flags & 8) != 0 ||
            !memory.Dword(FieldModelInstances + modelSlot * 4u, out uint model) || model < 0x00400000 ||
            !memory.Byte(model + 0x60, out byte renderFlags) || (renderFlags & 1) != 0 ||
            !memory.Read(model + 0x44, rescueRoot, rescueRoot.Length) ||
            !FieldCamera.TryRead(memory, rescueCamera, out FieldCamera camera, out _) ||
            !memory.Dword(FieldEntities + 2 * 4, out uint liveActor) || liveActor != actor ||
            !memory.Byte(actor + 0x256, out byte liveSlot) || liveSlot != modelSlot ||
            !memory.Byte(actor + 0x160, out byte liveActorFlags) || (liveActorFlags & 8) != 0 ||
            !memory.Dword(FieldModelInstances + modelSlot * 4u, out uint liveModel) || liveModel != model ||
            !memory.Byte(model + 0x60, out byte liveFlags) || (liveFlags & 1) != 0 ||
            !SpaceRescueActive())
        {
            rescuePosition = null;
            return;
        }

        string current = camera.TryProjectModelRoot(BitConverter.ToInt32(rescueRoot, 0),
            BitConverter.ToInt32(rescueRoot, 4), BitConverter.ToInt32(rescueRoot, 8), out double x, out double y)
            ? DescribeRescuePosition(x, y) : "Rinoa is out of view.";
        if (current != rescuePosition)
        {
            rescuePosition = current;
            rescueStableSince = now;
            rescueRetryAfter = 0;
        }
        if (current == spokenRescuePosition || now - rescueStableSince < 130 || now < rescueRetryAfter || !hasFocus())
            return;

        if (speech.Speak(current, interrupt: false)) spokenRescuePosition = current;
        else rescueRetryAfter = now + 350;
    }

    private void UpdateTrabiaMonitor(ushort field, Func<bool> hasFocus)
    {
        if (field != TrabiaClassroom)
        {
            spokenTrabiaMonitorFrames = 0;
            return;
        }
        if (!FieldSurfaceActive(field) || !memory.Byte(FieldControlOff, out byte control)) return;
        if (control == 0)
        {
            spokenTrabiaMonitorFrames = 0;
            return;
        }
        if (control != 1 || !hasFocus()) return;

        byte frame = FieldReader.ReadTrabiaMonitorFrame(memory);
        if (frame is not (2 or 3) || (spokenTrabiaMonitorFrames & (1 << frame)) != 0 ||
            !FieldSurfaceActive(field) || !memory.Byte(FieldControlOff, out byte liveControl) ||
            liveControl != 1 || !hasFocus()) return;
        string caption = frame == 2 ? "Selphie's portrait appears on the monitor." :
            "The monitor shows the Trabia emblem. Enter your code number.";
        if (speech.Speak(caption, interrupt: false)) spokenTrabiaMonitorFrames |= 1 << frame;
    }

    private void UpdateBalambDog(ushort field, bool fieldUncovered, Func<bool> hasFocus)
    {
        var (slot, direction) = field switch
        {
            124 => (7u, "toward the harbor approach"),
            122 => (10u, "toward the hotel"),
            126 => (9u, "toward the town square"),
            103 => (12u, "toward the station"),
            128 => (8u, "into the station"),
            _ => (0u, null)
        };
        bool chasing = direction != null && memory.Byte(BalambChaseState, out byte chase) && (chase & 128) != 0;
        if (field != dogField || !chasing)
        {
            dogField = field;
            dogPosition = null;
            spokeDogRun = false;
        }
        if (!chasing || spokeDogRun) return;

        uint entitySlot = FieldEntities + slot * 4;
        if (!fieldUncovered || !hasFocus() || !FieldSurfaceActive(field) ||
            !memory.Byte(FieldActorCount, out byte count) || count is 0 or > 64 ||
            !memory.Dword(FieldActors, out uint actors) || actors < 0x00400000 ||
            !memory.Dword(entitySlot, out uint dog) || dog < actors ||
            dog - actors >= count * FieldActorSize || (dog - actors) % FieldActorSize != 0 ||
            !memory.Word(dog + 0x178, out ushort entity) ||
            !memory.Word(dog + 0x218, out ushort modelId) || !FieldReader.BalambDog(field, (short)modelId, entity) ||
            !memory.Byte(dog + 0x160, out byte status) || (status & 8) != 0 ||
            !memory.Byte(dog + 0x256, out byte modelSlot) || modelSlot >= 32 ||
            !memory.Dword(FieldModelInstances + modelSlot * 4u, out uint model) || model < 0x00400000 ||
            !memory.Byte(model + 0x60, out byte flags) || (flags & 9) != 8 ||
            !memory.Read(model + 0x44, dogRoot, dogRoot.Length) ||
            !FieldCamera.TryRead(memory, dogCamera, out FieldCamera view, out _) ||
            !view.TryProjectModelRoot(BitConverter.ToInt32(dogRoot, 0), BitConverter.ToInt32(dogRoot, 4),
                BitConverter.ToInt32(dogRoot, 8), out _, out _) ||
            !memory.Dword(dog + 0x190, out uint x) || !memory.Dword(dog + 0x194, out uint y) ||
            !memory.Dword(entitySlot, out uint liveDog) || liveDog != dog ||
            !memory.Byte(model + 0x60, out byte liveFlags) || (liveFlags & 9) != 8 ||
            !FieldSurfaceActive(field) || !hasFocus())
        {
            dogPosition = null;
            return;
        }

        // Each chase field has a single visible run. Wait for the actor to move
        // so entering the field or finding the stationary dog never gives away the route.
        if (dogPosition is not { } before || before.Owner != dog)
            dogPosition = (dog, (int)x, (int)y);
        else if (Math.Max(Math.Abs((long)(int)x - before.X), Math.Abs((long)(int)y - before.Y)) >= 8 * 4096)
            spokeDogRun = speech.Speak("The dog runs " + direction + ".", interrupt: false);
    }

    private void UpdateChocoWhis(ushort field, MenuFocus? focus, Func<bool> hasFocus)
    {
        if (field is < 287 or 290 or > 293 || !FieldSurfaceActive(field) || !hasFocus() ||
            !memory.Byte(FieldControlOff, out byte control))
        {
            chocoWhisChoice = null;
            return;
        }

        // Confirm the visible menu choice once the script has applied it.
        // The game keeps the currently selected whistle offscreen after the menu closes.
        if (control == 1 && focus is { Owner.State: 13 } menu &&
            menu.Context?.Trim('“', '”') == "ChocoWhis menu.")
        {
            byte highlighted = menu.Text.EndsWith("[ChocoSonar]", StringComparison.Ordinal) ? (byte)2 :
                menu.Text.EndsWith("[ChocoZiner]", StringComparison.Ordinal) ? (byte)3 : (byte)0;
            if (chocoWhisChoice is { } choice && choice.Field == field)
                chocoWhisChoice = (field, choice.Previous, highlighted);
            else if (memory.Byte(ChocoWhisSelection, out byte previous) && previous is 0 or 2 or 3)
                chocoWhisChoice = (field, previous, highlighted);
            return;
        }

        if (chocoWhisChoice is not { } pending || pending.Field != field || focus != null)
        {
            chocoWhisChoice = null;
            return;
        }
        if (control != 0) return;
        chocoWhisChoice = null;
        if (pending.Highlighted != 0 && pending.Highlighted != pending.Previous &&
            memory.Byte(ChocoWhisSelection, out byte selected) && selected == pending.Highlighted &&
            FieldSurfaceActive(field) && hasFocus())
            speech.Speak(selected == 2 ? "ChocoSonar selected." : "ChocoZiner selected.", interrupt: false);
    }

    private void UpdateChocoSonar(ushort field, Func<bool> hasFocus)
    {
        if (field is < 287 or 290 or > 293 || !FieldSurfaceActive(field) ||
            !memory.Byte(FieldControlOff, out byte control) || control != 0 ||
            !memory.Byte(ChocoWhisSelection, out byte whistle) || whistle != 2 ||
            !memory.Byte(FieldBarDefinition, out byte type) || type != 2 ||
            !memory.Read(FieldBars, fieldBars, 16) || !IsSonarBar())
        {
            spokenSonarSignal = 0;
            return;
        }

        // BROKEN creates this bar. SETBAR cycles three targets for each
        // visible signal, while the drawn fill eases toward those targets.
        ushort value = BitConverter.ToUInt16(fieldBars, 8);
        int signal = value switch
        {
            25 or 40 or 55 => 1,
            45 or 60 or 75 => 2,
            _ => 0
        };
        if (signal == 0)
        {
            spokenSonarSignal = 0;
            return;
        }
        if (signal == spokenSonarSignal || !hasFocus() || !FieldSurfaceActive(field) ||
            !memory.Byte(FieldBars + 14, out byte flags) || (flags & 0x80) == 0 ||
            !memory.Word(FieldBars + 8, out ushort current) || current != value)
            return;

        speech.ResetDeduplication();
        if (speech.Speak(signal == 2 ? "ChocoSonar. Signal detected." : "ChocoSonar. No signal.", interrupt: false))
            spokenSonarSignal = signal;
    }

    private bool IsSonarBar() => (fieldBars[14] & 0x80) != 0 &&
        BitConverter.ToUInt16(fieldBars, 0) == 210 && BitConverter.ToUInt16(fieldBars, 2) == 210 &&
        BitConverter.ToUInt16(fieldBars, 4) == 0 && BitConverter.ToUInt16(fieldBars, 6) == 80 &&
        BitConverter.ToUInt16(fieldBars, 10) == 80 && BitConverter.ToUInt16(fieldBars, 12) <= 80;

    private bool SpaceRescueActive() => FieldSurfaceActive(SpaceRescueField) &&
        memory.Byte(SpaceRescueFinished, out byte finished) && finished == 0 &&
        memory.Byte(CountdownVisible, out byte visible) && visible != 0 &&
        memory.Dword(CountdownTime, out uint remaining) && remaining is > 0 and <= 90;

    private static string DescribeRescuePosition(double x, double y)
    {
        string side = x < 158 ? "left" : x > 162 ? "right" : null;
        string height = y < 110 ? "above center" : y > 114 ? "below center" : null;
        if (side == null) return height == null ? "Rinoa is centered." : $"Rinoa, {height}.";
        return height == null ? $"Rinoa, {side} of center." : $"Rinoa, {side} and {height}.";
    }

    private MenuFocus? UpdateRubyDuel(ushort field, MenuFocus? focus, Func<bool> hasFocus)
    {
        MenuFocus? defend = RubyDuelActive(field) ? windows.ReadRubyDuelPrompt(defend: true) : null;
        if (defend == null)
        {
            rubyDragonPose = 0;
            return focus;
        }

        MenuFocus? attack = windows.ReadRubyDuelPrompt(defend: false);
        bool otherDialogue = focus is { } visible && visible.Owner != defend.Value.Owner &&
            (attack == null || visible.Owner != attack.Value.Owner);
        rubyDuelFastPolling = focus?.Owner.State != 13;
        if (rubyDuelFastPolling)
            UpdateRubyDragonMotion(hasFocus);
        else
            rubyDragonPose = 0;
        if (otherDialogue) return focus;

        string context = triggerCue == null
            ? "Listen for the dragon's wind-up and recovery."
            : attack != null ? "Low tone, dragon winding up. High tone, dragon recovering." : "Low tone, dragon winding up.";
        return attack is { } second
            ? second with { Text = defend.Value.Text + " " + second.Text, Context = context }
            : defend.Value with { Context = context };
    }

    private bool RubyDuelActive(ushort field) => field == RubyDragonDuel && FieldSurfaceActive(field) &&
        memory.Word(StoryProgress, out ushort story) && story == 1210 &&
        memory.Byte(FieldControlOff, out byte control) && control == 1;

    private void UpdateRubyDragonMotion(Func<bool> hasFocus)
    {
        const uint owner = FieldEntities + 11 * 4;
        // Entity slots remain fixed when the live actor and renderer arrays are compacted.
        if (!memory.Byte(FieldActorCount, out byte count) || count is 0 or > 64 ||
            !memory.Dword(FieldActors, out uint actors) || actors < 0x00400000 ||
            !memory.Dword(owner, out uint dragon) || dragon < actors ||
            (dragon - actors) % FieldActorSize != 0 || (dragon - actors) / FieldActorSize >= count ||
            !memory.Word(dragon + 0x178, out ushort entity) || entity != 55 ||
            !memory.Word(dragon + 0x218, out ushort modelId) || modelId != 11 ||
            !memory.Word(dragon + 0x160, out ushort status) || (status & 0x8008) != 0x8000 ||
            !memory.Byte(dragon + 0x24e, out byte animation) || animation != 2 ||
            !memory.Word(dragon + 0x206, out ushort frame) ||
            !memory.Word(dragon + 0x20a, out ushort start) ||
            !memory.Word(dragon + 0x20c, out ushort end) || frame < start || frame > end ||
            !memory.Byte(dragon + 0x256, out byte modelSlot) || modelSlot >= 32 ||
            !memory.Dword(FieldModelInstances + modelSlot * 4u, out uint model) || model < 0x00400000 ||
            !memory.Byte(model + 0x60, out byte flags) || (flags & 1) != 0 ||
            !memory.Read(model + 0x44, dragonRoot, dragonRoot.Length) ||
            !FieldCamera.TryRead(memory, dragonCamera, out FieldCamera view, out _) ||
            !view.TryProjectModelRoot(BitConverter.ToInt32(dragonRoot, 0), BitConverter.ToInt32(dragonRoot, 4),
                BitConverter.ToInt32(dragonRoot, 8), out _, out _) ||
            !memory.Dword(owner, out uint liveDragon) || liveDragon != dragon ||
            !memory.Byte(dragon + 0x256, out byte liveModelSlot) || liveModelSlot != modelSlot ||
            !memory.Dword(FieldModelInstances + modelSlot * 4u, out uint liveModel) || liveModel != model ||
            !memory.Byte(model + 0x60, out byte liveFlags) || (liveFlags & 1) != 0 ||
            !memory.Byte(dragon + 0x24e, out byte liveAnimation) || liveAnimation != animation ||
            !memory.Word(dragon + 0x20a, out ushort liveStart) || liveStart != start ||
            !RubyDuelActive(RubyDragonDuel) || !hasFocus())
        {
            rubyDragonPose = 0;
            return;
        }

        // CANIMEKEEP counts frames from zero in sixteenths.
        int pose = (start, end) switch { (0, 46 * 16) => 1, (47 * 16, 97 * 16) => 2, _ => 0 };
        if (pose == rubyDragonPose) return;
        rubyDragonPose = pose;
        if (pose == 0 || frame - start > 20 * 16) return;
        bool recovering = pose == 2;
        if (triggerCue != null)
            triggerCue(recovering);
        else
            speech.Speak(recovering ? "Dragon recovering." : "Dragon winding up.", interrupt: false);
    }

    private MenuFocus? UpdateFlyingDuel(ushort field, MenuFocus? focus, Func<bool> hasFocus)
    {
        if (field != 152 || focus?.Owner.State == 13 || !FieldSurfaceActive(field) ||
            !memory.Word(StoryProgress, out ushort story) || story != 892 ||
            windows.ReadFlyingDuelLegend() is not { } legend)
        {
            flyingSoldierPose = null;
            return focus;
        }

        flyingDuelFastPolling = true;
        UpdateFlyingSoldierMotion(field, hasFocus);
        return focus is { } visible && visible.Owner == legend.Owner && triggerCue != null
            ? visible with { Context = "Low tone, soldier winding up. High tone, soldier raising his guard." }
            : focus;
    }

    private void UpdateFlyingSoldierMotion(ushort field, Func<bool> hasFocus)
    {
        const uint soldierIndex = 5;
        uint owner = FieldEntities + soldierIndex * 4;
        if (!hasFocus() || !memory.Byte(FieldActorCount, out byte count) || count <= soldierIndex || count > 64 ||
            !memory.Dword(FieldActors, out uint actors) || actors < 0x00400000 ||
            !memory.Dword(owner, out uint soldier) || soldier != actors + soldierIndex * FieldActorSize ||
            !memory.Word(soldier + 0x178, out ushort entity) || entity != 42 ||
            !memory.Word(soldier + 0x218, out ushort modelId) || modelId != 3 ||
            !memory.Word(soldier + 0x160, out ushort status) || (status & 0x8008) != 0x8000 ||
            !memory.Byte(soldier + 0x24e, out byte animation) ||
            !memory.Word(soldier + 0x206, out ushort frame) ||
            !memory.Word(soldier + 0x20a, out ushort start) ||
            !memory.Word(soldier + 0x20c, out ushort end) || frame < start || frame > end ||
            !memory.Byte(soldier + 0x256, out byte modelSlot) || modelSlot >= 32 ||
            !memory.Dword(FieldModelInstances + modelSlot * 4u, out uint model) || model < 0x00400000 ||
            !memory.Byte(model + 0x60, out byte flags) || (flags & 1) != 0 ||
            !memory.Read(model + 0x44, flyingSoldierRoot, flyingSoldierRoot.Length) ||
            !FieldCamera.TryRead(memory, flyingSoldierCamera, out FieldCamera view, out _) ||
            !view.TryProjectModelRoot(BitConverter.ToInt32(flyingSoldierRoot, 0), BitConverter.ToInt32(flyingSoldierRoot, 4),
                BitConverter.ToInt32(flyingSoldierRoot, 8), out _, out _) ||
            !memory.Dword(owner, out uint liveSoldier) || liveSoldier != soldier ||
            !memory.Dword(FieldModelInstances + modelSlot * 4u, out uint liveModel) || liveModel != model ||
            !memory.Byte(model + 0x60, out byte liveFlags) || (liveFlags & 1) != 0 ||
            !memory.Byte(soldier + 0x24e, out byte liveAnimation) || liveAnimation != animation ||
            !memory.Word(soldier + 0x20a, out ushort liveStart) || liveStart != start ||
            !FieldSurfaceActive(field) || !hasFocus())
        {
            flyingSoldierPose = null;
            return;
        }

        var pose = (animation, start);
        if (flyingSoldierPose == pose) return;
        flyingSoldierPose = pose;
        // The guard raises from frames 1 to 15 and lowers in a separate segment.
        bool guard = animation == 3 && start == 0 && end == 14 * 16;
        bool windup = animation is 1 or 2 && start == 0;
        if ((!guard && !windup) || frame - start > 5 * 16) return;
        if (triggerCue != null)
            triggerCue(guard);
        else
            speech.Speak(guard ? "Soldier raising his guard." : "Soldier winding up.", interrupt: false);
    }

    private void UpdateDuelHealth(ushort field, Func<bool> hasFocus)
    {
        // The flying fight carries the hallway's two drawn bars into the new field.
        bool rubyDuel = field == RubyDragonDuel && rubyDuelFastPolling;
        if (!(field is 144 or 152 || rubyDuel) || !memory.Read(FieldBars, fieldBars, fieldBars.Length) ||
            !ReadDuelBar(0, rubyDuel ? 8 : 20, rubyDuel, out int player, out bool playerSettled) ||
            !ReadDuelBar(16, rubyDuel ? 170 : 190, rubyDuel, out int opponent, out bool opponentSettled) ||
            !FieldSurfaceActive(field))
        {
            if (!rubyDuel) spokenDuelHealth = null;
            return;
        }

        // The hallway draws the soldier's empty bar before it initializes the bar's value.
        if (field == 144 && opponent == 0 && spokenDuelHealth?.Field != field) return;

        var health = (field, player, opponent);
        if (!playerSettled || !opponentSettled || spokenDuelHealth == health || !hasFocus()) return;
        string playerName = rubyDuel ? "Laguna" : "Squall";
        string opponentName = rubyDuel ? "Ruby Dragon" : "Galbadian soldier";
        string playerStatus = $"{playerName} health about {player} percent.";
        string opponentStatus = $"{opponentName} health about {opponent} percent.";
        string message = playerStatus + " " + opponentStatus;
        if (spokenDuelHealth is { } previous && previous.Field == field)
        {
            if (previous.Player == player) message = opponentStatus;
            else if (previous.Opponent == opponent) message = playerStatus;
        }
        if (speech.Speak(message, interrupt: false)) spokenDuelHealth = health;
    }

    private string ReadPandoraContact(ushort field)
    {
        if (field is < 402 or > 466 || !FieldSurfaceActive(field) ||
            !memory.Word(PandoraPhase, out ushort phase) || phase != 19 ||
            !memory.Byte(CountdownVisible, out byte visible) || visible == 0 ||
            !memory.Byte(PandoraMapShown, out byte map) || map > 1 ||
            windows.ReadPandoraContact(FieldLoop) is not { } contact ||
            !FieldSurfaceActive(field) || !memory.Byte(PandoraMapShown, out byte liveMap) || liveMap != map)
            return null;

        if (map == 0) return contact.Open ? contact.Point + ". Open for boarding." : null;
        return "Esthar map. " + contact.Point + (contact.Open ? ". Open for boarding." : ". Upcoming.");
    }

    private void SpeakPandoraContact(string contact, long now, Func<bool> hasFocus)
    {
        if (contact == null || contact == spokenPandoraContact || now < pandoraRetryAfter || !hasFocus()) return;
        speech.ResetDeduplication();
        if (speech.Speak(contact, interrupt: false)) spokenPandoraContact = contact;
        else pandoraRetryAfter = now + 1000;
    }

    private bool ReadDuelBar(int offset, int x, bool rubyDuel, out int percent, out bool settled)
    {
        percent = 0;
        settled = false;
        int width = BitConverter.ToUInt16(fieldBars, offset + 10);
        int fill = BitConverter.ToUInt16(fieldBars, offset + 12);
        if ((fieldBars[offset + 14] & 0x80) == 0 || BitConverter.ToInt16(fieldBars, offset) != x ||
            BitConverter.ToInt16(fieldBars, offset + 2) != (rubyDuel ? 162 : 200) ||
            width != (rubyDuel ? 120 : 96) || fill > width) return false;
        if (rubyDuel)
        {
            // These bars store the target in pixels.
            settled = fill == BitConverter.ToUInt16(fieldBars, offset + 8);
        }
        else
        {
            int minimum = BitConverter.ToInt16(fieldBars, offset + 4);
            int maximum = BitConverter.ToInt16(fieldBars, offset + 6);
            int value = BitConverter.ToInt16(fieldBars, offset + 8);
            if (maximum <= minimum) return false;
            int target = (Math.Clamp(value, minimum, maximum) - minimum) * width / (maximum - minimum);
            settled = fill == target;
        }
        percent = fill == 0 ? 0 : fill == width ? 100 : Math.Clamp(5 * ((20 * fill + width / 2) / width), 5, 95);
        return true;
    }

    internal static string FocusMessage(MenuFocus focus, MenuFocus? prior)
    {
        string heading = Heading(focus.Owner);
        if (focus.Owner.Update == JunctionUpdate && focus.Text == "Junction") heading = null;
        if (prior is MenuFocus previous && heading == Heading(previous.Owner)) heading = null;
        string message = heading == null ? focus.Text : heading + ". " + focus.Text;
        if (AnnounceRank(focus, prior)) message += ". SeeD rank " + focus.SeeDRank;
        if (string.IsNullOrWhiteSpace(focus.Context)) return message;

        // Different spells can have exactly the same description. Repeat
        // it there, but keep shared instructions (such as GF paging) quiet.
        bool newSpell = focus.SelectionHelp && focus.Owner.Update == PartyMenuDetails.MagicUpdate &&
            prior?.Text != focus.Text;
        if (prior?.Context == focus.Context && !newSpell) return message;

        // Use the source of the text, independent of language. Keep questions
        // before responses and the hand/board summary after the focused card.
        bool after = focus.SelectionHelp || focus.Owner.Update is TripleTriadSpeech.UpdateRoutine or
            PartyMenuDetails.PartyJunctionUpdate or 0x004cba50 ||
            focus.Owner.Update == JunctionUpdate && focus.Owner.State != 0x2c ||
            focus.Owner.Update == ItemMenuUpdate && focus.Owner.State is 0xe or 0x10;
        if (!after) return focus.Context + " " + message;
        string separator = message.Length > 0 && ".!?…。！？".Contains(message[^1]) ? " " : ". ";
        return message + separator + focus.Context;
    }

    private bool WasSpoken(MenuFocus focus, bool renderedMenu)
    {
        if (TripleTriadSpeech.IsTradeReceipt(focus)) return focus == spoken;

        // Victory can show the same receipt through a text window and the result panel.
        if (focus.Owner.Loop == BattleResultsLoop && spoken is MenuFocus result &&
            result.Owner.Loop == BattleResultsLoop && focus.Owner.Update != result.Owner.Update &&
            focus.Text == result.Text && focus.Context == result.Context) return true;

        if (!renderedMenu) return focus == spoken;
        if (spokenMenu is not MenuFocus previous) return false;
        // The menu stack moves a selected row during its opening and closing
        // animation. Keep the same announcement while its content is stable.
        return focus.Owner.Loop == previous.Owner.Loop && focus.Owner.Module == previous.Owner.Module &&
            focus.Owner.Update == previous.Owner.Update &&
            (focus.Owner.Update != BattleUi || focus.Owner.State == previous.Owner.State) && focus.Text == previous.Text &&
            focus.Context == previous.Context && focus.SeeDRank == previous.SeeDRank;
    }

    private bool TryReadLoop(out uint loop)
    {
        loop = 0;
        return memory.Dword(GameContext, out uint context) && context >= 0x00400000 &&
            memory.Dword(context + ActiveLoop, out loop) && loop != 0;
    }

    // Italian Timber dialogue. Speak the current input sequence before the
    // short input window opens. Ignore the example embedded in the briefing.
    internal static string TrainKeypadPrompt(string text, TrainInput input)
    {
        if (text == "Inserire codice d'accesso") return "Via";
        if (!text.Contains("codice", StringComparison.OrdinalIgnoreCase)) return text;
        var match = System.Text.RegularExpressions.Regex.Match(text,
            @"(?i)\bcodice(?: d['’]accesso)?\s*(?:è|:)\s*([1-4])\s*([1-4])\s*([1-4])\s*([1-4])[\s!.“”]*$");
        if (!match.Success) return text;
        return input.Sequence(match.Groups[1].Value[0], match.Groups[2].Value[0],
            match.Groups[3].Value[0], match.Groups[4].Value[0]);
    }

    private MenuFocus DescribeEnteredDigits(MenuFocus focus)
    {
        if (focus.Context is not ("Enter tens" or "Enter hundreds")) return focus;

        // The guard keeps entered digits in separate visible windows.
        string ones = windows.ReadVisibleDigit(FieldLoop, 0, 0x23);
        string tens = focus.Context == "Enter hundreds" ? windows.ReadVisibleDigit(FieldLoop, 1, 0x22) : null;
        if (ones == null && tens == null ||
            !memory.Word(CurrentField, out ushort field) || field != 761) return focus;

        string entered = tens == null ? "" : "Tens entered. " + tens + ". ";
        if (ones != null) entered += "Ones entered. " + ones + ". ";
        return focus with { Context = entered + focus.Context };
    }

    private MenuFocus? ReadDelingBusStop(ushort field)
    {
        if (!FieldSurfaceActive(field)) return null;

        for (byte slot = 4; slot <= 5; slot++)
        {
            if (windows.ReadVisible(FieldLoop, slot, pageIcons: true) is MenuFocus stop &&
                DescribeDelingBusStop(stop) is MenuFocus caption && FieldSurfaceActive(field))
                return caption;
        }
        return null;
    }

    private static MenuFocus? DescribeDelingBusStop(MenuFocus caption)
    {
        // These stop captions can be drawn without a focused window.
        return caption.Owner is { Module: 0x01d2b420 or 0x01d2b45c, State: 7 } &&
            caption.Text.Contains("Press ", StringComparison.Ordinal) &&
            caption.Text.EndsWith("to get off.", StringComparison.Ordinal)
            ? caption with { Text = caption.Text.Replace("  ", " ", StringComparison.Ordinal) }
            : null;
    }

    private static MenuFocus? DescribeTombGuardControls(MenuFocus caption)
    {
        // Keep the guard's spoken button instruction together across line breaks.
        return caption.Owner.Module == 0x01d2b330 &&
            caption.Text.Contains("again while the map is displayed", StringComparison.Ordinal)
            ? caption with { Text = caption.Text.Replace("  ", " ", StringComparison.Ordinal) }
            : null;
    }

    private MenuFocus? ReadTombMap(ushort field)
    {
        (int entity, int layer) = field switch
        {
            761 => (33, 7), // Caraway's guard briefly shows the same map.
            783 => (15, 3),
            784 => (15, 2),
            785 or 786 => (12, 2),
            787 => (16, 5),
            788 => (16, 2),
            789 => (17, 6),
            790 => (17, 4),
            791 => (21, 2),
            _ => (-1, -1)
        };
        if (entity < 0 || !TombMapControlActive(field) ||
            !memory.Dword(FieldBackgrounds, out uint backgrounds) || backgrounds < 0x00400000)
            return null;

        // Background entities have their own records and share the field's entity table.
        uint slot = FieldEntities + (uint)entity * 4;
        if (!memory.Dword(slot, out uint tablet) || tablet != backgrounds + (uint)layer * BackgroundSize ||
            !BackgroundShown(tablet)) return null;

        // These are the two layers the game draws. The marker is optional.
        const string layout = "Map of the tomb. Two square rings surround a central chamber. " +
            "The entrance is at the bottom. Small rooms branch off the sides and top. " +
            "A short path from below leads into the center.";

        bool introduction = field == 761;
        string cell = null;
        if (!introduction && memory.Dword(slot + 4, out uint marker) &&
            marker == tablet + BackgroundSize && BackgroundShown(marker) && memory.Word(TombMarkerScrollX, out ushort x) &&
            memory.Word(TombMarkerScrollY, out ushort y) && BackgroundShown(marker) &&
            memory.Word(TombMarkerScrollX, out ushort liveX) && liveX == x &&
            memory.Word(TombMarkerScrollY, out ushort liveY) && liveY == y)
            cell = TombMarkerCell((short)x, (short)y);

        if (!BackgroundShown(tablet) || !TombMapControlActive(field) ||
            !memory.Dword(FieldBackgrounds, out uint liveBackgrounds) || liveBackgrounds != backgrounds ||
            !memory.Dword(slot, out uint liveTablet) || liveTablet != tablet) return null;

        string description = introduction ? layout + " Press Confirm to continue." : layout;
        if (cell != null) description += " X mark. " + cell + ".";
        return new MenuFocus(new MenuOwner(FieldLoop, field, tablet, 0), 0, 0, description);
    }

    private bool FieldSurfaceActive(ushort field) =>
        memory.Word(EngineMode, out ushort mode) && mode == 1 &&
        memory.Dword(FieldFlow, out uint flow) && flow == 4 &&
        memory.Byte(FieldTransition, out byte transition) && transition == 0 &&
        memory.Word(CurrentField, out ushort liveField) && liveField == field &&
        TryReadLoop(out uint loop) && loop == FieldLoop;

    private MenuFocus DescribeLauncherPush(MenuFocus caption)
    {
        if (caption.Owner is not { Module: 0x01d2b330, State: 7 } ||
            !caption.Text.EndsWith("repeatedly to push the launcher!", StringComparison.Ordinal) ||
            !FieldSurfaceActive(777) || !memory.Byte(FieldActorCount, out byte count) || count <= 8 ||
            !memory.Dword(FieldActors, out uint actors) || actors < 0x00400000) return caption;

        // This object rolls along the visible track while its prompt is open.
        uint launcher = actors + 8 * FieldActorSize;
        if (!memory.Word(launcher + 0x178, out ushort entity) || entity != 104 ||
            !memory.Word(launcher + 0x218, out ushort model) || model != 7 ||
            !memory.Byte(launcher + 0x160, out byte flags) || (flags & 8) != 0 ||
            !memory.Dword(launcher + 0x190, out uint position) || position is < 240 * 4096 or > 1010 * 4096 ||
            !FieldSurfaceActive(777)) return caption;

        string progress = (position / 4096) switch
        {
            >= 818 => "Launcher about three quarters across.",
            >= 625 => "Launcher halfway across.",
            >= 433 => "Launcher about a quarter across.",
            _ => "Launcher at the start of the track."
        };
        return caption with { Text = progress, Context = caption.Text };
    }

    private MenuFocus? DescribeMissileTerminal(MenuFocus? focus)
    {
        if (!FieldSurfaceActive(MissileTerminal) || !memory.Byte(FieldControlOff, out byte control) || control != 1 ||
            !memory.Dword(FieldBackgrounds, out uint backgrounds) || backgrounds < 0x00400000)
            return focus;

        MenuFocus? caption = focus ?? windows.ReadVisible(FieldLoop, 1, pageIcons: true);
        if (caption is not MenuFocus help || help.Owner is not { Module: 0x01d2b36c, State: 7 }) return focus;

        // The ratio bar scrolls horizontally. The upload selection uses the
        // background frame for the Yes/No highlight. Both keep a native help window open.
        if (help.Text.StartsWith("Right directional button to increase.", StringComparison.Ordinal) &&
            ReadBackgroundLayer(backgrounds, 21, 37, 269, out ushort panel) && panel == 0 &&
            ReadBackgroundLayer(backgrounds, 22, 38, 273, out ushort bar) && bar == 0 &&
            memory.Word(MissileRatioScroll, out ushort scroll) && (short)scroll is >= -156 and <= 0 &&
            FieldSurfaceActive(MissileTerminal) && memory.Word(MissileRatioScroll, out ushort current) && current == scroll)
        {
            int fill = -(short)scroll;
            string ratio = fill switch
            {
                0 => "Error ratio at minimum.",
                156 => "Error ratio at maximum.",
                _ => $"Error ratio gauge about {(fill * 20 + 78) / 156 * 5} percent full."
            };
            return help with { Text = ratio, Context = help.Text };
        }

        if (help.Text.StartsWith("Use directional button to change.", StringComparison.Ordinal) &&
            ReadBackgroundLayer(backgrounds, 24, 40, 286, out ushort upload) && upload == 0 &&
            ReadBackgroundLayer(backgrounds, 25, 41, 290, out ushort choice) && choice is 0 or 64 &&
            FieldSurfaceActive(MissileTerminal) && ReadBackgroundLayer(backgrounds, 25, 41, 290, out ushort live) && live == choice)
            return help with { Text = choice == 0 ? "Yes" : "No", Context = "Data upload. OK to upload? " + help.Text };

        return focus;
    }

    private MenuFocus? ReadOdinCode(ushort field)
    {
        if (field != OdinTower || !FieldSurfaceActive(field) ||
            !memory.Byte(FieldControlOff, out byte control) || control != 1 ||
            !memory.Byte(OdinCodePosition, out byte position) || position is < 1 or > 5 ||
            !memory.Dword(FieldBackgrounds, out uint backgrounds) || backgrounds < 0x00400000)
            return null;

        // The active digit layers occupy entity slots 28 through 24. BGDRAW
        // stores the image number shifted by six, with images zero through nine.
        ushort selectedFrame = 0;
        for (int index = 0; index < 5; index++)
        {
            if (!ReadBackgroundLayer(backgrounds, (uint)(10 - index), (uint)(28 - index),
                    (ushort)(217 - 14 * index), out ushort digit) || digit > 9 * 64 || digit % 64 != 0)
                return null;
            if (index == position - 1) selectedFrame = digit;
        }

        if (!FieldSurfaceActive(field) ||
            !memory.Byte(OdinCodePosition, out byte livePosition) || livePosition != position ||
            !memory.Dword(FieldBackgrounds, out uint liveBackgrounds) || liveBackgrounds != backgrounds ||
            !ReadBackgroundLayer(backgrounds, (uint)(11 - position), (uint)(29 - position),
                (ushort)(231 - 14 * position), out ushort liveFrame) || liveFrame != selectedFrame)
            return null;

        const string instructions = "Odin's code. Up and Down select a digit. Left and Right change it. Press Menu to submit.";
        return new MenuFocus(new MenuOwner(FieldLoop, field, backgrounds, 0), position, 0,
            $"Digit {position} of 5, {selectedFrame / 64}.", instructions);
    }

    private bool ReadBackgroundLayer(uint backgrounds, uint index, uint scriptSlot, ushort script, out ushort frame)
    {
        frame = ushort.MaxValue;
        uint layer = backgrounds + index * BackgroundSize;
        return memory.Dword(FieldEntities + scriptSlot * 4, out uint owner) && owner == layer &&
            memory.Word(layer + 0x178, out ushort entity) && entity == script &&
            memory.Word(layer + BackgroundFlags, out ushort flags) && (flags & 0x1000) != 0 &&
            memory.Word(layer + BackgroundFrame, out frame);
    }

    private void UpdateDelingGlass(ushort field, long now, Func<bool> hasFocus)
    {
        const ushort mansion = 721;
        if (field != mansion || !memory.Word(StoryProgress, out ushort story) || story is < 382 or >= 384)
        {
            observedGlassInCase = false;
            glassRetryAfter = 0;
            return;
        }

        if (!FieldSurfaceActive(mansion) || !memory.Byte(DelingStudyFlags, out byte study)) return;
        if ((study & 1) == 0)
        {
            observedGlassInCase = true;
            return;
        }

        if (!observedGlassInCase || now < glassRetryAfter || !GlassCaseShowsPickup() ||
            !FieldSurfaceActive(mansion) || !hasFocus()) return;

        speech.ResetDeduplication();
        if (speech.Speak("Quistis takes a glass.", interrupt: false))
            observedGlassInCase = false;
        else
            glassRetryAfter = now + 350;
    }

    private void UpdateDelingGrate(ushort field, long now, Func<bool> hasFocus)
    {
        bool sewerActive = field is >= 764 and <= 766 && FieldSurfaceActive(field);
        if (field != grateField || !sewerActive)
        {
            grateField = field;
            observedClosedGrates = 0;
            grateRetryAfter = 0;
        }

        if (!sewerActive) return;
        FieldReader.ReadDelingGrates(memory, field, out int closed, out int opened);
        observedClosedGrates |= closed;
        int visibleOpenings = observedClosedGrates & opened;

        if (visibleOpenings == 0 || now < grateRetryAfter || !FieldSurfaceActive(field) || !hasFocus()) return;
        speech.ResetDeduplication();
        if (speech.Speak("The grated door opens.", interrupt: false))
            observedClosedGrates &= ~visibleOpenings;
        else
            grateRetryAfter = now + 350;
    }

    private bool GlassCaseShowsPickup()
    {
        if (!memory.Dword(FieldBackgrounds, out uint backgrounds) || backgrounds == 0) return false;
        // The cup layer changes to background frame 3 when Quistis removes the glass.
        uint cup = backgrounds;
        return memory.Word(cup + 0x178, out ushort script) && script == 115 &&
            memory.Word(cup + BackgroundFlags, out ushort drawn) && (drawn & 0x1000) != 0 &&
            memory.Word(cup + BackgroundFrame, out ushort frame) && frame == 3 * 64;
    }

    private bool TombMapControlActive(ushort field) =>
        FieldSurfaceActive(field) && memory.Byte(FieldControlOff, out byte control) && control == 1 &&
        (field == 761 || memory.Word(FieldHeldButtons, out ushort controls) && (controls & 0x100) != 0);

    private bool BackgroundShown(uint entity) =>
        memory.Word(entity + BackgroundFlags, out ushort flags) && (flags & 0x1000) != 0 &&
        memory.Word(entity + BackgroundFrame, out ushort frame) && frame == 0;

    private static string TombMarkerCell(short x, short y) => (x, y) switch
    {
        (-3, -41) => "Entrance corridor",
        (-3, -31) => "Outer ring, bottom middle",
        (16, -31) => "Outer ring, bottom right bend",
        (-19, -31) => "Outer ring, bottom left bend",
        (31, -15) => "Outer ring, bottom right corner",
        (-34, -15) => "Outer ring, bottom left corner",
        (31, 1) => "Outer ring, right side",
        (-34, 1) => "Outer ring, left side",
        (31, 20) => "Outer ring, top right corner",
        (-34, 20) => "Outer ring, top left corner",
        (16, 37) => "Outer ring, top right bend",
        (-19, 36) => "Outer ring, top left bend",
        (-3, 37) => "Outer ring, top middle",
        (16, -15) => "Inner ring, bottom right corner",
        (-19, -15) => "Inner ring, bottom left corner",
        (-4, -15) => "Inner ring, bottom middle",
        (16, 1) => "Inner ring, right side",
        (-19, 1) => "Inner ring, left side",
        (16, 20) => "Inner ring, top right corner",
        (-19, 20) => "Inner ring, top left corner",
        (-4, 20) => "Inner ring, top middle",
        (-2, -8) => "Approach below the central chamber",
        (9, 1) => "Approach to the right of the central chamber",
        (-2, 11) => "Approach above the central chamber",
        (-14, 1) => "Approach to the left of the central chamber",
        (-41, 1) => "Corridor to the left room",
        (38, 1) => "Corridor to the right room",
        (-4, 46) => "Corridor to the top room",
        (-50, 1) => "Left room",
        (48, -1) => "Right room",
        (-4, 56) => "Top room",
        (-2, 1) => "Central chamber",
        _ => null
    };

    // Field 177 runs either the guided tour or the interactive directory.
    // Both disable movement. The tour tests script byte 434, bit 5, and
    // leaves the cursor index at zero between every pair of speech windows.
    internal static bool DirectoryInteractive(byte mode) => (mode & 0x20) == 0;

    private MenuFocus? ReadGardenDirectory()
    {
        // The directory labels are part of the field background. The field
        // script moves its hand through this index while player control is off.
        if (!memory.Word(CurrentField, out ushort field) || field != GardenDirectoryField ||
            !memory.Word(EngineMode, out ushort mode) || mode != 1 ||
            !memory.Dword(FieldFlow, out uint flow) || flow != 4 ||
            !memory.Byte(FieldControlOff, out byte control) || control != 1 ||
            !memory.Byte(GardenDirectoryMode, out byte modeFlags) || !DirectoryInteractive(modeFlags) ||
            !memory.Byte(GardenDirectorySelection, out byte selected) || selected >= GardenDirectoryLabels.Length ||
            !memory.Byte(FieldTransition, out byte transition) || transition != 0 ||
            !memory.Byte(GardenDirectoryMode, out byte currentFlags) || currentFlags != modeFlags ||
            !memory.Word(CurrentField, out field) || field != GardenDirectoryField ||
            !TryReadLoop(out uint loop) || loop != FieldLoop)
            return null;

        return new MenuFocus(new MenuOwner(FieldLoop, GardenDirectoryField, GardenDirectorySelection, 0),
            0, selected, GardenDirectoryLabels[selected]);
    }

    private MenuFocus? ReadEstharDirectory(ushort field)
    {
        if (field is not (431 or 432) || !FieldSurfaceActive(field) ||
            !memory.Byte(FieldControlOff, out byte control) || control != 1 ||
            !memory.Dword(FieldBackgrounds, out uint layers) || layers < 0x00400000) return null;

        uint selection = field == 431 ? EstharDirectorySelection : EstharLaterDirectorySelection;
        if (!memory.Byte(selection, out byte selected) || selected is < 1 or > 9) return null;
        // The opening prompt uses the first two layers. The shop choices
        // use the next visible button in the directory, including Exit.
        uint layer = (uint)(selected <= 2 ? selected - 1 : selected + 2);
        // The owner table retains empty actor slots after the engine compacts the actor array.
        if (!memory.Byte(FieldActorSlots, out byte actorSlots) ||
            !memory.Byte(FieldLineCount, out byte lineCount) ||
            !memory.Byte(FieldBackgroundCount, out byte count) || layer >= count) return null;
        uint scriptSlot = (uint)(actorSlots + lineCount) + layer;
        ushort owner = field == 431 ? (ushort)(selected <= 2 ? 366 + (selected - 1) * 4 : 390 + (selected - 3) * 6) :
            (ushort)(selected <= 2 ? 71 + (selected - 1) * 4 : 95 + (selected - 3) * 6);
        if (scriptSlot >= (FieldLineCount - FieldEntities) / 4 ||
            !ReadBackgroundLayer(layers, layer, scriptSlot, owner, out ushort frame) || frame != 0 ||
            !FieldSurfaceActive(field) || !memory.Byte(selection, out byte liveSelection) || liveSelection != selected)
            return null;

        return new MenuFocus(new MenuOwner(FieldLoop, field, selection, selected <= 2 ? 1u : 2u),
            0, selected, EstharDirectoryLabels[selected - 1], selected <= 2 ? "Use the shopping directory?" : null);
    }

    private MenuFocus? ReadGameOver()
    {
        // The text is part of the game-over field's artwork.
        if (!memory.Word(CurrentField, out ushort field) || field != 75 ||
            !memory.Word(EngineMode, out ushort mode) || mode != 1 ||
            !memory.Dword(FieldFlow, out uint flow) || flow != 4 ||
            !memory.Byte(FieldControlOff, out byte control) || control != 1 ||
            !memory.Byte(FieldTransition, out byte transition) || transition != 0 ||
            !memory.Word(CurrentField, out field) || field != 75 ||
            !TryReadLoop(out uint loop) || loop != FieldLoop) return null;
        return new MenuFocus(new MenuOwner(FieldLoop, 75, CurrentField, 0), 0, 0, "Game over");
    }

    private MenuFocus? ReadIrvineSeated(ushort field)
    {
        const ushort rehearsal = 633;
        const uint step = 0x01cfeb0c, ready = 0x01cfedb9;
        if (field != rehearsal || !FieldSurfaceActive(field) ||
            !memory.Word(StoryProgress, out ushort story) || story != 692 ||
            !memory.Byte(step, out byte phase) || phase is not (1 or 3 or 4) ||
            !memory.Byte(ready, out byte input) || input != 0 ||
            !memory.Byte(FieldControlOff, out byte control) || control != 1 ||
            !memory.Word(FieldPlayerIndex, out ushort player) ||
            !memory.Byte(FieldActorCount, out byte count) || count > 64 || player >= count ||
            !memory.Dword(FieldActors, out uint actors) || actors < 0x00400000) return null;

        uint irvine = actors + player * FieldActorSize;
        if (!memory.Word(irvine + 0x178, out ushort entity) || entity != 8 ||
            !memory.Word(irvine + 0x218, out ushort model) || model != 2 ||
            !memory.Byte(irvine + 0x160, out byte flags) || (flags & 8) != 0 ||
            !memory.Byte(irvine + 0x24e, out byte animation) || animation != 3 ||
            !memory.Word(irvine + 0x166, out ushort entry) ||
            !memory.Word(irvine + 0x176, out ushort instruction) || instruction - entry is < 5 or > 17 ||
            !FieldSurfaceActive(field)) return null;

        // Irvine is in the seated animation while the field script waits for movement.
        return new MenuFocus(new MenuOwner(FieldLoop, rehearsal, irvine, 3), 0, 0,
            "Irvine is seated. Press a direction to stand.");
    }

    private MenuFocus? ReadStudyPanel(ushort field)
    {
        if (field is not (StudyPanelHome or StudyPanelFestival) || !FieldSurfaceActive(field) ||
            !memory.Byte(FieldControlOff, out byte control) || control != 1 ||
            !memory.Byte(StudyPanelInputState, out byte state) || state != 0 ||
            !memory.Byte(StudyPanelSelection, out byte row)) return null;

        // The field script moves the drawn hand between these links.
        // The article reader and screen transitions use input state two.
        string label = (field, row) switch
        {
            (StudyPanelHome, 2) => "Tutorial",
            (StudyPanelHome, 4) => "Basic knowledge",
            (StudyPanelHome, 6) => "About Garden",
            (StudyPanelHome, 8) => "A Message from Garden",
            (StudyPanelHome, 10) => "Garden Square",
            (StudyPanelHome, 12) => "School Festival Committee",
            (StudyPanelFestival, 2) => "Selphie's introduction",
            (StudyPanelFestival, 4) => "Friends' pages",
            (StudyPanelFestival, 6) => "Selphie's diary",
            (StudyPanelFestival, 8) when memory.Byte(StudyPanelLagunaLink, out byte unlocked) && unlocked == 1 =>
                "Sir Laguna's Page",
            (StudyPanelFestival, 10) => "Back",
            _ => null
        };
        if (label == null || !FieldSurfaceActive(field) ||
            !memory.Byte(StudyPanelSelection, out byte currentRow) || currentRow != row ||
            !memory.Byte(StudyPanelInputState, out byte currentState) || currentState != state)
            return null;

        return new MenuFocus(new MenuOwner(FieldLoop, field, StudyPanelSelection, row), row, 0, label);
    }

    private MenuFocus? ReadLadder()
    {
        // The prison bridge reuses the climbing animation with horizontal controls.
        if (!memory.Word(CurrentField, out ushort field) || field == PrisonBridge ||
            !memory.Word(EngineMode, out ushort mode) || mode != 1 ||
            !memory.Dword(FieldFlow, out uint flow) || flow != 4 ||
            !memory.Byte(FieldControlOff, out byte control) || control != 0 ||
            !memory.Byte(FieldTransition, out byte transition) || transition != 0 ||
            !memory.Word(FieldPlayerIndex, out ushort player) ||
            !memory.Byte(FieldActorCount, out byte count) || count > 64 || player >= count ||
            !memory.Dword(FieldActors, out uint actors) || actors < 0x00400000) return null;

        uint actor = actors + FieldActorSize * player;
        if (!memory.Byte(actor + 0x160, out byte flags) || (flags & 8) != 0 ||
            !memory.Byte(actor + 0x23c, out byte motion) ||
            !memory.Word(actor + 0x21e, out ushort phase) || phase != 1 ||
            !memory.Word(CurrentField, out ushort liveField) || liveField != field ||
            !TryReadLoop(out uint loop) || loop != FieldLoop) return null;

        // The upper MD ladder changes to the one-segment climb after the field jump.
        if ((field, motion) == (201, 3) && memory.Word(actor + 0x21a, out ushort direction) && direction == 1)
            return new MenuFocus(new MenuOwner(loop, field, actor, motion), 0, 0, "Ladder. Hold Up to climb.");
        if (motion != 4) return null;
        return new MenuFocus(new MenuOwner(loop, field, actor, motion), 0, 0, "Ladder. Use Up or Down to climb.");
    }

    private MenuFocus DescribeDialogueBackdrop(MenuFocus dialogue)
    {
        if (!memory.Word(CurrentField, out ushort field) || field is not (320 or 926) ||
            !memory.Byte(FieldTransition, out byte transition) || transition != 0) return dialogue;


        if (field == 926 && dialogue.Text.EndsWith("“This is creepy... What is it?”", StringComparison.Ordinal) &&
            memory.Word(StoryProgress, out ushort story) && story == 270)
        {
            // The camera holds on the TV while these words are on the backdrop.
            return dialogue with { Context = "Red letters repeat on the outdoor TV. Bring me back. " +
                "There I am alive. Here I will never let you forget about me." };
        }

        if (field != 320 || !dialogue.Text.Contains("It's a white bone, alright... Hey, I know this place...",
                StringComparison.Ordinal) || !memory.Dword(FieldFlow, out uint flow) || flow != 4 ||
            !memory.Byte(DolletPaintingProgress, out byte progress) || (progress & 64) != 0 ||
            !memory.Word(CurrentField, out ushort liveField) || liveField != field) return dialogue;

        // The field script chooses the visible painting layer from bits 4 and 16.
        string landmark = (progress & 16) != 0 ? "the street outside the artist's house" :
            (progress & 4) != 0 ? "the street below the pub bridge" : "the fountain in Dollet's town square";
        return dialogue with { Context = $"The painting shows {landmark}." };
    }

    private MenuFocus? ReadTimberWindow()
    {
        const ushort backAlley = 897;
        const ushort upstairs = 911;
        if (!memory.Word(CurrentField, out ushort field) || field != backAlley ||
            !memory.Word(PreviousField, out ushort previous) || previous != upstairs ||
            !memory.Word(EngineMode, out ushort mode) || mode != 1 ||
            !memory.Dword(FieldFlow, out uint flow) || flow != 4 ||
            !memory.Byte(FieldControlOff, out byte control) || control != 1 ||
            !memory.Byte(FieldTransition, out byte transition) || transition != 0 ||
            !memory.Word(FieldPlayerIndex, out ushort player) ||
            !memory.Byte(FieldActorCount, out byte count) || count > 64 || player >= count ||
            !memory.Dword(FieldActors, out uint actors) || actors < 0x00400000) return null;

        // Looking out of the window loads the alley with the player on the
        // balcony. Entering through the pub puts the player at ground level.
        uint actor = actors + FieldActorSize * player;
        if (!memory.Dword(actor + 0x198, out uint height) || height != 649 * 4096 ||
            !memory.Word(CurrentField, out ushort liveField) || liveField != field ||
            !TryReadLoop(out uint loop) || loop != FieldLoop) return null;

        string text = "The upstairs window looks down into the alley behind the pub.";
        uint marker = actors + FieldActorSize * 8;
        if (count > 8 && memory.Word(marker + 0x218, out ushort model) && model == 14 &&
            memory.Byte(marker + 0x160, out byte flags) && (flags & 8) == 0)
            text += " A save point glows below the window.";
        return new MenuFocus(new MenuOwner(loop, field, PreviousField, 0), 0, 0, text + " Press Confirm to return to the room.");
    }

    private MenuFocus? ReadDrivingHelp()
    {
        // This world-map help window draws without becoming the focused dialogue.
        if (!memory.Word(EngineMode, out ushort mode) || mode != 2 ||
            windows.ReadVisible(WorldMapLoop, 0, pageIcons: true) is not MenuFocus help ||
            !TryReadLoop(out uint loop) || loop != WorldMapLoop) return null;

        const string travel = "Use the Triple Triad control to go forward, Cancel to reverse, and Confirm to get in or out. ";
        string controls = help.Text switch
        {
            string text when text.StartsWith("How to drive", StringComparison.Ordinal) =>
                "How to drive. " + travel + "Steer with the direction buttons.",
            string text when text.StartsWith("Garden Controls", StringComparison.Ordinal) =>
                "Garden Controls. " + travel + "Steer with the direction buttons. Press Menu to go to the cockpit.",
            string text when text.StartsWith("How to ride a Chocobo", StringComparison.Ordinal) =>
                "How to ride a Chocobo. Use the direction buttons to run and Confirm to get off.",
            string text when text.StartsWith("Spaceship Controls", StringComparison.Ordinal) =>
                "Spaceship Controls. " + travel + "Use the direction buttons to climb, descend or steer. Press Menu to go to the cockpit.",
            _ => null
        };
        return controls == null ? null : help with { Text = controls + " Use Change Point of View to switch the camera." };
    }

    private MenuFocus? ReadBattleFocus(uint loop, out string notice, out MenuOwner? renderedOwner,
        out string status)
    {
        notice = null;
        renderedOwner = null;
        status = null;
        if (capture == null || !capture.TryRead(frame)) return null;
        MenuOwner owner = MenuFrameReader.GetOwner(frame);
        if (owner.Loop != loop || owner.Update != BattleUi) return null;
        // The party window can stay visible while the command hand changes
        // owner. Losing a cursor frame must not release a held D-pad chord.
        if ((owner.State >> 16) is 3 or 4 && !windows.IsBattleScanOpen()) partyFrame = owner;
        if (!MatchesBattleFocus(owner)) return null;
        var text = MenuFrameReader.ReadText(frame);
        var cursors = MenuFrameReader.ReadCursors(frame);
        byte targets = frame[MenuCapture.BattleTargetStart + 4];
        bool coveringList = frame[MenuCapture.BattleTargetStart + 5] == 1;
        MenuFocus? focus;
        if ((owner.State >> 16) is 3 or 4 && ((owner.State >> 8) & 0xff) == 2 && targets != 0)
        {
            // The mask belongs to the hand drawn over the combatant. The
            // command hand remains by Attack while the target hand moves.
            if (!memory.Byte(BattleTargets, out byte current) || current != targets) return null;
            string enemyName = coveringList ? ReadBattleEnemyName(owner, text, cursors, targets) : null;
            bool bothUltimeciaTargetsListed = coveringList && HasBothUltimeciaTargets(text);
            // Match the target numbers used for damage popups when two combatants can be selected.
            int selectableEnemies = memory.Byte(BattleSelectableCombatants, out byte selectable)
                ? selectable & 0xf8 : 0;
            bool distinguishEnemies = (selectableEnemies & targets) != 0 &&
                (selectableEnemies & (selectableEnemies - 1)) != 0;
            var selected = new List<string>();
            for (int index = 0; index < 8; ++index)
            {
                if ((targets & (1 << index)) == 0) continue;
                if (index < 3)
                {
                    selected.Add(ReadBattlePartyTarget(index, out _));
                    continue;
                }
                // With the optional name list closed, bind the rendered target
                // hand to the same live combatant descriptor used by popups.
                string namedEnemy = ReadSelectedUltimeciaBodyName(index, selectable, bothUltimeciaTargetsListed) ?? enemyName;
                if (namedEnemy == null && (selectableEnemies & (1 << index)) != 0 &&
                    memory.Dword(BattleCombatants + (uint)index * 0xd0, out uint model))
                    namedEnemy = ReadCombatantName((byte)index, model, out _);
                if (namedEnemy != null && distinguishEnemies)
                    namedEnemy = $"{namedEnemy}, target {index - 2}";
                selected.Add(norgOrbs.DescribeTarget(index) ?? namedEnemy ?? "enemy " + (index - 2));
            }
            if (!memory.Byte(BattleTargets, out current) || current != targets ||
                (selectableEnemies != 0 && (!memory.Byte(BattleSelectableCombatants, out byte stillActive) ||
                    stillActive != selectable))) return null;
            focus = new MenuFocus(owner, targets, 0, "Target. " + string.Join(", ", selected));
        }
        else
        {
            // Draw can show two hands simultaneously. The far-right hand
            // belongs to Stock or Cast, above the active spell list.
            var drawChoice = text.Where(row => row.Y is 171 or 184 && row.Text is "Stock" or "Cast").ToList();
            focus = drawChoice.Count == 2 && drawChoice[0].X == drawChoice[1].X
                ? FindFocus(owner, drawChoice, cursors) : null;
            // The target hand can briefly overlap the quantity of the item or spell used.
            focus ??= FindFocus(owner, text, cursors, allowNumericLabel: false);
            if (focus is MenuFocus { Text: "Attack" } attack && BattleLimitArrowVisible(owner))
                focus = attack with { Text = "Attack. Limit Break available. Hold Right and press Confirm." };
            if (focus is MenuFocus command && ((owner.State >> 8) & 0xff) == 4 && (owner.State & 0xff) <= 2)
            {
                // The command renderer uses a separate palette for unavailable battle rows.
                if (memory.Byte(BattleCommandRow, out byte row) && row < 4 &&
                    text.Exists(label => label.X == 32 && label.Y == 159 + row * 13 &&
                        label.Palette == BattleUnavailablePalette && label.Text == command.Text))
                    command = command with { Text = command.Text + ", unavailable" };
                string partyMember = ReadBattlePartyTarget((int)(owner.State & 0xff), out bool rolling, allowUnnamed: false);
                focus = partyMember != null ? command with { Context = partyMember + "." } : command;
                // Do not restart the same command on every damage animation.
                if (rolling && spokenMenu is MenuFocus prior && prior.Owner == owner && prior.Text == command.Text &&
                    prior.Context?.StartsWith(partyMember + ", ", StringComparison.Ordinal) == true) focus = prior;
                else if (spokenMenu is MenuFocus same && same.Owner == owner && same.Text == command.Text &&
                    battleParty.AlreadyReading(partyMember)) spokenMenu = focus;
            }
            if (focus is MenuFocus spell && spell.Text == "????")
            {
                int battlePane = (int)((owner.State >> 8) & 0xff);
                int drawRow = battlePane == 2 && spell.Y is >= 151 and <= 211
                    ? 1 + text.Count(row => row.X == spell.X && row.Y >= 151 && row.Y < spell.Y &&
                        (spell.Y - row.Y) % 13 == 0) : 0;
                focus = spell with { Text = drawRow == 0 ? "Unknown spell" : "Unknown spell, row " + drawRow };
            }
            focus = ReadBattleItemPage(owner, cursors, focus) ?? focus;
            if (focus == null && coveringList && cursors.Count == 1 && cursors[0].X == 36 && cursors[0].Y >= 158 &&
                memory.Byte(owner.Module + 0x2a, out byte child) && child == 1 &&
                memory.Byte(owner.Module + 0x2b, out byte targetIndex) && targetIndex == 0xff &&
                memory.Word(owner.Module + 0x30, out ushort openness) && openness == 0x1000 &&
                !text.Any(row => Math.Abs(row.Y - cursors[0].Y) <= 3 && row.X >= cursors[0].X && row.X < 224))
                focus = new MenuFocus(owner, cursors[0].X, cursors[0].Y, "Empty list");
            if (focus == null)
            {
                bool animation = cursors.Count == 0 && (owner.State & 0xff) == 0xff;
                string popup = string.Join(" ", text.Where(row => (
                        cursors.Count == 0 && row.Y == 91 && row.X >= 59 ||
                        cursors.Count == 0 && row.Y == 103 && row.X == 128 && row.Text == "Can't select" ||
                        animation && row.Y == 188) && row.Text.Any(char.IsLetter))
                    .OrderBy(row => row.Y).ThenBy(row => row.X).Select(row => row.Text));
                if (popup.Length > 0) focus = new MenuFocus(owner, 0, 0, popup);
            }
        }
        if (!MatchesBattleFocus(owner)) return null;
        renderedOwner = owner;
        if (BattleStatusPanelFullyVisible())
            status = ReadBattleStatusLabels(text);
        // The top battle banner is drawn even while a command hand is visible.
        bool sorceressCountdown = memory.Word(BattleEncounter, out ushort encounter) && encounter == 813;
        notice = string.Join(" ", text.Where(row => row.Y is >= 0 and < 35 &&
                (row.Text.Any(char.IsLetter) || sorceressCountdown && row.Text is ("5" or "4" or "3" or "2" or "1")))
            .OrderBy(row => row.Y).ThenBy(row => row.X).Select(row => row.Text));
        return focus;
    }

    private void SpeakBattleNotice(string notice, string spokenFocus, long now, Func<bool> hasFocus)
    {
        if (notice == null) return;
        if (notice.Length == 0)
        {
            ResetBattleNotice();
            return;
        }
        if (notice == spokenFocus)
        {
            spokenBattleNotice = notice;
            return;
        }
        if (notice == spokenBattleNotice || now < battleNoticeRetryAfter || !hasFocus()) return;
        speech.ResetDeduplication();
        if (speech.Speak(notice, interrupt: false)) spokenBattleNotice = notice;
        else battleNoticeRetryAfter = now + 250;
    }

    private void ResetBattleNotice()
    {
        spokenBattleNotice = null;
        battleNoticeRetryAfter = 0;
    }

    private void SpeakBattleEffects(MenuOwner? renderedOwner, string status, long now, Func<bool> hasFocus)
    {
        SpeakBattlePopups(hasFocus);
        if (renderedOwner is not MenuOwner owner) return;

        SpeakBattleInvincibility(owner, now, hasFocus);
        if (memory.Word(BattleStatusWidth, out ushort width) && width == 0)
        {
            spokenBattleStatus = null;
            battleStatusRetryAfter = 0;
            return;
        }
        if (status == null || status == spokenBattleStatus || now < battleStatusRetryAfter ||
            !hasFocus() || !MatchesBattleFocus(owner) || !BattleStatusPanelFullyVisible()) return;

        speech.ResetDeduplication();
        if (speech.Speak(status, interrupt: false)) spokenBattleStatus = status;
        else battleStatusRetryAfter = now + 250;
    }

    private bool BattleStatusPanelFullyVisible() =>
        memory.Word(BattleStatusWidth, out ushort width) && width == 0x1000 &&
        memory.Word(BattleStatusScroll, out ushort scroll) && scroll == 0 &&
        memory.Byte(BattleStatusMode, out byte mode) && mode == 0x40;

    internal static string ReadBattleStatusLabels(List<MenuText> text)
    {
        // The native status panel draws one effect beside each visible party row.
        var effects = new List<string>(3);
        for (int y = 173; y <= 199; y += 13)
        {
            string name = text.Find(row => row.X == 136 && row.Y == y).Text;
            string effect = text.Find(row => row.X == 224 && row.Y == y).Text;
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(effect))
                effects.Add($"{name}, {effect}");
        }
        return effects.Count == 0 ? null : "Battle status. " + string.Join(". ", effects) + ".";
    }

    private void SpeakBattleInvincibility(MenuOwner owner, long now, Func<bool> hasFocus)
    {
        if (now < invincibilityRetryAfter || !hasFocus() || !MatchesBattleFocus(owner)) return;

        // The game renders a living party member's model translucent while this status is active.
        for (uint slot = 0; slot < announcedInvincibility.Length; slot++)
        {
            uint combatant = BattleCombatants + slot * 0xd0;
            if (!memory.Dword(combatant + 0x18, out uint hp) || hp > 9999 ||
                !memory.Dword(combatant + 0xc, out uint status)) continue;
            string name = ReadBattlePartyName(slot);
            if (name == null || hp == 0)
            {
                announcedInvincibility[slot] = null;
                continue;
            }

            bool protectedNow = (status & BattleInvincibleStatus) != 0;
            bool announced = announcedInvincibility[slot] == name;
            if (protectedNow == announced)
            {
                if (!protectedNow) announcedInvincibility[slot] = null;
                continue;
            }

            if (!MatchesBattleFocus(owner) || ReadBattlePartyName(slot) != name ||
                !memory.Dword(combatant + 0x18, out uint liveHp) || liveHp is 0 or > 9999 ||
                !memory.Dword(combatant + 0xc, out uint liveStatus) ||
                (liveStatus & BattleInvincibleStatus) != (status & BattleInvincibleStatus) || !hasFocus()) return;

            speech.ResetDeduplication();
            string message = protectedNow ? $"{name} is invincible." : $"{name}'s invincibility wore off.";
            if (speech.Speak(message, interrupt: false)) announcedInvincibility[slot] = protectedNow ? name : null;
            else invincibilityRetryAfter = now + 250;
            return;
        }
    }

    internal bool PollBattlePad(NavigationPad pad, Func<bool> hasFocus)
    {
        bool Current(MenuOwner frameOwner) => hasFocus() && TryReadLoop(out uint loop) && loop == BattleLoop &&
            memory.Dword(BattleUi, out uint ui) && ui == frameOwner.Module &&
            memory.Word(EngineMode, out ushort mode) && mode == (frameOwner.State >> 16);
        if (partyFrame is not MenuOwner owner || !Current(owner) || !battleParty.HudVisible(owner.Module))
        {
            battleParty.Cancel();
            return false;
        }
        NavigationAction action = pad.NextPartyAction();
        if (action != NavigationAction.None || battleParty.Pending)
            battleParty.Announce(action, owner.Module, () => Current(owner));
        return true;
    }

    private void ResetBattleEffects()
    {
        partyFrame = null;
        battleParty.Reset();
        Array.Clear(announcedInvincibility);
        invincibilityRetryAfter = 0;
        spokenBattleStatus = null;
        battleStatusRetryAfter = 0;
    }

    private void SpeakBattlePopups(Func<bool> hasFocus)
    {
        int count = capture?.ReadBattlePopups(battlePopups) ?? 0;
        if (count <= 0 || count > MenuCapture.MaxBattlePopups || !hasFocus() ||
            !TryReadLoop(out uint loop) || loop != BattleLoop ||
            !memory.Word(EngineMode, out ushort mode) || mode is not (3 or 4)) return;

        // The native popup timestamps use GetTickCount64, like the rendered menu frames.
        long tick = Environment.TickCount64;
        var messages = new List<string>(count);
        for (int index = 0; index < count; index++)
        {
            var entry = battlePopups.AsSpan(index * MenuCapture.BattlePopupSize, MenuCapture.BattlePopupSize);
            long time = BinaryPrimitives.ReadInt64LittleEndian(entry);
            byte slot = entry[10];
            byte recovery = entry[11];
            if (time == 0 || tick - time is < 0 or > 900 || slot >= 8 || recovery > 1) continue;

            ushort amount = BinaryPrimitives.ReadUInt16LittleEndian(entry.Slice(8));
            uint combatant = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(12));
            string who = slot < 3 ? ReadBattlePartyName(slot) ?? $"Party member {slot + 1}" :
                ReadBattlePopupTarget(slot, combatant);
            messages.Add(recovery == 1 ? $"{who} recovers {amount} HP" : $"{who} takes {amount} damage");
        }
        if (messages.Count == 0 || !hasFocus() || !TryReadLoop(out loop) || loop != BattleLoop) return;
        speech.ResetDeduplication();
        speech.Speak(string.Join(". ", messages) + ".", interrupt: false);
    }

    private string ReadBattlePopupTarget(byte slot, uint drawnCombatant)
    {
        int target = slot - 2;
        string name = ReadCombatantName(slot, drawnCombatant, out byte visible);
        if (name == null) return $"Target {target}";
        int nonParty = visible & 0xf8;
        return (nonParty & (nonParty - 1)) == 0 ? name : $"{name}, target {target}";
    }

    private string ReadCombatantName(byte slot, uint drawnCombatant, out byte visible)
    {
        visible = 0;
        uint address = BattleCombatants + (uint)slot * 0xd0;
        // The target list uses the model descriptor's first section for its name.
        // Recheck both pointers and visibility before accepting a name.
        if (drawnCombatant == 0 || !memory.Dword(address, out uint current) || current != drawnCombatant ||
            !memory.Dword(drawnCombatant, out uint label) || label == 0 ||
            !windows.TryReadLabel(label, out string name, characterToken: true) || !name.Any(char.IsLetter) ||
            !memory.Dword(drawnCombatant, out uint liveLabel) || liveLabel != label ||
            !memory.Dword(address, out current) || current != drawnCombatant ||
            !memory.Byte(BattleSelectableCombatants, out visible) || (visible & (1 << slot)) == 0)
            return null;
        return name;
    }

    private string ReadSelectedUltimeciaBodyName(int slot, byte selectable, bool bothTargetsListed)
    {
        if (slot is not (5 or 6) || (selectable & 0x60) != 0x60 ||
            !memory.Word(BattleEncounter, out ushort encounter) || encounter != UltimeciaEncounter ||
            !memory.Read(BattleModels + 5 * BattleModelSize, ultimeciaBodyModels, ultimeciaBodyModels.Length) ||
            !memory.Word(BattleEncounter, out encounter) || encounter != UltimeciaEncounter ||
            !memory.Byte(BattleSelectableCombatants, out byte current) || current != selectable) return null;

        return UltimeciaBodyName(slot, ultimeciaBodyModels, bothTargetsListed);
    }

    internal static bool HasBothUltimeciaTargets(List<MenuText> text) =>
        text.Where(row => row.X == 28 && row.Y is >= 147 and <= 199 && (row.Y - 147) % 13 == 0 && row.Text == "Ultimecia")
            .Select(row => row.Y).Distinct().Take(2).Count() == 2;

    internal static string UltimeciaBodyName(int selectedSlot, byte[] models, bool bothTargetsListed)
    {
        if (models.Length < BattleModelSize + 5) return null;

        // The lower body's model stays hidden even when the native hand selects it.
        // The hand confirms the lower target. Two rendered rows distinguish the upper target.
        if ((models[0] & 3) != 3 || models[4] != 142 ||
            (models[BattleModelSize] & 3) != 3 || models[BattleModelSize + 4] != 143) return null;

        return selectedSlot switch
        {
            5 when bothTargetsListed => "Ultimecia upper body",
            6 => "Ultimecia lower body",
            _ => null
        };
    }

    private bool BattleLimitArrowVisible(MenuOwner owner)
    {
        // The command flag can survive the knockout while the window closes.
        uint slot = owner.State & 0xff;
        return ((owner.State >> 8) & 0xff) == 4 && slot <= 2 &&
            memory.Dword(BattleCombatants + slot * 0xd0 + 0x18, out uint hp) && hp is > 0 and <= 9999 &&
            memory.Byte(BattleCommandRow, out byte row) && row == 0 &&
            memory.Byte(LimitCommandSlide, out byte slide) && slide == 0 &&
            memory.Dword(BattleCommandEntries, out uint commands) && commands is >= 0x01cff000 and < 0x01cff800 &&
            memory.Byte(commands, out byte command) && command == 1 &&
            memory.Byte(commands + 3, out byte flags) && (flags & 6) == 4 &&
            memory.Dword(BattleCommandEntries, out uint liveCommands) && liveCommands == commands;
    }

    private MenuFocus? ReadBattleItemPage(MenuOwner owner, List<MenuCursor> cursors, MenuFocus? focus)
    {
        if (((owner.State >> 8) & 0xff) != 2 || cursors.Count != 1 ||
            cursors[0].X != 36 || cursors[0].Y is < 158 or > 197 || (cursors[0].Y - 158) % 13 != 0 ||
            !memory.Byte(BattleCommandRow, out byte commandRow) || commandRow >= 4 ||
            !memory.Dword(BattleCommandEntries, out uint commands) || commands is < 0x01cff000 or >= 0x01cff800 ||
            !memory.Byte(commands + commandRow * 4u, out byte command) || command != 4 ||
            !memory.Read(owner.Module + 0x28, battleItemPage, battleItemPage.Length) ||
            battleItemPage[0] >= 50 || battleItemPage[0] != battleItemPage[1] ||
            battleItemPage[3] != 0xff ||
            !memory.Word(owner.Module + 0x30, out ushort openness) || openness != 0x1000 ||
            !memory.Byte(owner.Module + 0x28, out byte page) || page != battleItemPage[0])
            return null;

        // Magic can share the four-row list geometry. Command 4 opened the item list.
        // The item list keeps its cursor when a page or an individual slot
        // contains no item. The page indices agree once scrolling finishes.
        MenuCursor cursor = cursors[0];
        MenuFocus item = focus is MenuFocus selected && selected.X == 38 && Math.Abs(selected.Y - cursor.Y) <= 1
            ? selected : new MenuFocus(owner, cursor.X, cursor.Y, "Empty slot");
        return item with { Context = $"Item page {page + 1}." };
    }

    internal static string ReadBattleEnemyName(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors, byte targets)
    {
        if (targets < 8 || (targets & (targets - 1)) != 0) return null;
        // The optional target window draws the enemy list on the left. Use its
        // rendered hand and row together so an obscured name cannot be announced.
        var names = text.Where(row => row.X == 28 && row.Y is >= 147 and <= 199 &&
            (row.Y - 147) % 13 == 0 && row.Text.Any(char.IsLetter)).ToList();
        var hands = cursors.Where(cursor => cursor.X == 28).ToList();
        return hands.Count == 1 ? FindFocus(owner, names, hands)?.Text : null;
    }

    private string ReadBattlePartyTarget(int index, out bool rolling, bool allowUnnamed = true)
    {
        rolling = false;
        // The open commands and the party target hand both refer to a slot shown on the HUD.
        string label = ReadBattlePartyName((uint)index);
        if (label == null) return allowUnnamed ? "party member " + (index + 1) : null;
        int hp = battleParty.MenuHealth(index, label, out rolling);
        return hp >= 0 ? label + ", " + hp + " HP" : label;
    }

    private string ReadBattlePartyName(uint slot) =>
        memory.Dword(BattlePartyHud + slot * 0x6c, out uint namePointer) &&
        namePointer != 0 && windows.TryReadLabel(namePointer, out string name, characterToken: true) ? name : null;

    private MenuFocus? ReadBattleResults()
    {
        if (!capture.TryRead(frame)) return null;
        MenuOwner owner = MenuFrameReader.GetOwner(frame);
        if (owner.Loop != BattleResultsLoop || owner.Update != BattleResultsLoop || owner.Module != VictoryContext)
            return null;

        var text = MenuFrameReader.ReadText(frame);
        string heading = ReadLine(text, 17, 24, 232);
        if (!heading.Any(char.IsLetter)) return null;
        var lines = new List<string> { heading };

        if (owner.State is >= 2 and <= 8)
        {
            for (int top = 39; top <= 139; top += 50)
            {
                string name = ReadLine(text, top + 2, 39, 193);
                if (name.Length == 0) continue;
                string level = ReadLine(text, top + 15, 80, 119);
                lines.Add(level.Length == 0 ? name : name + ", level " + level);
                for (int y = top; y <= top + 30; y += 15)
                {
                    string label = ReadLine(text, y, 195, 278);
                    string value = ReadLine(text, y + 2, 257, 369);
                    if (label.Length > 0 && value.Length > 0) lines.Add(label + " " + value);
                }
            }
        }
        else if (heading == "Item received")
        {
            // During the reward slide, the renderer draws both names and the outgoing quantity.
            if (owner.State == 0xf) return null;

            string item = ReadLine(text, 80, 82, 276);
            string quantity = ReadLine(text, 80, 277, 370);
            string confirmation = ReadLine(text, 120, 85, 370);
            string description = ReadLine(text, 163, 26, 370);
            if (confirmation.StartsWith("Received ", StringComparison.Ordinal))
            {
                lines.Clear();
                lines.Add(confirmation);
                if (item.Length > 0 && confirmation[9..] != item) lines.Add("Showing " + item);
            }
            else if (item.Length > 0) lines.Add(item);
            else if (confirmation.Length > 0) lines.Add(confirmation);

            // The confirmation can remain over the list as its next reward appears.
            if (item.Length > 0 && quantity.Length > 0) lines[^1] += ", " + quantity;
            if (item.Length > 0 && description.Length > 0) lines.Add(description);
        }
        else
        {
            lines.AddRange(text.Where(row => row.Y is > 32 and < 188)
                .GroupBy(row => row.Y).OrderBy(row => row.Key)
                .Select(row => string.Join(" ", row.OrderBy(part => part.X).Select(part => part.Text))));
        }

        string result = string.Join(". ", lines);
        return result.Length > 0 && memory.Word(VictoryContext + 0x22, out ushort screen) && screen == owner.State &&
            TryReadLoop(out uint loop) && loop == owner.Loop
            ? new MenuFocus(owner, 0, 0, result)
            : null;
    }

    private MenuFocus? ReadMapFocus()
    {
        MenuFocus? name = windows.ReadVisible(WorldMapLoop, 3);
        if (name is not MenuFocus location || !memory.Byte(WorldMapDisplay, out byte display) || display != 3 ||
            !TryReadLoop(out uint loop) || loop != WorldMapLoop) return null;
        return location with { Owner = location.Owner with { Update = WorldMapLoop } };
    }

    private bool MatchesBattleFocus(MenuOwner owner) =>
        memory.Dword(BattleUi, out uint battle) && battle != 0 && battle == owner.Module &&
        memory.Byte(battle + 0x2d, out byte pane) && memory.Word(EngineMode, out ushort mode) &&
        memory.Byte(ActiveBattleCharacter, out byte who) &&
        ((uint)mode << 16 | (uint)pane << 8 | who) == owner.State && TryReadLoop(out uint loop) && loop == owner.Loop;

    private MenuFocus? ReadTutorialCaption(uint loop)
    {
        if (loop != HostedMenuLoop || !memory.Dword(MenuHead, out uint head)) return null;

        // A scripted tutorial can draw its caption over a demonstration menu.
        // The visible caption has no focused-window entry of its own.
        uint child = 0;
        uint owner = head;
        for (int depth = 0; depth < 6 && owner >= 0x00400000; depth++)
        {
            if (!memory.Byte(owner + 0x12, out byte inUse) || inUse != 1 ||
                !memory.Dword(owner + 4, out uint next) || next != (child == 0 ? MenuHead : child) ||
                !memory.Dword(owner + 8, out uint update) || !memory.Word(owner + 0x10, out ushort state))
                return null;

            if (update == TutorialUpdate && state is 0x10 or 0x11 or 0x12 &&
                windows.ReadVisible(loop, 0, pageIcons: true) is MenuFocus caption &&
                memory.Dword(MenuHead, out uint liveHead) && liveHead == head &&
                memory.Word(owner + 0x10, out ushort liveState) && liveState == state &&
                TryReadLoop(out uint liveLoop) && liveLoop == loop)
                return caption with { Owner = caption.Owner with { Update = TutorialUpdate } };

            child = owner;
            if (!memory.Dword(owner, out owner)) return null;
        }
        return null;
    }

    // The main party panel draws the rank between the clock and gil.
    // The A at rank 31 is an icon, so only accept it with the same native
    // display checks as the renderer and a complete, matching panel.
    internal static string PanelRank(MenuOwner owner, List<MenuText> rows, byte enabled, byte team, short points)
    {
        if (owner.Update != PartyMenuUpdate || owner.State is 1 or 2 or 0x13 ||
            enabled == 0 || (team & 1) != 0 ||
            !rows.Any(r => r.X == 329 && r.Y == 183 && r.Text == ":") ||
            !rows.Any(r => r.X == 281 && r.Y == 205 && r.Text.Length > 0 && r.Text.All(char.IsAsciiDigit)))
            return null;
        int rank = Math.Clamp((int)points, 100, 3100) / 100;
        string number = null;
        foreach (var row in rows)
        {
            if (row.X != 329 || row.Y != 194) continue;
            if (number != null || row.Palette != 0x39d2) return null;
            number = row.Text;
        }
        if (rank == 31) return number == null ? "A" : null;
        return rank.ToString(System.Globalization.CultureInfo.InvariantCulture) == number ? number : null;
    }

    internal static bool AnnounceRank(MenuFocus focus, MenuFocus? prior) =>
        focus.SeeDRank != null && (prior?.SeeDRank != focus.SeeDRank ||
            focus is { X: 277, Y: 48 } && prior is not { X: 277, Y: 48 });

    private MenuFocus? ReadFocus(uint loop)
    {
        if (!capture.TryRead(frame)) return null;
        MenuOwner owner = MenuFrameReader.GetOwner(frame);
        if (owner.Loop != loop || IsListTransition(owner) || !MatchesLiveOwner(owner)) return null;

        // The cursor and rank precede the help line during the opening
        // fade. Wait for live input so that help cannot interrupt the rank.
        if (owner is { Update: PartyMenuUpdate, State: 1 or 2 }) return null;
        if (owner is { Update: ItemMenuUpdate, State: 0x35 or 0x38 or 0x3e })
        {
            // Solomon Ring dialogue uses a separate text window over the Items menu.
            // The window has no focused slot during the recruitment prompts.
            return windows.ReadVisible(loop, 0) is MenuFocus dialogue && MatchesLiveOwner(owner)
                ? dialogue with { Owner = owner }
                : null;
        }

        var text = MenuFrameReader.ReadText(frame);
        var cursors = MenuFrameReader.ReadCursors(frame);
        MenuFocus? query = ReadQuery(owner, text, cursors);
        if (owner is { Update: ItemMenuUpdate, State: ItemForgetAbilityConfirmation })
            return MatchesLiveOwner(owner) ? query : null;

        MenuFocus? focus = query ?? (owner.Update switch
        {
            SaveLoadUpdate => ReadSaveLoadFocus(owner, text, cursors),
            ItemShopUpdate => ReadItemShopFocus(owner, text, cursors),
            JunkShopUpdate => ReadJunkShopFocus(owner, text, cursors),
            ConfigUpdate => ReadConfigFocus(owner, text, cursors),
            JunctionUpdate => partyDetails.ReadJunction(owner, text, cursors, frame[MenuCapture.ElementalAbsorbMaskOffset]),
            PartyMenuDetails.GuardianForceUpdate when owner.State == 0x14 => partyDetails.Read(owner, text, cursors),
            PartyMenuDetails.PartyJunctionUpdate => partyDetails.ReadPartyJunction(owner, text,
                MenuFrameReader.ReadCursors(frame, includePinned: true)),
            StatusMenuUpdate when owner.State == 3 => partyDetails.Read(owner, text, cursors, frame[MenuCapture.ElementalAbsorbMaskOffset]),
            CardAlbumUpdate => ReadCardAlbumFocus(owner, text, cursors),
            ItemMenuUpdate when owner.State == ItemTabSelection => ReadItemTabFocus(owner, text, cursors),
            ItemMenuUpdate when owner.State is BattleItemOrderSource or BattleItemOrderDestination =>
                ReadBattleItemOrderFocus(owner, text, cursors),
            ItemMenuUpdate when owner.State == ItemAbilityCapacity => ReadItemAbilityCapacity(owner, text),
            ItemMenuUpdate when owner.State == 0x55 => partyDetails.ReadBook(owner, text, cursors, true),
            ItemMenuUpdate when owner.State is 0xe or 0x10 => partyDetails.ReadItemTarget(owner, text, cursors),
            ItemMenuUpdate when owner.State == 5 => ReadItemPage(owner, text, cursors),
            _ => partyDetails.Read(owner, text, cursors) ?? FindFocus(owner, text, cursors)
        });
        if (owner.Update == NameInputUpdate) focus = ReadNameFocus(owner, focus, text, cursors);
        if (focus is MenuFocus selected && (owner.Update == PartyMenuUpdate ||
            owner.Update == ItemMenuUpdate &&
                owner.State is not (ItemAbilityCapacity or ItemTabSelection or BattleItemOrderSource or BattleItemOrderDestination)))
        {
            bool disabled = UsesDisabledRowPalette(owner) &&
                text.Any(row => row.X == selected.X && row.Y == selected.Y && row.Palette == 0x3852);
            string detail = owner.Update == ItemMenuUpdate
                ? ReadLine(text, 38, 40, 365)
                : ReadLine(text, 15, 34, 253);
            if (selected.Context != null && !(owner.Update == ItemMenuUpdate && owner.State == 5)) detail = "";
            string label = selected.Text + (disabled ? ", unavailable" : "");
            if (detail.Length > 0) label += ". " + detail;
            string rank = null;
            if (owner.Update == PartyMenuUpdate && memory.Byte(0x01d2ba96, out byte enabled) &&
                memory.Byte(0x01cfe97a, out byte team) && memory.Word(0x01cfe9c8, out ushort points))
                rank = PanelRank(owner, text, enabled, team, unchecked((short)points));
            focus = selected with { Text = label, SeeDRank = rank };
        }
        if (owner.Update is not (SaveLoadUpdate or NameInputUpdate or ConfigUpdate or PartyMenuDetails.PartyJunctionUpdate) &&
            focus == null && cursors.Count == 0 &&
            text.Count == 1 && text[0].Text.Any(char.IsLetter))
            focus = new MenuFocus(owner, text[0].X, text[0].Y, text[0].Text);
        return MatchesLiveOwner(owner) ? focus : null;
    }

    // The cursor is drawn while both pages contain clipped text. Wait for the native selection state.
    internal static bool IsListTransition(MenuOwner owner) => owner is
        { Update: ItemMenuUpdate, State: >= 6 and <= 9 or >= 0x1f and <= 0x22 or >= 0x25 and <= 0x28 } or
        { Update: PartyMenuDetails.GuardianForceUpdate, State: 0x12 or 0x13 or 0x15 or 0x16 or >= 0x19 and <= 0x1c } or
        { Update: PartyMenuDetails.RefineUpdate, State: >= 0xe and <= 0x11 or >= 0x21 and <= 0x24 } or
        { Update: JunctionUpdate, State: >= 0x15 and <= 0x17 or 0x19 or 0x1a or 0x1b or >= 0x1d and <= 0x21 or
            0x27 or 0x28 or 0x2a or >= 0x2d and <= 0x30 };

    // The item target mask controls eligibility. The dim name also marks KO, a valid Phoenix Down target.
    internal static bool UsesDisabledRowPalette(MenuOwner owner) =>
        owner is not { Update: ItemMenuUpdate, State: 0xe or 0x10 };

    internal static MenuFocus? ReadItemAbilityCapacity(MenuOwner owner, List<MenuText> text)
    {
        if (owner.Update != ItemMenuUpdate || owner.State != ItemAbilityCapacity) return null;

        // This dialog hides the item target cursor while the underlying list remains drawn.
        MenuText message = text.Find(row => row.Y == 108 &&
            row.Text.EndsWith("can't learn anymore abilities", StringComparison.Ordinal));
        return message.Text == null ? null : new MenuFocus(owner, message.X, message.Y, message.Text);
    }

    private MenuFocus? ReadItemTabFocus(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        // The tab labels are drawn as icons. The help row names the selected command.
        ReadOnlySpan<int> tabColumns = [50, 81, 143, 175];
        if (cursors.Count != 1 || !memory.Byte(owner.Module + 0x61, out byte tab) ||
            tab >= tabColumns.Length || cursors[0] != new MenuCursor(tabColumns[tab], 13))
            return null;

        string label = ReadLine(text, 38, 40, 365);
        return label.Length > 0 ? new MenuFocus(owner, cursors[0].X, cursors[0].Y, label) : null;
    }

    private MenuFocus? ReadBattleItemOrderFocus(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        const int rowsPerPage = 4;
        const int pageCount = 8;
        bool destination = owner.State == BattleItemOrderDestination;
        if (cursors.Count != 1 ||
            !memory.Byte(owner.Module + (destination ? 0x68u : 0x67u), out byte slot) ||
            slot >= rowsPerPage * pageCount ||
            !memory.Word(owner.Module + (destination ? 0x50u : 0x4cu), out ushort slide) || slide != 0 ||
            !memory.Word(BattleItemOrderEntries + (uint)slot * 2, out ushort item))
            return null;

        int left = destination ? 193 : 65;
        int row = slot % rowsPerPage;
        int y = (destination ? 141 : 68) + row * 13;
        if (cursors[0] != new MenuCursor(left, y)) return null;

        string name = ReadLine(text, y, left, left + 96);
        int quantity = item >> 8;
        string label;
        if (quantity == 0)
        {
            if (name.Length != 0) return null;
            label = "Empty slot";
        }
        else
        {
            string count = ReadLine(text, y, left + 97, left + 128);
            if (name.Length == 0 || !int.TryParse(count, out int renderedQuantity) || renderedQuantity != quantity)
                return null;
            string detail = ReadLine(text, 38, 40, 365);
            label = name + ", " + count;
            if (detail.Length > 0) label += ". " + detail;
        }

        string context = $"Battle item page {slot / rowsPerPage + 1} of {pageCount}.";
        if (destination) context = "Swap with. " + context;
        return new MenuFocus(owner, left, y, $"Slot {row + 1}. {label}", context);
    }

    private MenuFocus? ReadItemPage(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        const int rowsPerPage = 11;
        if (!memory.Byte(owner.Module + 0x4a, out byte page) || page >= 18 ||
            !memory.Word(owner.Module + 0x48, out ushort slide) || slide != 0 ||
            !memory.Word(owner.Module + 0x54, out ushort slot) || slot / rowsPerPage != page ||
            !memory.Dword(owner.Module + 0x20, out uint items) || items == 0 ||
            !memory.Word(items + (uint)slot * 2, out ushort item)) return null;

        int y = (slot % rowsPerPage + 5) * 13;
        if (cursors.Count != 1 || cursors[0] != new MenuCursor(39, y) ||
            !memory.Word(owner.Module + 0x54, out ushort currentSlot) || currentSlot != slot) return null;

        string name = ReadLine(text, y, 52, 163);
        string quantity = ReadLine(text, y, 161, 188);
        string context = $"Item page {page + 1}.";
        if (name.Length > 0 && (item >> 8) != 0 && quantity == (item >> 8).ToString())
            return new MenuFocus(owner, 52, y, name + ", " + quantity, context);
        return name.Length == 0 && ((item & 0xff) == 0 || (item >> 8) == 0)
            ? new MenuFocus(owner, 52, y, "Empty item slot", context)
            : null;
    }

    private MenuFocus? ReadNameFocus(MenuOwner owner, MenuFocus? focus, List<MenuText> text, List<MenuCursor> cursors)
    {
        if (owner.State is not (3 or 5) || cursors.Count != 1) return null;
        MenuCursor cursor = cursors[0];
        if (owner.State == 3 && (focus == null || focus.Value.X != cursor.X || focus.Value.Y != cursor.Y))
        {
            if (!MenuFrameReader.HasSpaceAt(frame, cursor)) return null;
            focus = new MenuFocus(owner, cursor.X, cursor.Y, "Space");
        }
        if (focus is not MenuFocus nameFocus) return null;

        // Each letter of the editable name occupies a separate font sprite.
        var name = new StringBuilder();
        int nextX = 124;
        foreach (MenuText cell in text.Where(line => line.Y == 65 && line.X >= 124).OrderBy(line => line.X))
        {
            if (cell.X > nextX) name.Append(' ', (cell.X - nextX) / 14);
            name.Append(cell.Text);
            nextX = cell.X + 14;
        }

        string option = nameFocus.Text;
        if (owner.State == 3 && option.Length == 1)
        {
            option = option[0] switch
            {
                char letter when char.IsUpper(letter) => "Capital " + letter,
                '.' => "Period", ',' => "Comma", ':' => "Colon", '?' => "Question mark", '!' => "Exclamation mark",
                '_' => "Underscore", '-' => "Hyphen", '(' => "Open parenthesis", ')' => "Close parenthesis",
                '\'' => "Apostrophe", '"' => "Quotation mark", _ => option
            };
        }
        return nameFocus with { Text = option, Context = name.Length == 0 ? "Name is empty." : "Current name " + name + "." };
    }

    private MenuFocus? ReadSaveLoadFocus(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        if (!memory.Byte(owner.Module + 0x48, out byte page)) return null;
        if (owner.Loop == TitleLoop && page == 0)
        {
            if (owner.State != 6 || !memory.Byte(owner.Module + 0x50, out byte choice) || choice > 2 ||
                !memory.Byte(owner.Module + 0x4b, out byte canContinue)) return null;
            var title = MenuFrameReader.FindFocus(owner, text, cursors);
            if (title == null || title.Value.Y != 163 + 18 * choice) return null;
            return choice == 1 && canContinue == 0 ? title.Value with { Text = title.Value.Text + ", unavailable" } : title;
        }

        if (page == 1 && memory.Byte(owner.Module + 0x58, out byte slot) && slot <= 1)
        {
            // The hand is anchored beside the game logo. The slot label is
            // one line above that logo within the same save device box.
            int y = 82 + 52 * slot;
            if (!cursors.Any(cursor => cursor.Y == y + 18)) return null;
            foreach (MenuText line in text)
                if (line.Y == y) return new MenuFocus(owner, line.X, line.Y, line.Text);
            return null;
        }

        if (page == 5 && owner.State == 0x21) return ReadSaveBlock(owner, text, cursors);
        if (owner.State is 0x19 or 0x35 && cursors.Count == 0)
        {
            foreach (MenuText line in text)
                if (line.Y is 38 or 115) return new MenuFocus(owner, line.X, line.Y, line.Text);
        }
        return MenuFrameReader.FindFocus(owner, text, cursors);
    }

    private MenuFocus? ReadSaveBlock(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        if (!memory.Byte(owner.Module + 0x4a, out byte block) || block >= 30 ||
            !memory.Word(owner.Module + 0x42, out ushort scroll) || scroll != 0 ||
            !memory.Byte(SaveBlockStatus + block, out byte status) || status == 4) return null;

        int top = 56 + 53 * (block % 3);
        if (!cursors.Any(cursor => Math.Abs(cursor.X - 34) <= 3 && Math.Abs(cursor.Y - top - 4) <= 2)) return null;
        string label = "Block " + (block + 1);
        if (block == 0 && string.Concat(text.Where(row => row.X is 33 or 34 && row.Y >= top + 11 && row.Y <= top + 41)
                .OrderBy(row => row.Y).Select(row => row.Text)) == "AUTO")
            label = "Autosave";
        if (status != 1)
        {
            string message = ReadLine(text, top + 21, 47, 378);
            if (message.Length == 0 && label == "Autosave" && status == 0)
                message = "no saved data";
            return message.Length > 0 ? new MenuFocus(owner, block, top, label + ". " + message) : null;
        }

        string name = ReadLine(text, top + 4, 155, 241);
        string level = ReadLine(text, top + 17, 155, 229);
        string location = ReadLine(text, top + 37, 155, 378);
        string gil = ReadLine(text, top + 20, 280, 349).Replace(" ", "");
        string time = ReadLine(text, top + 8, 306, 366).Replace(" ", "");
        string details = string.Join(". ", new[]
        {
            name, level, location,
            gil.Length > 0 && gil.All(char.IsAsciiDigit) ? gil + " gil" : "",
            time.Contains(':') && time.All(value => char.IsAsciiDigit(value) || value == ':') ? "Time " + time : ""
        }.Where(value => value.Length != 0));
        return details.Length > 0 ? new MenuFocus(owner, block, top, label + ". " + details) : null;
    }

    private MenuFocus? ReadQuery(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        if (!memory.Word(QueryWindowPosition, out ushort left) || !memory.Word(QueryWindowPosition + 2, out ushort top) ||
            !memory.Word(QueryOptionPosition, out ushort x) || !memory.Word(QueryOptionPosition + 2, out ushort first) ||
            left >= 384 || x >= 384 || top >= first || first + 13 >= 240) return null;

        // A stale query can leave its coordinates in memory after closing.
        // Both choices and the prompt must also be part of the current draw.
        if (!text.Any(row => row.X == x && row.Y == first) ||
            !text.Any(row => row.X == x && row.Y == first + 13)) return null;
        var queryCursors = cursors.Where(cursor => Math.Abs(cursor.X - x) <= 3 &&
            (Math.Abs(cursor.Y - first) <= 3 || Math.Abs(cursor.Y - first - 13) <= 3)).ToList();
        var choice = MenuFrameReader.FindFocus(owner, text, queryCursors);
        string title = ReadLine(text, top + 7, left + 10, 384);
        if (owner is { Update: ItemMenuUpdate, State: ItemForgetAbilityConfirmation })
        {
            // The confirmation draws its heading, ability name and question on separate lines.
            MenuText heading = text.Find(row => row.Y == top + 7 && row.X >= left + 10 &&
                row.X < x && row.Text == "Ability");
            if (heading.Text == null || !text.Any(row => row.X == heading.X &&
                row.Y == top + 33 && row.Text == "Unlearn?")) return null;

            MenuText ability = text.Find(row => row.X == heading.X && row.Y == top + 20 &&
                row.Text.Any(char.IsLetter));
            if (ability.Text == null) return null;
            title = $"Unlearn {ability.Text}?";
        }
        if (owner is { Update: 0x004cba50, State: 0x10 } && title == "Changes current HP" &&
            ReadLine(text, top + 20, left + 10, 384) == "OK?")
            title += ". OK?";
        if (owner is { Update: JunkShopUpdate, State: 0xb } && title.Length > 0)
        {
            string weaponPrompt = ReadLine(text, top + 20, left + 10, 384);
            if (weaponPrompt.StartsWith("to ", StringComparison.Ordinal) && weaponPrompt.EndsWith('?'))
                title += " " + weaponPrompt;
        }
        if (owner.Update == PartyMenuDetails.PartyJunctionUpdate && owner.State == 0xd && title.Length > 0)
        {
            string continuation = string.Join(" ", text.Where(row => row.Y > top + 7 && row.Y < first && row.X >= left + 10)
                .Select(row => row.Y).Distinct().Order().Select(y => ReadLine(text, y, left + 10, 384)));
            if (continuation.Length > 0) title += ". " + continuation;
        }
        return choice is MenuFocus option && title.Length > 0 ? option with { Context = title } : null;
    }

    private MenuFocus? ReadItemShopFocus(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        string balance = text.Any(row => row.X == 232 && row.Y == 199)
            ? ReadLine(text, 199, 275, 360) : "";
        string funds = balance.Length == 0 ? null : balance + " gil available.";
        if (owner.State == 0x0c)
        {
            // In the quantity panel the controls change the number while the
            // two list cursors stay on the selected tab and the same item.
            string amount = ReadLine(text, 104, 175, 243);
            string total = ReadLine(text, 130, 185, 243);
            if (amount.Length > 0 && total.Length > 0 && amount.All(char.IsAsciiDigit) && total.All(char.IsAsciiDigit))
                return new MenuFocus(owner, 240, 104, "Quantity " + amount + ". Total " + total + " gil.", funds);
            return null;
        }

        if (owner.State == 0x06)
        {
            const int rowsPerPage = 8;
            if (!memory.Byte(owner.Module + 0x46, out byte mode) || mode > 1 ||
                !memory.Word(owner.Module + 0x3a, out ushort slide) || slide != 0 ||
                !memory.Word(owner.Module + 0x3c + (uint)mode * 2, out ushort slot) ||
                !memory.Byte(owner.Module + 0x40, out byte page) || page != slot / rowsPerPage ||
                !memory.Byte(owner.Module + 0x47, out byte pageCount) || page >= pageCount) return null;

            int y = 82 + slot % rowsPerPage * 13;
            var listCursors = cursors.Where(cursor => cursor.Y >= 78).ToList();
            if (listCursors.Count != 1 || listCursors[0] != new MenuCursor(35, y)) return null;
            string context = pageCount > 1 ? $"Item page {page + 1}." : null;
            if (funds != null) context = context == null ? funds : context + " " + funds;
            var item = FindFocus(owner, text, listCursors);
            if (item is not MenuFocus selected)
                return text.Any(row => row.X == 49 && row.Y == y) ? null :
                    new MenuFocus(owner, 49, y, "Empty item slot", context);
            if (selected.X != 49 || selected.Y != y) return null;

            MenuText name = text.First(line => line.X == selected.X && line.Y == selected.Y);
            int priceRight = name.X + (mode == 0 ? 215 : 175);
            string price = ReadPrice(text, name.Y, priceRight);
            string owned = mode == 0 ? ReadPrice(text, 94, 346) : ReadPrice(text, name.Y, name.X + 215);
            string help = ReadLine(text, 56, 40, 366);
            string narration = name.Text;
            if (price != null) narration += ", " + price + " gil";
            if (owned != null) narration += ", " + owned + " owned";
            if (name.Palette == 0x3852) narration += ", unavailable";
            if (help.Length > 0) narration += ". " + help;
            return selected with { Text = narration, Context = context };
        }

        if (owner.State != 3) return null;
        var action = MenuFrameReader.FindFocus(owner, text, cursors);
        string shop = ReadLine(text, 13, 28, 360);
        return action is MenuFocus selectedAction && shop.Length > 0 ? selectedAction with { Context = shop + "." } : action;
    }

    private static string ReadPrice(IEnumerable<MenuText> text, int y, int right)
    {
        return text.Where(line => line.Y == y && Math.Abs(line.EndX - right) <= 6 &&
                line.Text.Any(char.IsAsciiDigit) && line.Text.All(value => char.IsAsciiDigit(value) || value == ','))
            .OrderBy(line => Math.Abs(line.EndX - right)).Select(line => line.Text).FirstOrDefault();
    }

    private static MenuFocus? ReadJunkShopFocus(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        if (owner.State is not (3 or 7)) return null;
        var focus = MenuFrameReader.FindFocus(owner, text, cursors);
        if (focus is not MenuFocus selected) return null;

        string balance = ReadLine(text, 199, 300, 359);
        string currentWeapon = ReadLine(text, 185, 35, 153);
        if (owner.State == 3)
        {
            string question = ReadLine(text, 34, 34, 373);
            string message = currentWeapon.Length > 0 ? $"{selected.Text}. Equipped {currentWeapon}." : selected.Text;
            return selected with { Text = message, Context = question.Length > 0 ? question : null };
        }

        MenuText weapon = text.FirstOrDefault(row => row.X == selected.X && row.Y == selected.Y);
        if (weapon.Text == null || weapon.X < 160) return null;
        var details = new List<string> { weapon.Text + (weapon.Palette == 0x3852 ? ", unavailable" : "") };
        string price = ReadLine(text, selected.Y, 303, 363);
        if (price.Length > 0) details.Add(price + " gil");
        for (int y = 80; y <= 149; y += 23)
        {
            string amounts = ReadLine(text, y + 13, 85, 151);
            var columns = amounts.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length != 2 || columns.Any(column => !column.All(char.IsAsciiDigit))) continue;
            // The material names are emitted before the roster beneath this
            // panel, which can have a hidden label at the same anchor.
            string name = text.FirstOrDefault(row => row.X == 36 && row.Y == y).Text;
            if (name != null) details.Add($"{name}, {columns[0]} needed, {columns[1]} owned");
        }

        string strength = ReadLine(text, 185, 232, 272);
        string hit = ReadLine(text, 199, 231, 273);
        if (strength.Length > 0) details.Add("Strength " + strength);
        if (hit.Length > 0) details.Add("Hit " + hit + " percent");
        return selected with { Text = string.Join(". ", details), Context = balance.Length > 0 ? balance + " gil available." : null };
    }

    private MenuFocus? ReadConfigFocus(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        if (owner.State != 3) return null;
        var focus = MenuFrameReader.FindFocus(owner, text, cursors);
        if (focus is not MenuFocus selected ||
            !memory.Byte(owner.Module + 0x28, out byte row) || row > 10 || selected.Y != 36 + row * 16)
            return focus;

        uint setting = 0x00b88970u + (uint)row * 16;
        if (!memory.Word(setting + 6, out ushort kind) || !memory.Word(setting + 8, out ushort offset)) return focus;

        string detail = null;
        if (kind <= 2)
        {
            var values = text.Where(line => line.Y == selected.Y && line.X is 205 or 283 && line.Palette == 0x39d2).ToArray();
            if (values.Length == 1) detail = values[0].Text;
            else if (kind == 2 && memory.Byte(owner.Module + 0x2d, out byte vibration) && vibration == 0)
                detail = "unavailable";
        }
        else if (kind is 3 or 4 or 5 or 0x21 && offset <= 6 && memory.Byte(0x01cfe738u + offset, out byte value))
        {
            if (kind == 4 && memory.Byte(owner.Module + 0x2e, out byte controller) && controller == 0)
                detail = "unavailable";
            else if (kind == 0x21 && value <= 100) detail = value + " percent";
            else if (value <= 4) detail = (4 - value) * 25 + " percent";
        }

        return detail == null ? selected : selected with { Text = selected.Text + ", " + detail };
    }

    private MenuFocus? ReadCardAlbumFocus(MenuOwner owner, List<MenuText> text, List<MenuCursor> cursors)
    {
        var focus = MenuFrameReader.FindFocus(owner, text, cursors);
        if (owner.State is not (4 or 5) || !memory.Word(owner.Module + 0x2e, out ushort id) || id >= 110 ||
            cursors.Count != 1 || cursors[0].X != 37 || cursors[0].Y != 38 + id % 11 * 13) return focus;

        int level = id / 11 + 1;
        string displayedName = text.FirstOrDefault(row => row.X == 51 && row.Y == cursors[0].Y).Text;
        if (focus is MenuFocus selected && selected.X == 51 && displayedName != null &&
            cards.TryDescribe(id, out string card) && card.StartsWith(displayedName + ". Top ", StringComparison.Ordinal))
        {
            string count = ReadLine(text, cursors[0].Y, 157, 187);
            string copyCount = count.Length > 0 ? $". {count} owned" : "";
            return selected with { Text = card + copyCount, Context = $"Level {level} cards." };
        }
        return focus ?? new MenuFocus(owner, 37, cursors[0].Y, $"Slot {id % 11 + 1}, blank", $"Level {level} cards.");
    }

    private bool MatchesLiveOwner(MenuOwner owner) =>
        memory.Dword(MenuHead, out uint head) && head == owner.Module &&
        memory.Byte(head + 0x12, out byte inUse) && inUse == 1 &&
        memory.Dword(head + 8, out uint update) && update == owner.Update &&
        memory.Word(head + 0x10, out ushort state) && state == owner.State &&
        memory.Dword(GameContext, out uint context) && memory.Dword(context + ActiveLoop, out uint loop) &&
        loop == owner.Loop;

    private static string Heading(MenuOwner owner) => owner.Update switch
    {
        PartyMenuUpdate => "Main menu",
        SaveLoadUpdate when owner.Loop == TitleLoop && owner.State == 6 => "Title menu",
        SaveLoadUpdate when owner.Loop == TitleLoop => "Load game",
        SaveLoadUpdate => "Save menu",
        NameInputUpdate => "Name input",
        ItemShopUpdate => "Item shop",
        JunkShopUpdate => "Junk shop",
        TripleTriadSpeech.UpdateRoutine => "Triple Triad",
        BattleUi => "Battle",
        BattleResultsLoop => "Battle results",
        WorldMapLoop => "World map",
        StudyPanelSelection when owner.Module == StudyPanelHome => "Study panel",
        StudyPanelSelection when owner.Module == StudyPanelFestival => "School Festival Committee",
        GardenDirectorySelection => "Garden directory",
        EstharDirectorySelection or EstharLaterDirectorySelection => "Esthar shopping mall",
        TutorialUpdate => "Tutorial",
        0x004c9060 => "Tutorial page",
        0x004d5f10 => "Information",
        0x004d4d30 => "SeeD test",
        0x004cba50 => "Switch party",
        PartyMenuDetails.PartyJunctionUpdate => "Party Junction",
        0x004ce080 => "Status",
        0x004d2a00 => "Guardian Forces",
        JunctionUpdate => "Junction",
        0x004e77a0 => "Abilities",
        PartyMenuDetails.RefineUpdate => "Refine",
        ConfigUpdate => "Config",
        CardAlbumUpdate => "Cards",
        PartyMenuDetails.MagicUpdate => "Magic",
        ItemMenuUpdate => "Items",
        _ => null
    };

    internal void Clear()
    {
        accessibility?.Leave();
        if (hallwayStep != null) ClearHallway();
        if (readingBattleScan) ClearBattleScan();
        ResetBattleNotice();
        ResetBattleEffects();
        if (readingRagnarokCaptions) ClearRagnarokCaptions();
        spokenSonarSignal = 0;
        norgOrbs.Reset();
        rubyDuelFastPolling = flyingDuelFastPolling = tradeFastPolling = false;
        rubyDragonPose = 0;
        flyingSoldierPose = null;
        ResetCoreLight();
        ClearMenuFocus();
    }

    private void ClearMenuFocus()
    {
        battleAction.Clear();
        candidate = null;
        spoken = null;
        spokenMenu = null;
        stableSince = 0;
        lastMenu = 0;
        retryAfter = 0;
    }
}
