using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Ff8.Accessibility.Menus;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Navigation;

internal sealed class GameNavigation
{
    // The original character's default 48-unit collision radius is about
    // 38 cm in this scale. The four-metre ambient range is 512 field units.
    private const double UnitsPerMetre = 128;
    internal const double NearRadius = 4 * UnitsPerMetre;
    private const int BeaconVoice = -1;
    private const int EntranceVoice = -2;
    private readonly ZoneCues zones = new();
    private readonly ZoneAnnouncements announcements = new();
    private readonly DolletChase chase = new();
    private readonly NavigationKeys keyboard = new(KeyIsDown);
    private readonly HashSet<NavigationAction> loggedKeys = new();
    private static readonly string[] Groups = { "All targets", "Exits", "People", "Objects", "Story", "Regions" };
    private const int StoryGroup = 4;
    internal const int RegionGroup = 5;
    private FieldTarget region;
    private uint regionMode;

    // Preserve Home / LT + Left from All for Story, in fields and on the map.
    internal static int NextGroup(int current, bool previous, bool world)
    {
        if (world)
        {
            if (current == 3 && !previous || current == StoryGroup && previous) return RegionGroup;
            if (current == RegionGroup) return previous ? 3 : StoryGroup;
        }
        return (current + StoryGroup + 1 + (previous ? -1 : 1)) % (StoryGroup + 1);
    }

    private readonly LauncherSpeech speech;
    private readonly FieldCueAudio audio;
    private readonly Action<string> log;
    private readonly NavigationPad pad;
    private AutoWalk walking;
    private ActorFollow follow;
    private long steerDue;
    private readonly Dictionary<int, long> due = new();
    private readonly HashSet<CueKind> logged = new();
    private int field = -1, loggedField = -1, selected = -1, group;
    private int selectedStory = -1, selectedScript = -1;
    private bool hasControl, guiding, routeBlocked, loggedPadOpen, loggedPadCommand;
    private bool announcedBell, announcedGalleryClock;
    private long beaconDue, galleryClockRetry;
    private bool announcedDrive;
    private FieldPoint? driveStart;
    private string lastTurn;
    private long turnDue;
    private int announcedChicobos;
    private int candidateChicobos;
    private long chicobosSince;

    private GameNavigation(LauncherSpeech speech, FieldCueAudio audio, Action<string> log, NavigationPad pad)
    {
        this.speech = speech;
        this.audio = audio;
        this.log = log;
        this.pad = pad;
    }

    internal static void Run(string directory, Action<string> log, Func<bool> isEnabled, CancellationToken stop)
    {
        try
        {
            using var game = Process.GetCurrentProcess();
            string root = Path.GetDirectoryName(Environment.ProcessPath);
            GuestMemory memory = null;
            var clock = Stopwatch.StartNew();
            while (!stop.IsCancellationRequested && clock.ElapsedMilliseconds < 45000)
            {
                memory = GuestMemory.TryAttach(game, root);
                if (memory != null) break;
                stop.WaitHandle.WaitOne(120);
            }

            if (memory == null)
            {
                if (!stop.IsCancellationRequested) log("Field navigation did not find the FFVIII engine.");
                return;
            }

            var options = new AccessibilityAudio(Path.Combine(directory, "preferences"), log);
            using (memory)
            using (var speaker = PrismNativeSpeaker.TryCreate(Path.Combine(directory, "prism.dll"), log))
            using (var capture = MenuCapture.TryStart(directory, memory.EngineBase, log))
            using (var audio = TryOpenCueAudio(directory, options, log))
            using (var panel = capture == null ? null : AccessibilityPanel.Attach(directory, memory.EngineBase, log))
            using (var pad = capture == null || speaker == null ? null : NavigationPad.Attach(directory, memory.EngineBase, log))
            {
                log("Field navigation attached to FFVIII process " + game.Id + ".");
                string language = SpeechCatalog.ReadGameLanguage();
                MenuFrameReader.PolishFont = PolishPatch.Active(root, language);
                if (MenuFrameReader.PolishFont)
                {
                    language = "pl";
                    log("Detected the Balamb.pl Polish font and English-slot translation.");
                }
                var catalog = new SpeechCatalog(speaker, log, language, options.Values.SpeechLanguage);
                options.AttachSpeech(catalog);
                var priority = new SpeechPriority(catalog);
                var speech = new LauncherSpeech(priority, log);
                var bank = DescriptionBank.TryLoad(directory, log);
                var descriptions = bank != null && audio != null && capture != null
                    ? new AudioDescriptions(bank, audio.Descriptions, options, memory, log) : null;
                var accessibility = panel == null ? null : new AccessibilityMenu(options, speech, panel);
                var menus = capture == null ? null : new MenuSpeech(memory, capture, speech,
                    audio == null ? null : audio.PlayTriggerCue, accessibility);
                var run = audio == null ? null : new GameNavigation(speech, audio, log, pad);
                var reader = new FieldReader(memory);
                var places = new TextWindowReader(memory);
                var world = new WorldReader(memory, root, log);
                bool HasFocus() => isEnabled() && ActiveWindowBelongsTo(game.Id);
                while (!stop.IsCancellationRequested)
                {
                    bool focused = HasFocus();
                    long now = clock.ElapsedMilliseconds;
                    int room = -1;
                    int loaded = -1, stage = -1, juliaStep = -1;
                    bool menu = focused && menus?.Update(now, HasFocus) == true;
                    if (focused && !menu && run != null &&
                        (reader.TryRead(out FieldSnapshot snapshot) ||
                         // An actor can turn between reading the mesh and validating the
                         // snapshot. Retry once, requiring fresh control and scene checks.
                         run.walking != null && run.field > 0 && reader.TryRead(out snapshot) ||
                         world.TryRead(out snapshot, run.field == -2 && run.guiding ? run.selected : -1) ||
                         // Re-read a changing sector list once, with every original
                         // mode, ground and movement check, before stopping the walk.
                         run.walking != null && run.field == -2 && world.TryRead(out snapshot, run.selected)) &&
                        ActiveWindowBelongsTo(game.Id))
                    {
                        var action = pad?.Next(menus?.CanBrowseNavigation == true && HasFocus() ? snapshot.Id : 0)
                            ?? NavigationAction.None;
                        run.Update(snapshot, now, menus, action);
                        loaded = snapshot.Id;
                        stage = snapshot.StoryProgress;
                        juliaStep = snapshot.JuliaStep;
                        if (menus?.CanDescribeRoom == true) room = snapshot.Id;
                    }
                    else if (focused && !menu && menus?.CanBrowseNavigation == true &&
                        run?.walking?.ApproachingStreetPause == true && reader.IsStreetPause() && HasFocus())
                    {
                        // Seifer runs ahead here. Keep checking for cancellation,
                        // but send no directions until we have a new playable frame.
                        run.WaitForStreet(now);
                    }
                    else
                    {
                        if (pad != null && (!focused || menus == null || !menus.PollBattlePad(pad, HasFocus)))
                            pad.Suspend();
                        run?.Suspend();
                        // Several Tomb corridors reuse the same field number on reload.
                        if (run != null && run.selected >= 0 && reader.IsChangingField()) run.ResetSelection();
                        if (run != null && run.field != -1 && focused && menus?.InField == true &&
                            reader.TryLoadedZone(out ushort id) && HasFocus())
                        {
                            if (id != run.field) run.EnterZone(id, now);
                            loaded = id;
                            stage = reader.LoadedStory();
                            if (stage == 125 && !menu && menus.CanDescribeRoom && descriptions?.InMovie != true &&
                                reader.TryReadScriptedJump(id, out FieldSnapshot jump) && HasFocus())
                                run.ReportChase(jump, now);
                        }
                        if (!focused) menus?.Clear();
                    }
                    if (loaded != -1 && menus?.SettingsVisible == false && descriptions?.InMovie != true)
                        run.announcements.Tick(loaded, stage, now, places, options.Values.CanPlay(DescriptionKind.Movie),
                            menus.CanBrowseNavigation, priority.Busy, text => run.Speak(text, interrupt: false), juliaStep);
                    descriptions?.Tick(now, focused && HasFocus(), menus.SettingsVisible, menus.InField,
                        room, catalog.EnemyKey(menus.VisibleEnemy), priority.Busy);
                    int interval = run?.walking != null || menus?.NeedsFastPolling == true ? 8 : descriptions?.InMovie == true ? 22 :
                        menu || run?.hasControl == true ? 38 : 75;
                    if (run?.hasControl != true || menus?.CanBrowseNavigation != true)
                        stop.WaitHandle.WaitOne(interval);
                    else
                    {
                        // A fast press can start and end inside the 38 ms
                        // navigation wait. Wake on its leading edge, then
                        // recheck focus and the scene before acting on it.
                        long until = clock.ElapsedMilliseconds + interval;
                        while (!stop.WaitHandle.WaitOne(Math.Min(5, interval)))
                        {
                            if (!HasFocus()) { run.keyboard.Reset(); break; }
                            long sample = clock.ElapsedMilliseconds;
                            if (run.keyboard.Sample(run.field, sample) || sample >= until) break;
                        }
                    }
                }
            }
        }
        catch (Exception error)
        {
            log("Field navigation stopped. " + error);
        }
        finally { MenuFrameReader.PolishFont = false; }
    }

    private static FieldCueAudio TryOpenCueAudio(string directory, AccessibilityAudio options, Action<string> log)
    {
        try
        {
            return new FieldCueAudio(Path.Combine(directory, "navigation"), options);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NAudio.MmException or InvalidDataException)
        {
            log("Field cue audio could not start. " + error.Message);
            return null;
        }
    }

    private void EnterZone(int id, long now)
    {
        ResetSelection();
        keyboard.Reset();
        int from = field;
        field = id;
        if (id != -2 && group == RegionGroup) group = 0;
        announcedDrive = false;
        driveStart = null;
        lastTurn = null;
        turnDue = 0;
        announcedChicobos = candidateChicobos = 0;
        announcedGalleryClock = false;
        galleryClockRetry = 0;
        announcements.Enter(id, now);
        if (zones.Arrive(from, id, now))
        {
            // One-way crossings don't always have a return target.
            audio.Play(EntranceVoice, CueKind.Exit, 0, 0.8);
            log("Zone entrance cue " + from + " -> " + id + ".");
        }
    }

    private void Update(FieldSnapshot frame, long now, MenuSpeech menus, NavigationAction action)
    {
        if (field != frame.Id) EnterZone(frame.Id, now);
        if (loggedField != frame.Id)
        {
            loggedField = frame.Id;
            log("Field navigation active in " + frame.Name + " (" + frame.Id + ").");
        }
        // A conversation or crossing can advance the objective a few frames
        // before the engine changes rooms. Clear it without an erroneous
        // "target unavailable" announcement over the start of the new scene.
        if (frame.TrainCrossed && selected == 500 && selectedScript == (frame.Id == 902 ? 99 : 83))
            ResetSelection();
        if (group == StoryGroup && selected >= 0 && selectedStory != frame.StoryProgress)
        {
            if (StoryNavigation.SameForestExit(frame, selectedStory, selected, selectedScript))
                selectedStory = frame.StoryProgress;
            else ResetSelection();
        }
        if (walking != null && (menus?.CanBrowseNavigation != true || !frame.OnFoot)) EndWalk();
        hasControl = true;
        if (!frame.ExamCar)
        {
            announcedDrive = false;
            driveStart = null;
        }
        else driveStart ??= frame.Player.Position;
        if (frame.ExamCar && !announcedDrive && !guiding && menus?.CanBrowseNavigation == true &&
            NavigationSpeech.ReadyToDrive(menus.DrivingHelpSeen, driveStart.Value, frame.Player.Position) && now >= turnDue)
        {
            turnDue = now + 1500;
            var town = frame.Targets.Find(t => t.Label == "Balamb");
            if (town != null && frame.Terrain.FindRoute(frame.Player.Position, town) is { Count: > 0 } path)
            {
                lastTurn = NavigationSpeech.Steer(frame.Azimuth(path[0]));
                announcedDrive = Speak("Drive to Balamb. " + lastTurn, interrupt: false);
            }
        }
        keyboard.Sample(menus?.CanBrowseNavigation == true ? frame.Id : 0, now);
        while (keyboard.Take(out var key))
        {
            if (loggedKeys.Add(key)) log("Keyboard navigation received " + key + ".");
            Navigate(key, frame, menus, false);
        }

        if (action != NavigationAction.None) Navigate(action, frame, menus, true);
        if (frame.BellInReach && !announcedBell) Speak("Bell in reach.", interrupt: false);
        announcedBell = frame.BellInReach;
        if (frame.GalleryClockVisible && !announcedGalleryClock && now >= galleryClockRetry)
        {
            announcedGalleryClock = Speak(FieldReader.GalleryClockDescription, interrupt: false);
            galleryClockRetry = now + 1000;
        }
        if (menus?.CanBrowseNavigation == true)
        {
            ReportChase(frame, now);
        }
        else
        {
            chase.Reset();
            audio.Stop(FieldCueAudio.MachineVoice);
        }
        UpdateChicoboCount(frame.ChicobosInView, now);
        zones.SetLanding(frame.Player.Position);
        UpdateProximity(frame, now);
        if (guiding) UpdateBeacon(frame, now);
    }

    private void ReportChase(FieldSnapshot frame, long now)
    {
        var previous = chase.Turn;
        var cue = chase.Update(frame, now);
        if (walking != null && previous != chase.Turn) steerDue = beaconDue = 0;
        if (cue.Beat is ChaseBeat beat)
        {
            audio.PlayMachine(cue.Pan, beat);
            if (beat != ChaseBeat.Approach || logged.Add(CueKind.Machine))
                log("Dollet cue " + beat + " in " + frame.Id + ", direction " + cue.Pan + ".");
        }
        // A knock is a one-shot. Let both notes finish when the camera
        // scrolls past an impact. Suspend and zone changes still clear audio.
        if (cue.Speech != null) Speak(cue.Speech, cue.Urgent);
    }

    private void UpdateChicoboCount(int visible, long now)
    {
        if (visible != candidateChicobos)
        {
            candidateChicobos = visible;
            chicobosSince = now;
        }
        if (visible == announcedChicobos || now - chicobosSince < 150) return;

        Speak(visible switch
        {
            0 => "No chicobos in view.",
            1 => "One chicobo in view.",
            _ => visible + " chicobos in view."
        }, interrupt: false);
        announcedChicobos = visible;
    }

    private void WaitForStreet(long now)
    {
        keyboard.Sample(field, now);
        var action = pad.Next(field);
        if (keyboard.Take(out _) || action is not (NavigationAction.None or NavigationAction.Open) ||
            !walking.CanWait(now) || pad.Drive(field, 0) != 1)
        {
            EndWalk();
            Speak("Auto-walk stopped.");
            return;
        }
        if (!routeBlocked)
        {
            audio.Stop(BeaconVoice);
            log("Auto-walk waiting for Seifer on Uphill street.");
        }
        routeBlocked = true;
        steerDue = 0;
    }

    private void Suspend()
    {
        keyboard.Reset();
        EndWalk();
        if (!hasControl) return;
        chase.Reset();
        // Retain a selection during temporary interruptions on the same field,
        // but stop immediately and require a fresh snapshot before resuming.
        audio.Clear();
        due.Clear();
        beaconDue = 0;
        hasControl = announcedBell = false;
    }

    private void ResetSelection()
    {
        EndWalk();
        guiding = false;
        routeBlocked = false;
        selected = -1;
        follow = null;
        audio.Clear();
        due.Clear();
        logged.Clear();
    }

    private void EndWalk()
    {
        if (walking == null) return;
        pad.Halt();
        walking = null;
        guiding = routeBlocked = false;
        audio.Stop(BeaconVoice);
    }

    private FieldTarget SelectedTarget(FieldSnapshot frame)
    {
        if (selected < 0) return null;
        if (group == RegionGroup)
            return region?.Id == selected && frame.Terrain?.RegionMode == regionMode ? region : null;
        var current = group == StoryGroup
            ? selectedStory == frame.StoryProgress
                ? StoryNavigation.Targets(frame, selected).Find(t => t.Id == selected && t.Script == selectedScript)
                : null
            : frame.Targets.Find(t => t.Id == selected) ??
                (frame.ContinuedBeacon?.Id == selected ? frame.ContinuedBeacon : null);
        return current != null && follow != null && !follow.Matches(frame, current) ? null : current;
    }

    private void Select(FieldSnapshot frame, FieldTarget target)
    {
        region = group == RegionGroup ? target : null;
        if (region != null) regionMode = frame.Terrain.RegionMode;
        selected = target.Id;
        selectedStory = frame.StoryProgress;
        selectedScript = target.Script;
        follow = target.Kind == CueKind.Person && target.ActorModel >= 0 && target.Script >= 0
            ? new ActorFollow(frame, target) : null;
    }

    internal static List<FieldTarget> Browse(FieldSnapshot frame, int category)
    {
        var choices = category == StoryGroup ? StoryNavigation.Targets(frame) :
            frame.Targets.Where(target => !target.StoryOnly && category switch
            {
                0 => true,
                1 => target.Kind == CueKind.Exit,
                2 => target.Kind == CueKind.Person,
                3 => target.Kind == CueKind.Object,
                _ => false
            })
            .OrderBy(target => frame.Player.Position.Distance(target.Location.Position))
            .ThenBy(target => target.Id)
            .ToList();
        // Nearby islands can be loaded too. Only offer routes the current mode
        // of travel can follow. Run pathfinding on browse, not every game tick.
        if (frame.Terrain != null)
            choices.RemoveAll(t => frame.Terrain.FindRoute(frame.Player.Position, t) == null);
        return choices;
    }

    private void Navigate(NavigationAction action, FieldSnapshot frame, MenuSpeech menus, bool controller)
    {
        menus?.TrainInput.SetDevice(controller);
        // A successful hook alone does not establish that an LT command was delivered.
        if (controller && action == NavigationAction.Open && !loggedPadOpen)
        {
            loggedPadOpen = true;
            log(pad.DirectSony ? "Direct Sony navigation opened with L2." : "Controller navigation opened with LT.");
        }
        else if (controller && action != NavigationAction.Open && !loggedPadCommand)
        {
            loggedPadCommand = true;
            log((pad.DirectSony ? "Direct Sony" : "Controller") + " navigation received its first command. " + action + ".");
        }
        if (action == NavigationAction.Open)
        {
            var target = SelectedTarget(frame);
            if (target != null && frame.Terrain != null && frame.Terrain.FindRoute(frame.Player.Position, target) == null)
                target = null;
            Speak("Navigation. " + Groups[group] + ". " + (target != null ? frame.SpokenLabel(target) + "." :
                pad.DirectSony ? "Left and right for categories, up and down for targets. Cross to guide. Square to auto-walk. Circle to stop." :
                "Left and right for categories, up and down for targets. A to guide. X to auto-walk. B to stop."));
            return;
        }
        if (walking != null)
        {
            EndWalk();
            if (action is NavigationAction.AutoWalk or NavigationAction.Stop or NavigationAction.Toggle)
            {
                Speak("Auto-walk stopped.");
                return;
            }
        }
        if (action == NavigationAction.AutoWalk)
        {
            if (menus?.CanBrowseNavigation != true) return;
            if (!frame.OnFoot || pad == null)
            {
                Speak(frame.ExamCar ? "Drive manually. Use the beacon for directions." :
                    !frame.OnFoot ? "Auto-walk is only available on foot." : "Auto-walk unavailable.");
                return;
            }
            var target = SelectedTarget(frame);
            if (target == null)
            {
                Speak(selected < 0 ? "Select a target first." : "Target unavailable.");
                return;
            }
            pad.Halt(controller && pad.DirectSony);
            if (target.CanConfirm && !AutoWalk.ChaseRunner(frame, target))
            {
                Arrive(frame, target);
                return;
            }
            walking = new AutoWalk(AutoWalk.ChaseRunner(frame, target));
            LogDormitoryWalk(frame, target, "start");
            guiding = true;
            routeBlocked = false;
            steerDue = beaconDue = 0;
            Speak(NavigationSpeech.Start(frame, target, controller));
            return;
        }
        if (action is NavigationAction.PreviousCategory or NavigationAction.NextCategory)
        {
            group = NextGroup(group, action == NavigationAction.PreviousCategory, frame.Terrain != null);
            selected = -1;
            guiding = false;
            routeBlocked = false;
            audio.Stop(BeaconVoice);
            Speak(Groups[group]);
            return;
        }

        if (action == NavigationAction.Stop || (action == NavigationAction.Toggle && guiding))
        {
            guiding = false;
            routeBlocked = false;
            audio.Stop(BeaconVoice);
            Speak("Beacon off.");
            return;
        }

        if (selected >= 0 && (action == NavigationAction.Guide || group == StoryGroup && action == NavigationAction.Toggle)
            && (group is StoryGroup or RegionGroup || follow != null ? SelectedTarget(frame) == null : !frame.Targets.Exists(t => t.Id == selected)))
        {
            if (group != StoryGroup && guiding && frame.ContinuedBeacon?.Id == selected)
            {
                Speak("Beacon on. " + frame.ContinuedBeacon.Label + ".");
                return;
            }
            ResetSelection();
            Speak("Target unavailable.");
            return;
        }
        int direction = action is NavigationAction.Guide or NavigationAction.Toggle ? 0 :
            action == NavigationAction.PreviousTarget ? -1 : 1;
        FieldTarget choice = null;
        if (group == RegionGroup)
        {
            choice = frame.Terrain?.ForRegions().RegionTarget(frame.Player.Position, selected, direction);
            if (choice == null && selected >= 0 && direction == 0)
            {
                ResetSelection();
                Speak("Target unavailable.");
                return;
            }
        }
        else
        {
            var visible = Browse(frame, group);
            if (visible.Count > 0)
            {
                int current = visible.FindIndex(target => target.Id == selected);
                choice = visible[current < 0 ? 0 : (current + direction + visible.Count) % visible.Count];
            }
        }
        if (choice == null)
        {
            guiding = false;
            selected = -1;
            audio.Stop(BeaconVoice);
            if (frame.Id == MenuSpeech.OpeningHallway && menus?.RepeatHallwayPrompt() == true) return;
            if (group == StoryGroup && ZoneAnnouncements.WaitHint(frame.Id, frame.StoryProgress, frame.JuliaStep) is string hint)
            {
                Speak(hint);
                return;
            }
            string scope = frame.Id == -2 ? "in this part of the world map." : "in this room.";
            Speak((group == StoryGroup ? "No current story targets " : "No reachable targets ") + scope);
            return;
        }

        if (direction == 0)
        {
            FieldTarget target = choice;
            Select(frame, target);
            if (target.CanConfirm)
            {
                Arrive(frame, target);
                return;
            }
            guiding = true;
            routeBlocked = false;
            beaconDue = 0;
            lastTurn = null;
            Speak("Beacon on. " + frame.SpokenLabel(target) + "." +
                (ActorFollow.CardRunner(frame.Id, target.Script, target.ActorModel)
                    ? " Get ready to press the card button." : ""));
            return;
        }

        if (controller) guiding = false;
        Select(frame, choice);
        routeBlocked = false;
        beaconDue = 0;
        audio.Stop(BeaconVoice);
        Speak(frame.SpokenLabel(choice) + ".");
    }

    private void UpdateProximity(FieldSnapshot frame, long now)
    {
        var eligible = new HashSet<int>();
        double defaultRadius = frame.Terrain == null ? NearRadius : 768;
        foreach (FieldTarget target in frame.Targets.Where(frame.CanPlayProximity)
                     .OrderBy(item => frame.Player.Position.PlanarDistance(item.Location.Position)).Take(32))
        {
            FieldPoint point = target.Location.Position;
            double near = target.ProximityRadius > 0 ? target.ProximityRadius : defaultRadius;
            double distance = frame.Player.Position.PlanarDistance(point);
            if (distance >= near || Math.Abs(frame.Player.Position.Z - point.Z) > 1.85 * UnitsPerMetre ||
                !(frame.Terrain?.Traversable(frame.Player.Position, point) ??
                    frame.Mesh.Traversable(frame.Player, target.Location, frame.Locks)))
                continue;

            eligible.Add(target.Id);
            if (due.TryGetValue(target.Id, out long deadline) && now < deadline) continue;
            double proportion = distance / near;
            int cooldown;
            double gain;
            switch (target.Kind)
            {
                case CueKind.Exit:
                    if (!zones.TryApproach(now, point)) continue;
                    cooldown = 3200;
                    // At the edge of the radius the first sample used to
                    // be almost silent until well after the player crossed.
                    gain = Math.Clamp(1 - proportion, 0.4, 0.8);
                    break;
                case CueKind.Person:
                    cooldown = 620 + (int)Math.Round(580 * proportion);
                    gain = 0.88 - 0.65 * proportion;
                    break;
                default:
                    cooldown = 1080 + (int)Math.Round(620 * proportion);
                    gain = 0.88 - 0.65 * proportion;
                    break;
            }

            due[target.Id] = now + cooldown;
            audio.Play(target.Id, target.Kind, frame.Azimuth(point), gain);
            LogFirstCue(target.Kind, frame);
        }

        foreach (int id in due.Keys.Where(id => !eligible.Contains(id)).ToArray())
        {
            due.Remove(id);
            audio.Stop(id);
        }
    }

    private void Arrive(FieldSnapshot frame, FieldTarget target)
    {
        EndWalk();
        guiding = routeBlocked = false;
        audio.Stop(BeaconVoice);
        Speak(NavigationSpeech.Arrival(frame, target));
    }

    private void LogDormitoryWalk(FieldSnapshot frame, FieldTarget target, string state)
    {
        if (frame.Id is not (241 or 242 or 243) || frame.StoryProgress != 145) return;
        var p = frame.Player;
        log($"Dormitory walk {state}. Field {frame.Id}, target {target.Id}, " +
            $"triangle {p.Triangle}, position {p.Position.X:F0},{p.Position.Y:F0}, " +
            $"yaw {frame.FieldYaw}, obstacles {frame.Obstacles?.Count}.");
    }

    private bool Drive(int fieldId, int input, long now)
    {
        int result = input == 0 ? 0 : pad.Drive(fieldId, walking.WithContext(input));
        if (result != 1)
        {
            EndWalk();
            Speak(input == 0 ? "Path blocked. Auto-walk stopped." :
                result == -1 ? "Auto-walk unavailable." : "Auto-walk stopped.");
            return false;
        }
        steerDue = now + 24;
        return true;
    }

    // At the chair, a step or a turn may still be necessary. Only FFVIII's
    // live Confirm check can complete either half of this interaction.
    internal static FieldPoint? JuliaFinalStep(FieldSnapshot frame, FieldTarget target, double distance)
    {
        if (frame.Id != 738 || frame.StoryProgress != 228 || frame.JuliaStep is not (0 or 2) ||
            target.Script != 117 || target.ActorModel != 8 || target.CanConfirm ||
            target.CuePoint is not FieldPoint actor || distance > 24) return null;
        FieldPoint player = frame.Player.Position;
        return FieldPoint.Between(player, actor, Math.Min(1, 20 / Math.Max(1, player.PlanarDistance(actor))));
    }

    private void UpdateBeacon(FieldSnapshot frame, long now)
    {
        FieldTarget target = SelectedTarget(frame);
        if (target == null)
        {
            bool paused = follow?.Paused == true;
            if (follow != null && follow.CanPause(frame, now))
            {
                if (!paused)
                {
                    audio.Stop(BeaconVoice);
                    if (frame.HiddenRunner == selected) Speak("Waiting for the running boy to return.");
                }
                // Zero input still checks for manual takeover. Discard the
                // old motion sample before the runner appears at a new start.
                if (walking != null && pad.Drive(frame.Id, walking.WithContext(0)) != 1)
                {
                    EndWalk();
                    Speak("Auto-walk stopped.");
                }
                return;
            }
            EndWalk();
            guiding = false;
            selected = -1;
            audio.Stop(BeaconVoice);
            Speak("Target unavailable.");
            return;
        }

        if (follow?.Paused == true)
        {
            follow.Resume();
            walking?.ResumePursuit();
            beaconDue = steerDue = 0;
        }

        if (group == RegionGroup && frame.Terrain.InRegion(frame.Player.Position, selected))
        {
            Arrive(frame, target);
            return;
        }

        // Native interaction can succeed before the last waypoint, including
        // across counters or while collision keeps us outside the marker.
        if (walking != null && AutoWalk.ChaseRunner(frame, target))
        {
            if (walking.AnnounceCardWindow(target.CanConfirm, now))
            {
                log("Running boy in range. Keeping pace for a manual challenge.");
                Speak("Tap Card repeatedly.");
            }
            if (walking.MatchPace(frame, target))
            {
                // Zero still polls for manual movement, unlike ending a walk.
                if (pad.Drive(frame.Id, walking.WithContext(0)) != 1)
                {
                    EndWalk();
                    Speak("Auto-walk stopped.");
                }
                steerDue = 0;
                return;
            }
        }
        else if (target.CanConfirm)
        {
            Arrive(frame, target);
            return;
        }
        if (now < (walking == null ? beaconDue : steerDue)) return;
        if (walking?.BridgeRetreat(frame, target, chase.Turn, now) is int retreat)
        {
            routeBlocked = false;
            if (Drive(frame.Id, retreat, now) && now >= beaconDue)
            {
                audio.Play(BeaconVoice, CueKind.Beacon, 270, 0.92);
                beaconDue = now + 500;
            }
            return;
        }
        var destination = walking != null && follow != null
            ? walking.Intercept(frame, target, now) : target.Location;
        var route = frame.Terrain == null
            ? frame.Mesh.FindRoute(frame.Player, destination, frame.Locks, frame.Reachable, target.Waypoints)
            : (group == RegionGroup ? frame.Terrain.ForRegions() : frame.Terrain).FindRoute(frame.Player.Position, target);
        if (route == null)
        {
            EndWalk();
            guiding = false;
            audio.Stop(BeaconVoice);
            Speak("No walkable route.");
            return;
        }

        if (frame.Terrain == null)
            route = frame.Mesh.Detour(frame.Player, destination, route, frame.Locks,
                frame.Reachable, frame.Obstacles, target.Id);
        if (route == null)
        {
            audio.Stop(BeaconVoice);
            if (walking != null)
            {
                if (!walking.CanWait(now) || pad.Drive(frame.Id, walking.WithContext(0)) != 1)
                {
                    EndWalk();
                    Speak("Auto-walk stopped.");
                    return;
                }
                if (!routeBlocked) Speak("Path blocked. Waiting for a clear route.");
                routeBlocked = true;
                steerDue = now + 60;
                return;
            }
            if (!routeBlocked) Speak("Path blocked.");
            routeBlocked = true;
            beaconDue = now + 300;
            return;
        }
        if (routeBlocked && walking != null) Speak("Path clear. Continuing.", interrupt: false);
        routeBlocked = false;

        FieldPoint start = frame.Player.Position;
        double distance = 0;
        foreach (FieldPoint waypoint in route)
        {
            distance += start.Distance(waypoint);
            start = waypoint;
        }
        double remaining = Math.Max(0, distance - (target.StopAtInteractionRange ? 0 : target.InteractionDistance));
        // A predicted waypoint is never an arrival. For a moving actor
        // require the live facing/range check at the top of this method.
        if (JuliaFinalStep(frame, target, distance) is FieldPoint towardChair)
        {
            route.Clear();
            route.Add(towardChair);
        }
        else if (walking?.Pursuing != true && !ActorFollow.CardRunner(frame.Id, target.Script, target.ActorModel) &&
            remaining <= (walking != null && target.InteractionDistance < 24 ? 14 : 3) && target.Kind != CueKind.Exit)
        {
            Arrive(frame, target);
            return;
        }

        if (walking != null)
        {
            int input = walking.Step(frame, target, route, distance, now);
            if (input == 0) LogDormitoryWalk(frame, target, "stalled");
            if (!Drive(frame.Id, input, now) || now < beaconDue) return;
        }
        if (route.Count == 0) return;

        // Stay with the first walkable leg until it becomes very short. A
        // target near a corner never plays from the inaccessible straight line.
        FieldPoint toward = route[0];
        double azimuth = frame.Azimuth(toward);
        if (frame.ExamCar && now >= turnDue)
        {
            string turn = NavigationSpeech.Steer(azimuth);
            if (turn != lastTurn && Speak(turn, interrupt: false))
            {
                lastTurn = turn;
                turnDue = now + 1800;
            }
        }
        audio.Play(BeaconVoice, CueKind.Beacon, azimuth, 0.92);
        double metres = remaining / UnitsPerMetre;
        beaconDue = frame.ExamCar ? now + 400 : now + 220 + (int)Math.Round(980 * metres / (metres + 6));
        LogFirstCue(CueKind.Beacon, frame);
    }

    private void LogFirstCue(CueKind kind, FieldSnapshot frame)
    {
        if (logged.Add(kind))
            log("Field navigation played " + kind + " in " + frame.Name + " (" + frame.Id + ").");
    }

    private bool Speak(string text, bool interrupt = true)
    {
        speech.ResetDeduplication();
        return speech.Speak(text, interrupt);
    }

    private static bool ActiveWindowBelongsTo(int pid)
    {
        IntPtr window = GetForegroundWindow();
        return window != IntPtr.Zero && GetWindowThreadProcessId(window, out uint owner) != 0 && owner == pid;
    }

    internal static bool KeyIsDown(int code) => (GetAsyncKeyState(code) & 0x8000) != 0;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}

