using System;
using System.Linq;
using Ff8.Accessibility.Navigation;
using Ff8.Accessibility.Menus;

internal static class TimberChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var input = new TrainInput();
        input.SetDevice(true);
        string Prompt(string text) => MenuSpeech.TrainKeypadPrompt(text, input);
        check(Prompt("“Il codice è 4 3 2 1 !”") == "ipsilon, ics, a, bi" &&
            Prompt("Rinoa “Il codice è 3 3 2 2 !”") == "ics, ics, a, a" &&
            Prompt("Inserire codice d'accesso") == "Via", "Italian train keypad and input cue");
        foreach (string original in new[] { "Codice errato", "Codice 1 confermato", "Il codice è 3124, dovrai premere",
            "Il codice è 123", "Il codice è 12341", "Il codice è 1235", "The code is 1234" })
            check(Prompt(original) == original, "Keep other train dialogue: " + original);

        const string example = "“Il codice è 1 2 3 4 !”";
        input.Observe(true, false);
        check(Prompt(example) == "ci, ics, bi, vi" && input.Diagram().StartsWith("Tastiera"),
            "Keyboard after controller uses the PC train buttons");
        input.Observe(false, false);
        check(Prompt(example) == "ci, ics, bi, vi", "An idle pad does not override the keyboard");
        input.Observe(false, true);
        check(Prompt(example) == "bi, a, ics, ipsilon" && input.Diagram().StartsWith("Controller"),
            "Controller after keyboard uses the Xbox train buttons");
        input.SetDevice(false);
        input.Bind(new[] { "select 0 90", "select 1 257", "menu 0 86", "cancel 0 -1" }, true);
        check(Prompt(example) == "ci, Z, bi, vi", "Use the primary keyboard binding");
        input.SetDevice(true);
        input.Bind(new[] { "card 3", "menu 4" }, false);
        check(Prompt(example) == "bi, a, ipsilon, ics", "Use the configured Xbox face buttons");

        MeshLocation pos = new(new FieldPoint(0,0,0),0);
        FieldTarget Exit(int dest) => new(300,"Door",CueKind.Exit,pos,6) { Destination=dest };
        FieldTarget Person(string name, int script) => new(104,name,CueKind.Person,pos,80) { Script=script };
        FieldSnapshot Room(int f, int stage, params FieldTarget[] targets) =>
            new() { Id=f, StoryProgress=stage, Targets=targets.ToList(), Player=pos };
        FieldTarget Next(FieldSnapshot room) => GameNavigation.Browse(room,4).SingleOrDefault();

        foreach (var (field,stage,dest) in new[] {
            (263,205,264), (818,22,819), (819,22,817), (819,216,817), (817,216,820),
            (817,217,820), (820,217,821), (820,218,821), (757,222,759), (759,222,741),
            (741,222,736), (736,223,717), (717,228,736), (892,235,894), (894,235,895) })
        {
            var door=Exit(dest);
            check(Next(Room(field,stage,Exit(999),door))==door && Next(Room(field,stage,Exit(999)))==null,
                $"Use the available forward exit in {field} during {stage}");
        }
        check(FieldReader.HotelBarTurn(new FieldPoint(789,-1455,0))?.Length==1 &&
            FieldReader.HotelBarTurn(new FieldPoint(513,-1098,0))?[0].Y==-850 &&
            FieldReader.HotelBarTurn(new FieldPoint(513,-850,0))==null &&
            FieldReader.HotelBarTurn(new FieldPoint(-1365,-145,900))==null,
            "Clear the corner of the table before turning toward the hotel stairs");
        check(StoryNavigation.SameForestExit(Room(819,216,Exit(817)),22,300,-1) &&
            StoryNavigation.SameForestExit(Room(817,217,Exit(820)),216,300,-1) &&
            !StoryNavigation.SameForestExit(Room(819,216,Exit(818)),22,300,-1) &&
            !StoryNavigation.SameForestExit(Room(817,217),216,300,-1),
            "Keep the existing forest exit through movement dialogue only while it stays available");
        check(ZoneAnnouncements.WaitHint(738,228,0)=="Move south toward Julia." &&
            ZoneAnnouncements.WaitHint(738,228,2)=="Talk to Julia again." &&
            ZoneAnnouncements.WaitHint(738,228,1)==null && ZoneAnnouncements.WaitHint(738,228)==null &&
            ZoneAnnouncements.WaitHint(738,233,0)==null,"Cue only the active hotel conversation breaks");
        var ticket=new FieldTarget(500,"Train platform ticket check",CueKind.Object,pos,22) { Script=85 };
        var platform=Exit(104);
        var station=Room(127,205,ticket,platform);
        check(Next(station)==null,"Missing ticket state cannot send the player through a closed gate");
        station.TicketBought=false;
        check(Next(station)==ticket,"Buy the ticket first");
        station.TicketBought=true;
        check(Next(station)==platform,"Use the platform after purchase");
        foreach (var (field,stage,script) in new[] { (104,205,81), (264,205,115), (717,224,170) })
        {
            var line=new FieldTarget(500,StoryNavigation.SceneCrossing(field,script,stage),CueKind.Exit,pos,6)
                { Script=script, StoryOnly=true };
            var room=Room(field,stage,Person("Zell",33),line);
            check(NavigationSpeech.Start(room,line)=="Auto-walk. "+line.Label+".",
                $"Speak the movement instruction as a sentence in {field}");
            check(line.Label!=null && Next(room)==line && !GameNavigation.Browse(room,1).Contains(line)
                && StoryNavigation.SceneCrossing(field,script,stage+1)==null,
                $"Select only the active scene crossing in {field}");
        }
        var corridor=new FieldTarget(500,"Train corridor",CueKind.Exit,pos,6);
        check(Next(Room(265,205,Person("Zell",25),corridor))==corridor,"Do not loop back to Zell by the save point");
        var van=new FieldTarget(405,"Van",CueKind.Object,pos,42) { InteractionActor=3,CanConfirm=true };
        check(Next(Room(821,218,van))==van && NavigationSpeech.Arrival(Room(821,218),van).Contains("Press Confirm"),
            "A ready van tells the player to press Confirm");
        var waitress=Person("Waitress",139);
        var julia=Person("Julia",117);
        var kiros=Person("Kiros",67);
        var front=Person("Receptionist",53);
        check(Next(Room(717,223,julia,waitress))==waitress && Next(Room(736,228,front,Exit(717)))==front,
            "Waitress before the piano and receptionist after the invitation");
        kiros.InteractionActor=-1;
        var table=Next(Room(717,226,kiros,julia));
        check(table?.Label=="Return to the table" && table.StoryOnly && table.Id==kiros.Id,
            "Return to Kiros by contact instead of repeating his optional dialogue");
        var hotel=Room(738,228,julia);
        foreach (int phase in new[] {-1,0,1,2,3})
        {
            hotel.JuliaStep=phase;
            check(Next(hotel)==(phase is 0 or 2 ? julia : null),"Julia at the two playable conversation breaks");
        }
        // From the second conversation in the copied save, the former
        // marker said reached at (-11,205). Confirm only worked a step later.
        hotel.JuliaStep=2;
        hotel.Player=new MeshLocation(new FieldPoint(-11,205,0),51);
        hotel.FieldYaw=128;
        julia.ActorModel=8;
        julia.CuePoint=new FieldPoint(84,301,0);
        var chair=GameNavigation.JuliaFinalStep(hotel,julia,10);
        check(chair.HasValue && new AutoWalk().Step(hotel,julia,new[]{chair.Value},10,410)==9,
            "Step up and right at the second chair when Confirm is still out of range");
        check(GameNavigation.JuliaFinalStep(hotel,julia,60)==null,
            "Follow the hotel walkmesh before the final turn");
        julia.CanConfirm=true;
        check(GameNavigation.JuliaFinalStep(hotel,julia,10)==null,
            "Give the player Confirm as soon as Julia can receive it");
        var man=Person("Man at the station",81);
        man.InteractionActor=-1;
        var departure=Exit(918);
        var timber=Room(919,235,man,departure);
        check(FieldReader.StationContactState(650,0)==false && FieldReader.StationContactState(1,1)==true &&
            FieldReader.StationContactState(1,0)==null && FieldReader.StationContactState(48,1)==null,
            "Use Watts's actual contact transition even when the password leaves B535 clear");
        timber.ContactMet=FieldReader.StationContactState(650,0);
        check(Next(timber)?.Id==man.Id && Next(timber)?.StoryOnly==true,"Walk up to the contact before departure");
        timber.ContactMet=FieldReader.StationContactState(1,1);
        check(Next(timber)==departure,"Follow the contact after the rendezvous");
        foreach (string label in new[] { "Woman on the bed", "Woman" })
        {
            var woman=Person(label,20);
            check(Next(Room(895,235,Person("Dog",42),woman))==woman, "Follow the visible third-car interaction: "+label);
        }
        check(Next(Room(895,235,Person("Dog",42)))==null,"The dog cannot substitute for the story interaction");
        var kid=Person("Running boy",97);
        kid.ActorModel=18; kid.CanConfirm=true;
        var hall=Room(165,205,kid);
        var chase=new AutoWalk(true);
        check(chase.WithContext(0)==32 && chase.WithContext(8)==40 && new AutoWalk().WithContext(8)==8,
            "Only a runner chase exempts Card from manual takeover");
        check(chase.MatchPace(hall,kid) && !chase.MatchPace(hall,julia) &&
            !chase.MatchPace(Room(166,205),kid),"Pace only the active runner in his own room");
        kid.CanConfirm=false;
        check(!chase.MatchPace(hall,kid) && !chase.AnnounceCardWindow(false,100) &&
            chase.AnnounceCardWindow(true,200) && !chase.AnnounceCardWindow(true,300) &&
            !chase.AnnounceCardWindow(true,900) && chase.AnnounceCardWindow(true,3100),
            "Continue after a missed window and avoid repeated speech during a pass");
        check(NavigationSpeech.Start(hall,kid,true).Contains("Release the trigger") &&
            !NavigationSpeech.Start(hall,kid,false).Contains("trigger"),"Controller reminder before manual taps");
    }
}
