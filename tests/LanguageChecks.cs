using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;
using Ff8.Accessibility.Navigation;
using Ff8.Launcher.Accessibility;

internal static class LanguageChecks
{
    private sealed class Sink : ISpeechOutput
    {
        internal string Last;
        internal bool Interrupt, Accept = true;
        public bool Speak(string text, bool interrupt)
        {
            Last = text;
            Interrupt = interrupt;
            return Accept;
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        var sink = new Sink();
        var catalog = new SpeechCatalog(sink, _ => {}, "en", 0);
        check(catalog.Translate("Story") == "Story" && !catalog.Describe("room136_001"),
            "English keeps recorded audio and original speech");
        check(SpeechCatalog.ConfigLanguage("resolution 1920\nlanguage\t\tJP\r\n") == "ja" &&
            SpeechCatalog.ConfigLanguage("language FR") == "fr" &&
            SpeechCatalog.ConfigLanguage("language XYZ") == "en", "Read game language with bounded fallback");
        string[] ids = null;
        for (int i = 2; i < SpeechCatalog.Codes.Length; ++i)
        {
            catalog.Select(i);
            string lang = SpeechCatalog.Codes[i];
            check(new[]{"Your hand", "Opponent's hand", "Cards on the board", "Face-down cards",
                "You played it", "Your opponent played it", "You control it", "Your opponent controls it"}
                .All(label => !catalog.Translate(label + ".").Contains(label)),
                lang + " distinguishes hands, placement and current control");
            check(new[]{"Regions","Gunblade timing tone","Forest, Coast","Beach, Coast",
                "Press R1 or RB on the tone during Squall’s normal attack"}.All(label => catalog.Translate(label) != label),
                lang + " gunblade timing and region phrases");
            check(new[]{"SeeD rank", "Change into your SeeD uniform at the bed",
                "Press Confirm and choose Get changed"}.All(key => catalog.Translate(key) != key),
                lang + " graduation and rank prompts");
            check(new[] { "Walk down", "Jumping right", "Run left", "Landed right", "Run right",
                    "Jumping left", "Landed left", "Keep right", "You", "upper left", "Limit Break",
                    "No entries", "Cancel", "Confirm" }.All(key => !string.IsNullOrWhiteSpace(catalog.Translate(key)) &&
                        catalog.Translate(key) != key),
                lang + " evacuation and Limit Break prompts");
            using var stream = typeof(SpeechCatalog).Assembly.GetManifestResourceStream("Whispers." + lang + ".json");
            var table = JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,string>>>(stream);
            foreach (string prompt in new[] { "Empty party slot", "Use Up or Down to select a character",
                "Use Left or Right to choose, then Confirm to open", "Remove junctions", "Auto junction",
                "Remove magic junctions", "Remove all junctions" })
            {
                string message = "Squall. " + prompt + ".";
                check(catalog.Translate(message) == catalog.Translate("Squall") + ". " + table["speech"][prompt] + ".",
                    lang + " Junction prompt: " + prompt);
            }
            var current = table["descriptions"].Keys.OrderBy(s => s).ToArray();
            ids ??= current;
            check(current.Length == 399 && ids.SequenceEqual(current) &&
                current.All(id => !string.IsNullOrWhiteSpace(catalog.Description(id))) &&
                table["speech"].All(p => !string.IsNullOrWhiteSpace(p.Key) && !string.IsNullOrWhiteSpace(p.Value)),
                lang + " full description set and nonempty speech labels");
            catalog.Speak("Navigation. Story. Fire Cavern. 12. “Story.”", true);
            check(sink.Interrupt && sink.Last.Contains(table["speech"]["Story"]) &&
                !sink.Last.Contains("Fire Cavern") && sink.Last.EndsWith("12. “Story.”") &&
                catalog.Translate("Speech language") != "Speech language", lang + " navigation and quoted dialogue");
            check(catalog.Translate("Reached Draw point. Press Confirm.").Contains(table["speech"]["Press Confirm"]) &&
                catalog.Translate("Reached Student. Press Confirm to talk.").Contains(table["speech"]["Press Confirm to talk"]),
                lang + " speaks object and conversation prompts");
            check(catalog.Translate("Selected: GFHP+10%") == table["speech"]["Selected"] + ": GFHP+10%" &&
                catalog.Translate("Scout behind the cars.") != "Scout behind the cars." &&
                catalog.Translate(ZoneAnnouncements.WaitHint(330,83)) != ZoneAnnouncements.WaitHint(330,83) &&
                catalog.Translate(ZoneAnnouncements.Departure(220,38)) != ZoneAnnouncements.Departure(220,38) &&
                catalog.Translate(ZoneAnnouncements.Departure(159,38)) != ZoneAnnouncements.Departure(159,38),
                lang + " selected ability, Central Square, standby and departure speech");
            check(catalog.Describe("battleIfrit_001") && !sink.Interrupt &&
                sink.Last == table["descriptions"]["battleIfrit_001"] &&
                !catalog.Describe("absent") && catalog.EnemyKey("Ifrid") == "Ifrit",
                lang + " queues matching description and rejects unknown cues");
            sink.Accept = false;
            check(!catalog.Describe("room136_001"), lang + " honors failed speech delivery");
            sink.Accept = true;
        }
        catalog.Select(0);
        check(!catalog.Translated && !catalog.Describe("room136_001"), "Follow game restores original recordings");
        check(new SpeechCatalog(sink, _ => {}, "fr", 0).Translate("Story") == "Histoire", "Automatic French speech");
        check(SpeechCatalog.Codes[6] == "ja" && SpeechCatalog.Codes[7] == "pl",
            "Polish appended without changing saved language indices");
        var fan = new SpeechCatalog(sink, _ => {}, "pl", 0);
        check(fan.Translate("Story") == "Fabuła" && fan.Translate("Fire Cavern") == "Jaskinia Ognia" &&
            fan.Translate("Junction") == "Łączność" && fan.Translate("Squall") == "Squall",
            "Polish mod speech follows patch terminology without translating Squall");
        check(fan.Translate("“Jesteś tutaj? Łączność.”") == "“Jesteś tutaj? Łączność.”" &&
            fan.Describe("room136_001") && sink.Last.Contains("ścieżka") && !sink.Interrupt,
            "Polish speech keeps native dialogue and queues the selected description");
        fan.Select(1);
        check(!fan.Translated && fan.EnemyKey("Ifryt") == "Ifrit" &&
            fan.EnemyKey("Skrzydlik") == "Bite Bug" && fan.EnemyKey("Rudawka") == "Red Bat" &&
            fan.EnemyKey("Bomba") == "Bomb" && fan.EnemyKey("Spadochroniarz") == "Paratrooper",
            "Polish enemy names select original English recordings when requested");
        var dir = Path.Combine(Path.GetTempPath(), "ff8-locale-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string archive = Path.Combine(dir, "main.zzz");
        try
        {
            check(!PolishPatch.Active(dir, "en"), "No archive falls back to retail font");
            void Fixture(string header, int count = 1, int offset = 42)
            {
                using var file = new BinaryWriter(File.Create(archive));
                var name = System.Text.Encoding.ASCII.GetBytes(@"data\lang-en\texts.txt");
                var payload = System.Text.Encoding.ASCII.GetBytes(header);
                file.Write(count);
                file.Write(name.Length);
                file.Write(name);
                file.Write((long)offset);
                file.Write(payload.Length);
                file.Write(payload);
            }
            const string demo = "NOWA GRA\r\nKontynuacja\r\nAutorzy";
            Fixture(demo);
            check(PolishPatch.Active(dir,"en") && !PolishPatch.Active(dir,"fr"),
                "Only the patched English language activates the Polish font");
            Fixture("NEW GAME\r\nContinue\r\nCREDITS");
            check(!PolishPatch.Active(dir, "en"), "Original title data stays English");
            Fixture(demo.Replace("GRA","ABC"));
            check(!PolishPatch.Active(dir, "en"), "Same-sized unrelated mod does not activate Polish");
            Fixture(demo, 2);
            check(!PolishPatch.Active(dir, "en"), "Reject overlapping archive index");
            Fixture(demo, 1, 700);
            check(!PolishPatch.Active(dir, "en"), "Reject truncated game archive");
            static string Cell(int index) => Ff8.Accessibility.Menus.MenuFrameReader.DecodeCell(index);
            string Decode(params int[] indices) => string.Concat(indices.Select(Cell));
            var original = Decode(0x84,0x7f,0xc8,0xda);
            Ff8.Accessibility.Menus.MenuFrameReader.PolishFont = true;
            check(Decode(0x5c,0x5d,0x6d,0x6e,0x6a,0x66,0x70,0x5b,0x5a,
                0x7f,0x71,0x81,0x84,0x76,0x80,0x77,0x72,0x73) == "ĄĆĘŁŃÓŚŹŻąćęłńóśźż",
                "All eighteen uppercase and lowercase Polish glyphs");
            check(Decode(0xc8,0xda,0xd6,0xdf)=="a jeGF z", "Polish compressed pairs including spaces");
            Ff8.Accessibility.Menus.MenuFrameReader.PolishFont = false;
            catalog.Select(7);
            check(Decode(0x84,0x7f,0xc8,0xda) == original && original == "úòinEC",
                "Speech-only Polish leaves the retail character table intact");
        }
        finally
        {
            Ff8.Accessibility.Menus.MenuFrameReader.PolishFont = false;
            if (File.Exists(archive)) File.Delete(archive);
            Directory.Delete(dir);
        }
    }
}
