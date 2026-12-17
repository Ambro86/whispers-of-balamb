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
            using var stream = typeof(SpeechCatalog).Assembly.GetManifestResourceStream("Whispers." + lang + ".json");
            var table = JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,string>>>(stream);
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
    }
}
