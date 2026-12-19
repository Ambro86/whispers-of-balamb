using System;
using System.Collections.Generic;

namespace Ff8.Accessibility.Navigation;

internal sealed class WorldReader
{
    private const uint GameContext = 0x01A79D88;
    private const uint WorldLoop = 0x0053F0F0;
    private const uint LeavingWorld = 0x0203ED2C;
    private const uint Position = 0x0203EE80;
    private const uint WorldStory = 0x02036BDE;
    private const uint Vehicle = 0x020409E0;
    private const uint WorldHeading = 0x0203ED02;
    private const uint VehicleHeading = 0x0203FE52;
    private const uint CameraMatrix = 0x02040140;
    private const uint CameraTranslation = 0x02045C98;
    private const uint CactuarSlot = 0x00C7665C;
    private const uint CactuarPhase = 0x02040A1C;
    private const uint GardenDockGate = 0x02036BDD;
    private static readonly FieldPoint BalambShore = new(16021, -23648, -90);
    private static readonly FieldPoint BalambSeaApproach = new(15488, -24128, 0);
    private static readonly FieldPoint BalambRagnarokLanding = new(14372, -27098, 0);
    private static readonly FieldPoint BalambRagnarokSouthApproach = new(13524, -27605, -352);
    private static readonly FieldPoint BalambRagnarokEastApproach = new(14608, -27881, -523);
    private static readonly FieldPoint[] BalambTownPath =
    {
        new(14452, -26539, -389), new(14912, -26592, -452), new(15168, -27008, -516),
        new(15024, -27824, -536), new(13232, -27552, -305)
    };
    private static readonly FieldPoint TrabiaShore = new(35326, -42701, -115);
    private static readonly FieldPoint TrabiaSeaApproach = new(34772, -42838, 0);
    private static readonly FieldPoint TrabiaGardenLanding = new(50240, -57280, -787);
    private static readonly FieldPoint ShumiEasternBeach = new(18980, -85420, -7);
    private static readonly FieldPoint ShumiSeaApproach = new(19010, -84960, 0);
    private static readonly FieldPoint ShumiVillageLanding = new(13568, -83328, -828);
    private static readonly FieldPoint EdeaHouseLanding = new(-27953, 67873, -314);
    private static readonly FieldPoint EdeaHousePath = new(-27050, 68980, -118);
    private static readonly FieldPoint EdeaHouseRagnarokLanding = new(-27904, 68864, -268);
    private static readonly FieldPoint EdeaHouseEasternPath = new(-26496, 68992, -53);
    private static readonly FieldPoint EdeaHouseBeach = new(-26496, 69376, -4);
    private static readonly FieldPoint EdeaHouseBeachTurn = new(-27008, 69504, -13);
    private static readonly FieldPoint EdeaHouseSouthernPath = new(-28224, 69888, -112);
    private static readonly FieldPoint CentraRuinsLanding = new(5976, 54372, -480);
    private static readonly FieldPoint CentraRuinsEastApproach = new(6848, 54464, -516);
    private static readonly FieldPoint CentraRuinsNorthApproach = new(6864, 55072, -556);
    private static readonly FieldPoint CentraRagnarokNorthTurn = new(6848, 54816, -520);
    private static readonly FieldPoint CentraRagnarokBoardingPoint = new(6388, 54482, -490);
    private static readonly FieldPoint GrandidiLanding = new(104188, -20600, -1237);
    private static readonly FieldPoint[] GrandidiForestPath =
    {
        new(103425, -20137, -1295), new(103303, -20645, -1310)
    };
    private static readonly FieldPoint DolletRagnarokLanding = new(-16864, -40026, -568);
    private static readonly FieldPoint DolletRagnarokBoardingPoint = new(-16447, -40350, -489);
    private static readonly FieldPoint DolletRagnarokSouthApproach = new(-16012, -40224, -286);
    private static readonly FieldPoint[] DolletTownPath =
    {
        new(-16818, -40803, -596), new(-16308, -40716, -397), new(-16036, -40300, -303)
    };
    private static readonly FieldPoint TimberRagnarokLanding = new(-21120, -8610, -827);
    private static readonly FieldPoint[] TimberTownPath =
    {
        new(-20496, -7868, -806), new(-21120, -7648, -808)
    };
    private const int RagnarokTargetId = 661;
    private static readonly FieldPoint TimberShore = new(-27188, -3741, -83);
    private static readonly FieldPoint TimberSeaApproach = new(-27200, -2372, 0);
    private static readonly FieldPoint ObelLakeLanding = new(-23040, -12544, -909);
    private static readonly FieldPoint BasicsForestRagnarokLanding = new(9884, -62856, -510);
    private static readonly FieldPoint SolitudeRagnarokLanding = new(18964, 22510, -393);
    private static readonly FieldPoint FunForestRagnarokLanding = new(-19756, 69768, -433);
    private static readonly FieldPoint EnclosedForestRagnarokLanding = new(41916, 76340, -216);
    private static readonly FieldPoint RoamingForestRagnarokLanding = new(50744, -64643, -806);
    private static readonly FieldPoint[] BasicsForestPath =
    {
        new(10064, -64128, -542), new(10880, -64256, -633)
    };
    private static readonly FieldPoint[] FunForestPath =
    {
        new(-20096, 70832, -347), new(-20704, 70752, -420), new(-20864, 70112, -443)
    };
    private static readonly FieldPoint[] EnclosedForestPath =
    {
        new(42624, 75472, -247), new(43152, 75232, -252)
    };
    private static readonly FieldPoint[] RoamingForestPath =
    {
        new(50608, -65536, -796), new(51200, -65536, -749),
        new(51456, -65248, -753), new(51776, -64656, -1089)
    };
    private static readonly FieldPoint[] ObelLakeShorePath =
    {
        new(-24096, -12224, -925), new(-24270, -12384, -913)
    };
    private const uint RagnarokSlot = 0x00C7664C;
    private const uint GardenSlot = 0x00C76654;
    private const uint AlternateGardenSlot = 0x00C76658;
    private const uint WorldActors = 0x020426C0;
    private const uint WorldActorCount = 0x02045C40;
    private const uint WorldActorSize = 0x28;
    private const byte TimeCompressionPortal = 92;
    private static readonly Entrance[] Entrances =
    {
        new("Balamb", new FieldPoint(12855, -26796, -304), EndStory: 3900),
        new("Balamb Garden", new FieldPoint(24533, -29918, -700), EndStory: 570),
        new("Fire Cavern", new FieldPoint(30132, -29539, -694)),
        new("Timber", new FieldPoint(-22476, -5291, -724), EndStory: 3900),
        new("Dollet", new FieldPoint(-14513, -39119, -130), EndStory: 3900),
        new("Deling City", new FieldPoint(-61426, -30934, -893), EndStory: 3900),
        new("Tomb of the Unknown King", new FieldPoint(-42272, -36762, -382)),
        new("Yaulny Canyon forest", new FieldPoint(-31232, -26368, -866), 290, 315),
        new("Galbadia Garden", new FieldPoint(-35968, -27008, -333), 290, 490),
        new("Galbadia Garden Station", new FieldPoint(-38880, -24700, -713), 290, 3900,
            new FieldPoint(-38260, -24640, -660)),
        new("D-District Prison", new FieldPoint(-55197, -6354, -190), 350, 3900),
        new("Winhill west entrance", new FieldPoint(-51503, 6374, -385), 750, 3900),
        new("Winhill east entrance", new FieldPoint(-50954, 6287, -385), 750, 3900),
        new("Centra Ruins", new FieldPoint(6232, 55268, -607)),
        new("Edea's House", new FieldPoint(-29505, 70019, -258), 900),
        new("Shumi Village", new FieldPoint(12678, -83759, -877), 750, 3900),
        new("Trabia Garden", new FieldPoint(49054, -58558, -800), 750, 3900),
        new("Esthar City", new FieldPoint(56875, 10305, -400), 1750, 3900),
        new("Lunatic Pandora Laboratory", new FieldPoint(84049, -3182, -330), 1750, 5000),
        new("Lunar Gate", new FieldPoint(96263, 9869, -360), 1750, 3900),
        new("Sorceress Memorial", new FieldPoint(78020, 12451, -239), 1750, 3900),
        new("Tears' Point", new FieldPoint(85887, 25810, -365), 1750, 5000),
        new("Beginner's Forest", new FieldPoint(10825, -80748, -1264), ChocoboAccess: true),
        new("Basics Forest", new FieldPoint(11480, -63877, -1028), ChocoboAccess: true),
        new("Roaming Forest", new FieldPoint(52024, -63875, -1172), 750, ChocoboAccess: true),
        new("Chocobo Sanctuary", new FieldPoint(97442, -48326, -1299), ChocoboAccess: true),
        new("Enclosed Forest", new FieldPoint(44220, 76084, -588), ChocoboAccess: true),
        new("Forest of Fun", new FieldPoint(-21036, 69256, -817), ChocoboAccess: true),
        new("Forest of Solitude", new FieldPoint(17684, 22254, -828), ChocoboAccess: true),
        new("Seaside Station", new FieldPoint(48398, -2170, -489), 1600, 3900),
        new("Great Salt Lake", new FieldPoint(50070, -1788, -317), 1600)
    };
    private static readonly Entrance[] CarEntrances =
    {
        new("Missile Base", new FieldPoint(-71705, -14593, -340), 455, 490),
        new("Deling City", new FieldPoint(-61426, -30934, -893), 455, 490),
        new("Esthar City", new FieldPoint(56875, 10305, -400), 1750, 3900),
        new("Balamb", new FieldPoint(12855, -26796, -304), 40, 41)
    };
    private static readonly Entrance[] GardenEntrances =
    {
        // Garden docking triggers in the water before the bridge deck.
        new("Fishermans Horizon", new FieldPoint(20480, -3600, 0), 636, 3900)
    };
    private static readonly Entrance[] RagnarokEntrances =
    {
        new("Fishermans Horizon", new FieldPoint(20480, -2560, -50), 636, 3900),
        new("Deep Sea Research Center", new FieldPoint(-118784, 86016, -368)),
        new("Esthar Airstation", new FieldPoint(54777, 5631, -1349), 1750, 3900),
        new("Cactuar Island", new FieldPoint(55209, 59511, -414), RequiresWarp: false),
        new("Sorceress Memorial landing", new FieldPoint(79552, 12864, -325), 3167, 3900, RequiresWarp: false),
        new("Edea's House landing", EdeaHouseRagnarokLanding, 3167, 3900, RequiresWarp: false),
        new("Island Closest to Heaven landing", new FieldPoint(103488, -53184, -433), 3167, RequiresWarp: false),
        new("Island Closest to Hell landing", new FieldPoint(-104256, -3264, -490), 3167, RequiresWarp: false),
        new("Grandidi Forest landing", GrandidiLanding, 3167, RequiresWarp: false),
        new("Kashkabald Desert landing, press Confirm to disembark", new FieldPoint(36672, 53056, -335), 4000, RequiresWarp: false),
        new("Obel Lake landing, press Confirm to disembark", ObelLakeLanding, 3167, 3900, RequiresWarp: false),
        new("Basics Forest landing, press Confirm to disembark", BasicsForestRagnarokLanding, 3167, RequiresWarp: false),
        new("Forest of Solitude landing, press Confirm to disembark", SolitudeRagnarokLanding, 3167, RequiresWarp: false),
        new("Forest of Fun landing, press Confirm to disembark", FunForestRagnarokLanding, 3167, RequiresWarp: false),
        new("Enclosed Forest landing, press Confirm to disembark", EnclosedForestRagnarokLanding, 3167, RequiresWarp: false),
        new("Roaming Forest landing, press Confirm to disembark", RoamingForestRagnarokLanding, 3167, RequiresWarp: false),
        new("Dollet landing, press Confirm to disembark", DolletRagnarokLanding, 3167, 3900, RequiresWarp: false),
        new("Timber landing, press Confirm to disembark", TimberRagnarokLanding, 3167, 3900, RequiresWarp: false)
    };
    private static readonly (string Name, FieldPoint Point, int FirstStory)[] WalkingLandmarks =
    {
        ("East Academy Station", new FieldPoint(-28080, -23901, -759), 0),
        ("Dollet Station", new FieldPoint(-20474, -42712, -555), 0),
        ("Obel Lake shore", new FieldPoint(-24270, -12940, -890), 0),
        ("Hasberry Plains forest", new FieldPoint(-26759, -44581, -781), 0),
        ("Esthar south road", new FieldPoint(56832, 12800, -400), 1750),
        ("Esthar road bend", new FieldPoint(56704, 15744, -400), 1750),
        ("Blue tower on the Esthar road", new FieldPoint(62336, 12800, -400), 1750),
        ("Road out of Esthar", new FieldPoint(64128, 5504, -400), 1750),
        ("Grandidi Forest", new FieldPoint(103936, -21440, -1709), 3167)
    };

    private readonly GuestMemory memory;
    private readonly byte[] position = new byte[12];
    private readonly byte[] matrix = new byte[18];
    private readonly byte[] translation = new byte[12];
    private readonly byte[] worldActor = new byte[(int)WorldActorSize];

    private readonly Lazy<WorldArchive> archive;

    internal WorldReader(GuestMemory memory, string root = null, Action<string> log = null)
    {
        this.memory = memory;
        archive = new Lazy<WorldArchive>(() => WorldArchive.Open(root, log));
    }

    private bool IsPlayable(out uint vehicle)
    {
        vehicle = 0;
        return memory.Word(0x01CD8FC6, out ushort mode) && mode == 2 &&
            memory.Dword(GameContext, out uint context) && context != 0 &&
            memory.Dword(context + 0xB40, out uint loop) && loop == WorldLoop &&
            // The world loop keeps running through the exit fade. Movement has
            // already stopped, so end guidance before the crossing times out.
            memory.Dword(LeavingWorld, out uint leaving) && leaving == 0 &&
            memory.Byte(0x00C75CF8, out byte display) && display < 3 &&
            memory.Dword(0x02036AE0, out uint pause) && pause == 0 &&
            memory.Byte(0x02036B70, out byte docking) && docking == 0 &&
            memory.Dword(Vehicle, out vehicle) && (vehicle < 10 || vehicle is 32 or 33 or 48 or 49 or 50 or 128 or 132);
    }

    internal bool TryRead(out FieldSnapshot frame, int trackedBeacon = -1)
    {
        frame = null;
        if (!IsPlayable(out uint vehicle) || !memory.Read(Position, position, position.Length)) return false;
        bool driving = vehicle is 32 or 33 or 132;
        bool ridingChocobo = vehicle == 49;
        bool piloting = vehicle is 48 or 50;
        FieldPoint player = ReadPoint(position);
        // The camera only controls nearby sounds. The current state and
        // terrain, including static destinations beyond the stream, control travel.
        if (!memory.Read(CameraMatrix, matrix, matrix.Length) ||
            !memory.Read(CameraTranslation, translation, translation.Length) ||
            // RT interpolates between the two views while the game still accepts movement.
            !memory.Word(0x01CA92E4, out ushort zoom) || zoom is < 640 or > 1024 ||
            !memory.Word(driving || piloting ? VehicleHeading : WorldHeading, out ushort yaw) || yaw > 4095) return false;

        WorldTerrain terrain = WorldTerrain.Read(memory, vehicle, archive.Value);
        if (terrain == null || !terrain.IsResident(player) || !terrain.TryPlayerGround(player, out FieldPoint ground))
            return false;
        // On a 2048-unit block boundary the camera translation can still refer
        // to the previous block. Suppress spatial cues for that sample only.
        bool cameraReady = Visible(player, player, zoom);

        var targets = new List<FieldTarget>();
        if (!memory.Word(WorldStory, out ushort story) || vehicle == 33 && story != 40) return false;
        Entrance[] entrances = vehicle switch
        {
            32 or 33 or 132 => CarEntrances,
            48 => memory.Byte(GardenDockGate, out byte gateFlags) && (gateFlags & 1) == 0
                ? GardenEntrances : Array.Empty<Entrance>(),
            50 => RagnarokEntrances,
            _ => Entrances
        };
        int entranceIds = vehicle switch { 32 or 33 or 132 => 680, 48 => 700, 50 => 710, _ => 600 };
        bool onFoot = vehicle < 10 || vehicle == 128;
        FieldPoint? parkedGarden = onFoot
            ? ReadParkedVehicle(GardenSlot, 64, 65, terrain) ??
              ReadParkedVehicle(AlternateGardenSlot, 64, 65, terrain)
            : null;
        FieldPoint? parkedRagnarok = onFoot || ridingChocobo
            ? ReadParkedVehicle(RagnarokSlot, 1, 1, terrain)
            : null;
        FieldTarget continuedBeacon = null;
        for (int index = 0; index < entrances.Length; index++)
        {
            var (name, location, firstStory, endStory, approach, supportsChocobo, requiresWarp) = entrances[index];
            if (ridingChocobo && !supportsChocobo || story < firstStory || story >= endStory ||
                !terrain.TryGround(location, out FieldPoint gate, out bool entrance) || requiresWarp && !entrance ||
                Math.Abs(gate.Z - location.Z) > 32) continue;
            int id = entranceIds + index;
            FieldPoint? approachShip = parkedRagnarok;
            bool trackingLanding = onFoot && id == trackedBeacon &&
                (name is "Dollet" or "Timber" || ForestLanding(name).HasValue);
            if (trackingLanding && approachShip == null)
                approachShip = ReadParkedVehicle(RagnarokSlot, 1, 1, terrain, requireDrawn: false);
            // The platform approaches the entrance beside the parked train.
            FieldPoint? routeVia = null;
            if (approach is FieldPoint waypoint && player.X > gate.X && player.Y < waypoint.Y - 45 &&
                terrain.TryGround(waypoint, out FieldPoint walkable, out _) && Math.Abs(walkable.Z - waypoint.Z) < 32)
                routeVia = walkable;
            // Stay on the east side of the parked Garden until the path opens toward the house.
            if (name == "Edea's House" && parkedGarden is FieldPoint parked &&
                parked.PlanarDistance(EdeaHouseLanding) <= 128 && player.X > parked.X && player.Y < EdeaHousePath.Y - 128 &&
                terrain.TryGround(EdeaHousePath, out FieldPoint path, out _) && Math.Abs(path.Z - EdeaHousePath.Z) < 32)
                routeVia = path;
            if (name == "Edea's House" && ApproachAroundRagnarok(player, parkedRagnarok) is FieldPoint beach &&
                terrain.TryGround(beach, out FieldPoint shore, out _) && Math.Abs(shore.Z - beach.Z) < 32)
                routeVia = shore;
            if (name == "Centra Ruins" && parkedRagnarok is FieldPoint ship &&
                ship.PlanarDistance(CentraRuinsLanding) <= 240 && player.PlanarDistance(ship) <= 2400 &&
                player.X > ship.X && player.Y < 54940)
            {
                // The Ragnarok blocks the direct approach from its eastern ramp.
                FieldPoint aroundShip = player.X < 6760 ? CentraRuinsEastApproach : CentraRuinsNorthApproach;
                if (terrain.TryGround(aroundShip, out FieldPoint approachGround, out _) &&
                    Math.Abs(approachGround.Z - aroundShip.Z) < 32)
                    routeVia = approachGround;
            }
            var destination = vehicle == 50 ? new FieldPoint(gate.X, gate.Y, player.Z) : gate;
            FieldPoint[] waypoints = !onFoot ? null : name switch
            {
                "Balamb" => BalambTownWaypoints(player, parkedRagnarok),
                "Dollet" => DolletTownWaypoints(player, approachShip),
                "Timber" => TimberTownWaypoints(player, approachShip),
                _ => ForestEntranceWaypoints(name, player, approachShip)
            };
            targets.Add(new FieldTarget(id, name, CueKind.Exit,
                new MeshLocation(destination, -1), 96, routeVia, waypoints) { CuePoint = gate });
        }

        if (vehicle == 48 && story >= 750)
        {
            AddGardenLanding(730, "Balamb shore, press Confirm to disembark", BalambShore, BalambSeaApproach);
            AddGardenLanding(731, "Trabia shore, press Confirm to disembark", TrabiaShore, TrabiaSeaApproach);
            AddGardenLanding(732, "Trabia Garden landing, press Confirm to disembark", TrabiaGardenLanding);
            AddGardenLanding(733, "Shumi eastern beach", ShumiEasternBeach, ShumiSeaApproach);
            AddGardenLanding(734, "Shumi Village landing, press Confirm to disembark", ShumiVillageLanding);
            AddGardenLanding(735, "Basics Forest landing, press Confirm to disembark", new FieldPoint(11872, -63904, -665));
            AddGardenLanding(736, "Roaming Forest landing, press Confirm to disembark", new FieldPoint(51616, -63904, -813));
            AddGardenLanding(737, "Forest of Solitude landing, press Confirm to disembark", new FieldPoint(14368, 23136, -452));
            AddGardenLanding(738, "Forest of Fun landing, press Confirm to disembark", new FieldPoint(-21344, 69280, -448));
            AddGardenLanding(739, "Enclosed Forest landing, press Confirm to disembark", new FieldPoint(45088, 70688, -200));
            if (story is >= 900 and < 3900)
                AddGardenLanding(740, "Edea's House landing, press Confirm to disembark", EdeaHouseLanding);
            if (story < 3900)
                AddGardenLanding(741, "Timber shore, press Confirm to disembark", TimberShore, TimberSeaApproach);
        }

        for (int index = 0; onFoot && index < WalkingLandmarks.Length; index++)
        {
            var (name, location, firstStory) = WalkingLandmarks[index];
            if (story < firstStory || !terrain.TryGround(location, out FieldPoint groundPoint, out _) ||
                Math.Abs(groundPoint.Z - location.Z) > 32) continue;
            FieldPoint[] waypoints = name switch
            {
                "Grandidi Forest" => GrandidiForestWaypoints(player, parkedRagnarok),
                "Obel Lake shore" => ObelLakeWaypoints(player, parkedRagnarok),
                _ => null
            };
            targets.Add(new FieldTarget(648 + index, name, CueKind.Object, new MeshLocation(groundPoint, -1), 96,
                waypoints: waypoints));
        }
        if (onFoot)
        {
            if (ReadJumboCactuar(player, terrain, zoom) is FieldTarget cactuar) targets.Add(cactuar);
            if (story is >= 3900 and < 5000)
                AddTimeCompressionPortals(targets, terrain);
            if (parkedRagnarok is FieldPoint ship)
                targets.Add(RagnarokTarget(player, ship, terrain));
            else if (trackedBeacon == RagnarokTargetId &&
                     ReadParkedVehicle(RagnarokSlot, 1, 1, terrain, requireDrawn: false) is FieldPoint trackedShip &&
                     CanGuideDolletBoarding(player, trackedShip))
                continuedBeacon = RagnarokTarget(player, trackedShip, terrain);
            if (parkedGarden is FieldPoint garden)
                targets.Add(new FieldTarget(662, "Balamb Garden", CueKind.Object, new MeshLocation(garden, -1), 150));
        }
        else if (parkedRagnarok is FieldPoint airship)
        {
            targets.Add(new FieldTarget(RagnarokTargetId, "Ragnarok, dismount to board", CueKind.Object, new MeshLocation(airship, -1), 192,
                stopAtInteractionRange: true));
        }
        if (vehicle == 50 && story is >= 3790 and < 3900 &&
            player.PlanarDistance(new FieldPoint(86016, 26624, -1200)) <= 16000 &&
            ReadMovingDestination(91, terrain) is FieldPoint pandora)
        {
            var approach = new FieldPoint(pandora.X, pandora.Y, player.Z);
            targets.Add(new FieldTarget(720, "Lunatic Pandora", CueKind.Exit, new MeshLocation(approach, -1), 3000)
                { CuePoint = pandora });
        }
        if (vehicle == 48)
        {
            // The native world scripts trigger the battle near entity 79 and the ship visit when facing entity 88.
            var (type, label, id) = story switch
            {
                >= 800 and < 850 => (79, "Galbadia Garden", 721),
                >= 1350 and < 1550 => (88, "White SeeD ship", 722),
                _ => (0, null, 0)
            };
            if (label != null && ReadMovingDestination((byte)type, terrain) is FieldPoint destination &&
                terrain.TryGround(destination, out FieldPoint approach, out _))
                // The Garden can board the ship before reaching the ordinary world-map cue radius.
                targets.Add(new FieldTarget(id, label, CueKind.Exit, new MeshLocation(approach, -1),
                    type == 79 ? 3000 : 150, stopAtInteractionRange: type == 79, proximityRadius: type == 88 ? 2304 : 0)
                    { CuePoint = destination });
        }

        foreach (FieldTarget target in targets)
            target.InWorldCamera = cameraReady && Visible(player, target.CuePoint ?? target.Location.Position, zoom);

        if (!IsPlayable(out uint currentVehicle) || currentVehicle != vehicle || !memory.Read(Position, position, position.Length) ||
            player.PlanarDistance(ReadPoint(position)) > 128 ||
            !memory.Word(WorldStory, out ushort currentStory) || story != currentStory) return false;
        frame = new FieldSnapshot
        {
            Id = -2,
            StoryProgress = story,
            OnFoot = onFoot,
            ExamCar = vehicle == 33,
            Name = "world map",
            Player = new MeshLocation(ground, -1),
            Targets = targets,
            ContinuedBeacon = continuedBeacon,
            Terrain = terrain,
            WorldYaw = yaw
        };
        return true;

        void AddGardenLanding(int id, string label, FieldPoint landing, FieldPoint? seaApproach = null)
        {
            if (!terrain.TryGardenLanding(landing, out FieldPoint shore)) return;
            // Come in from the low edge of the shore while the Garden is over water.
            FieldPoint? approach = null;
            if (ground.Z >= -16 && seaApproach is FieldPoint entry &&
                terrain.TryGround(entry, out FieldPoint shallows, out _) && Math.Abs(shallows.Z) <= 32)
                approach = shallows;
            targets.Add(new FieldTarget(id, label, CueKind.Object,
                new MeshLocation(shore, -1), 48, approach));
        }
    }

    internal static FieldPoint[] GrandidiForestWaypoints(FieldPoint player, FieldPoint? parkedRagnarok)
    {
        if (parkedRagnarok is not FieldPoint ship || ship.PlanarDistance(GrandidiLanding) > 128 ||
            player.PlanarDistance(ship) > 1250 || player.Y < -20740)
            return null;

        // Clear the west side of the Ragnarok before walking south into the forest.
        return player.Y > -20400 && player.X > 103570 ? GrandidiForestPath : GrandidiForestPath[1..];
    }

    internal static FieldPoint[] BalambTownWaypoints(FieldPoint player, FieldPoint? parkedRagnarok)
    {
        if (parkedRagnarok is not FieldPoint ship || ship.PlanarDistance(BalambRagnarokLanding) > 96)
            return null;

        double east = player.X - ship.X;
        double north = player.Y - ship.Y;
        if (east is < -600 or > 1100 || north is < -1000 or > 780) return null;

        // The shore pinches behind the landed ship. From there the walkable town route
        // clears its eastern side before crossing the slope to the south.
        if (north <= -660) return east >= -450 ? BalambTownPath[4..] : null;
        if (east >= 670 && north <= 180) return BalambTownPath[3..];
        if (east >= 440 && north > 180) return BalambTownPath[2..];
        if (north >= 440) return BalambTownPath[1..];
        return north > 0 && east >= -210 ? BalambTownPath : null;
    }

    private static bool NearDolletLanding(FieldPoint player, FieldPoint? parkedRagnarok) =>
        parkedRagnarok is FieldPoint ship && ship.PlanarDistance(DolletRagnarokLanding) <= 112 &&
        player.PlanarDistance(ship) <= 2250;

    private static FieldPoint[] DolletTownWaypoints(FieldPoint player, FieldPoint? parkedRagnarok)
    {
        if (!NearDolletLanding(player, parkedRagnarok) || player.Y >= -40180 || player.X >= -15996)
            return null;

        // Clear the hull on the south side before turning onto the road into town.
        if (player.X < -16600 && player.Y > -40728) return DolletTownPath;
        if (player.X < -16360) return DolletTownPath[1..];
        return player.Y < -40416 || player.X < -16125 ? DolletTownPath[2..] : null;
    }

    private static bool NearTimberLanding(FieldPoint player, FieldPoint? parkedRagnarok) =>
        parkedRagnarok is FieldPoint ship && ship.PlanarDistance(TimberRagnarokLanding) <= 112 &&
        player.PlanarDistance(ship) <= 2250;

    private static FieldPoint[] TimberTownWaypoints(FieldPoint player, FieldPoint? parkedRagnarok)
    {
        if (!NearTimberLanding(player, parkedRagnarok) || player.X <= -21120 || player.Y >= -7700)
            return null;

        // The eastern disembark point must clear the parked hull before heading northwest into town.
        return player.Y < -7904 ? TimberTownPath : TimberTownPath[1..];
    }

    internal static FieldPoint[] ObelLakeWaypoints(FieldPoint player, FieldPoint? parkedRagnarok)
    {
        if (parkedRagnarok is not FieldPoint ship || ship.PlanarDistance(ObelLakeLanding) > 192 ||
            player.PlanarDistance(ship) > 1500 || player.Y < -12490 || player.X <= -24220)
            return null;

        // Walk west around the parked Ragnarok before turning toward the lake shore.
        return player.X > -24000 ? ObelLakeShorePath : ObelLakeShorePath[1..];
    }

    internal static FieldPoint[] ForestEntranceWaypoints(string name, FieldPoint player, FieldPoint? parkedRagnarok)
    {
        if (parkedRagnarok is not FieldPoint ship || !NearKnownForestLanding(name, player, ship)) return null;

        // Use the sides of the landing areas that clear the parked ship's collision body.
        switch (name)
        {
            case "Basics Forest" when player.Y < ship.Y - 240 && player.X < 10760:
                return player.X < 10368 && player.Y > -64016 ? BasicsForestPath : BasicsForestPath[1..];
            case "Forest of Fun" when player.Y > ship.Y + 255:
                if (player.X > -20352 && player.Y < 70720) return FunForestPath;
                if (player.X > -20632) return FunForestPath[1..];
                return player.Y > 70184 ? FunForestPath[2..] : null;
            case "Enclosed Forest" when player.Y < ship.Y - 230 && player.X < 43024:
                return player.X < 42512 ? EnclosedForestPath : EnclosedForestPath[1..];
            case "Roaming Forest" when player.Y < ship.Y - 150 && player.X < 51720:
                if (player.X < 51104 && player.Y > -65496) return RoamingForestPath;
                if (player.X < 51104) return RoamingForestPath[1..];
                return player.X < 51400 ? RoamingForestPath[2..] : RoamingForestPath[3..];
            default:
                return null;
        }
    }

    private static FieldPoint? ForestLanding(string name) => name switch
    {
        "Basics Forest" => BasicsForestRagnarokLanding,
        "Forest of Solitude" => SolitudeRagnarokLanding,
        "Forest of Fun" => FunForestRagnarokLanding,
        "Enclosed Forest" => EnclosedForestRagnarokLanding,
        "Roaming Forest" => RoamingForestRagnarokLanding,
        _ => null
    };

    internal static bool NearKnownForestLanding(string name, FieldPoint player, FieldPoint? parkedRagnarok) =>
        parkedRagnarok is FieldPoint ship && ForestLanding(name) is FieldPoint landing &&
        ship.PlanarDistance(landing) <= 192 && player.PlanarDistance(ship) <= 2200;

    internal static FieldPoint? ApproachAroundRagnarok(FieldPoint player, FieldPoint? parkedRagnarok)
    {
        if (parkedRagnarok is not FieldPoint ship || ship.PlanarDistance(EdeaHouseRagnarokLanding) > 240 ||
            player.PlanarDistance(ship) > 2400 || player.X <= ship.X || player.Y >= 69760)
            return null;

        // The walkable route passes east of the landed ship and turns along the beach.
        if (player.Y >= 69472) return EdeaHouseSouthernPath;
        if (player.Y >= 69300) return EdeaHouseBeachTurn;
        return player.X >= -26608 ? EdeaHouseBeach : EdeaHouseEasternPath;
    }

    private static bool CanGuideDolletBoarding(FieldPoint player, FieldPoint ship) =>
        ship.PlanarDistance(DolletRagnarokLanding) <= 112 && player.PlanarDistance(ship) <= 2400 &&
        player.X >= ship.X;

    private static FieldTarget RagnarokTarget(FieldPoint player, FieldPoint ship, WorldTerrain terrain)
    {
        FieldPoint destination = ship;
        FieldPoint? approach = null;
        double interactionDistance = 150;
        if (ship.PlanarDistance(CentraRuinsLanding) <= 96 && player.PlanarDistance(ship) <= 2400 &&
            player.X >= ship.X && player.Y >= 54304 &&
            terrain.TryGround(CentraRagnarokBoardingPoint, out FieldPoint boarding, out _) &&
            Math.Abs(boarding.Z - CentraRagnarokBoardingPoint.Z) < 32)
        {
            destination = boarding;
            interactionDistance = 48;
            // The return trail follows the eastern side before turning toward the boarding point.
            if (player.Y > 54580)
            {
                FieldPoint corner = player.Y > 54710 && player.X < 6750 ? CentraRagnarokNorthTurn : CentraRuinsEastApproach;
                if (terrain.TryGround(corner, out FieldPoint path, out _) && Math.Abs(path.Z - corner.Z) < 32)
                    approach = path;
            }
        }
        else if (ship.PlanarDistance(BalambRagnarokLanding) <= 96 && player.PlanarDistance(ship) <= 2400 &&
                 player.X < ship.X + 80)
        {
            // The west side of this landing is blocked by the ship. The south slope reaches the boarding side.
            FieldPoint corner = player.Y > -27530 ? BalambRagnarokSouthApproach : BalambRagnarokEastApproach;
            if (terrain.TryGround(corner, out FieldPoint path, out _) && Math.Abs(path.Z - corner.Z) < 32)
                approach = path;
        }
        else if (CanGuideDolletBoarding(player, ship) &&
                 terrain.TryGround(DolletRagnarokBoardingPoint, out FieldPoint dolletBoarding, out _) &&
                 Math.Abs(dolletBoarding.Z - DolletRagnarokBoardingPoint.Z) < 32)
        {
            destination = dolletBoarding;
            interactionDistance = 56;
            // The road east of the ship reaches its boarding side from the south.
            if (player.Y > -40192 && terrain.TryGround(DolletRagnarokSouthApproach, out FieldPoint path, out _) &&
                Math.Abs(path.Z - DolletRagnarokSouthApproach.Z) < 32)
                approach = path;
            return new FieldTarget(RagnarokTargetId, "Ragnarok boarding point", CueKind.Object,
                new MeshLocation(destination, -1), interactionDistance, approach);
        }
        return new FieldTarget(RagnarokTargetId, "Ragnarok", CueKind.Object,
            new MeshLocation(destination, -1), interactionDistance, approach);
    }

    private FieldPoint? ReadParkedVehicle(uint slotAddress, byte firstType, byte lastType,
        WorldTerrain terrain, bool requireDrawn = true)
    {
        if (!memory.Dword(slotAddress, out uint slot) || !TryReadWorldActorCount(out uint count) || slot >= count ||
            !TryReadWorldActor(WorldActors + slot * WorldActorSize, firstType, lastType,
                out FieldPoint actor, requireDrawn) ||
            !terrain.IsResident(actor) || !terrain.TryGround(actor, out FieldPoint ground, out _) || Math.Abs(ground.Z - actor.Z) >= 200 ||
            !memory.Dword(slotAddress, out uint liveSlot) || liveSlot != slot)
            return null;
        return ground;
    }

    private void AddTimeCompressionPortals(List<FieldTarget> targets, WorldTerrain terrain)
    {
        // The native world script spawns four portal actors. Their field warp requires contact on foot.
        if (!TryReadWorldActorCount(out uint count)) return;
        for (uint slot = 0; slot < count; slot++)
        {
            uint address = WorldActors + slot * WorldActorSize;
            if (!TryReadWorldActor(address, TimeCompressionPortal, TimeCompressionPortal, out FieldPoint portal) ||
                !terrain.IsResident(portal) || !terrain.TryGround(portal, out FieldPoint approach, out _)) continue;

            targets.Add(new FieldTarget(800 + (int)slot, "Time compression portal", CueKind.Exit,
                new MeshLocation(approach, -1), 96));
        }
    }

    private FieldPoint? ReadMovingDestination(byte type, WorldTerrain terrain)
    {
        if (!TryReadWorldActorCount(out uint count))
            return null;
        for (uint slot = 0; slot < count; slot++)
        {
            uint address = WorldActors + slot * WorldActorSize;
            if (TryReadWorldActor(address, type, type, out FieldPoint point) &&
                terrain.IsResident(point))
                return point;
        }
        return null;
    }

    private bool TryReadWorldActorCount(out uint count) =>
        memory.Dword(WorldActorCount, out count) && count <= 128;

    private bool TryReadWorldActor(uint address, byte firstType, byte lastType, out FieldPoint point, bool requireDrawn = true)
    {
        point = default;
        if (!memory.Read(address, worldActor, worldActor.Length) || worldActor[0x10] < firstType ||
            worldActor[0x10] > lastType || worldActor[0x13] != 1 || requireDrawn && worldActor[0x24] != 1)
            return false;
        // World actor records store X, elevation and the negative world-map Y.
        point = new FieldPoint(BitConverter.ToInt32(worldActor, 0),
            -(double)BitConverter.ToInt32(worldActor, 8), BitConverter.ToInt32(worldActor, 4));
        return true;
    }

    private FieldTarget ReadJumboCactuar(FieldPoint player, WorldTerrain terrain, double zoom)
    {
        // The world renderer draws sprite 0x5e during phases two and three.
        // Its culling flags and the world camera have to agree before it is selectable.
        if (!memory.Dword(CactuarPhase, out uint phase) || phase is not (2 or 3) ||
            !memory.Dword(CactuarSlot, out uint slot) ||
            !TryReadWorldActorCount(out uint count) || slot >= count)
            return null;
        uint address = WorldActors + slot * WorldActorSize;
        if (!TryReadWorldActor(address, 0x5e, 0x5e, out FieldPoint sprite) || worldActor[0x12] != 0xff)
            return null;
        if (player.PlanarDistance(sprite) > 10240 || !Visible(player, sprite, zoom) ||
            !terrain.IsResident(sprite) || !terrain.TryGround(sprite, out FieldPoint ground, out _) || Math.Abs(sprite.Z - ground.Z) > 32 ||
            !memory.Dword(CactuarSlot, out uint liveSlot) || liveSlot != slot ||
            !memory.Dword(CactuarPhase, out uint livePhase) || livePhase is not (2 or 3) ||
            !memory.Byte(address + 0x24, out byte stillDrawn) || stillDrawn != 1)
            return null;

        return new FieldTarget(660, "Jumbo Cactuar", CueKind.Person, new MeshLocation(ground, -1), 160);
    }

    private bool Visible(FieldPoint player, FieldPoint point, double zoom)
    {
        // World rendering translates the tile coordinates before applying the
        // GTE matrix. Its horizontal map coordinate is reversed in GTE space.
        double x = point.X - player.X + ((int)player.X + 0x60000 & 2047) + BitConverter.ToInt32(translation, 0);
        double y = point.Z + BitConverter.ToInt32(translation, 4);
        double z = -(point.Y - player.Y + ((int)player.Y + 0x48000 & 2047)) + BitConverter.ToInt32(translation, 8);
        double depth = Transform(12);
        if (depth <= 32) return false;
        double screenX = 160 + Transform(0) * zoom / depth;
        double screenY = 112 + Transform(6) * zoom / depth;
        return screenX is >= 0 and <= 320 && screenY is >= 0 and <= 224;

        double Transform(int at) => (BitConverter.ToInt16(matrix, at) * x +
            BitConverter.ToInt16(matrix, at + 2) * y + BitConverter.ToInt16(matrix, at + 4) * z) / 4096;
    }

    private static FieldPoint ReadPoint(byte[] data) => new(BitConverter.ToInt32(data, 0),
        BitConverter.ToInt32(data, 4), BitConverter.ToInt32(data, 8));

    private readonly record struct Entrance(string Name, FieldPoint Point, int FirstStory = 0,
        int EndStory = 65536, FieldPoint? Approach = null, bool ChocoboAccess = false, bool RequiresWarp = true);
}
