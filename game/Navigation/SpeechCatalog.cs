using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Navigation;

// Translate at the output boundary. Comparisons against the currently drawn
// game text, route identities and the original movie clock stay language neutral.
internal sealed class SpeechCatalog : ISpeechOutput
{
    internal static readonly string[] Codes = { "auto", "en", "fr", "it", "de", "es", "ja", "pl" };
    internal static readonly string[] Names = { "Game language", "English", "Français", "Italiano", "Deutsch", "Español", "日本語", "Polski" };
    private readonly ISpeechOutput output;
    private readonly Action<string> log;
    private readonly string game;
    private Dictionary<string,string> phrases, descriptions, enemies;
    private Dictionary<char,string[]> byFirst;
    internal string Language { get; private set; } = "en";
    internal bool Translated => Language != "en";

    internal static string ConfigLanguage(string config)
    {
        foreach (string line in config.Split('\n'))
        {
            string[] words = line.Split(new[]{' ', '\t', '=', '\r'}, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length != 2 || !words[0].Equals("language", StringComparison.OrdinalIgnoreCase)) continue;
            string value = words[1].ToLowerInvariant();
            return value == "jp" ? "ja" : Array.IndexOf(Codes, value) > 0 ? value : "en";
        }
        return "en";
    }

    internal static string ReadGameLanguage()
    {
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games", "FINAL FANTASY VIII Remastered", "config.txt");
            if (File.Exists(path) && new FileInfo(path).Length < 32768)
                return ConfigLanguage(File.ReadAllText(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return "en";
    }

    internal SpeechCatalog(ISpeechOutput output, Action<string> log, string game, int selection)
    {
        this.output = output;
        this.log = log;
        this.game = game;
        Select(selection);
    }

    internal void Select(int selection)
    {
        string language = selection > 0 && selection < Codes.Length ? Codes[selection] : game;
        if (language == Language) return;
        if (language != "en")
        {
            using var stream = typeof(SpeechCatalog).Assembly.GetManifestResourceStream("Whispers." + language + ".json");
            if (stream == null) { log("No speech catalog for " + language); return; }
            var data = JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,string>>>(stream);
            phrases = data["speech"];
            descriptions = data["descriptions"];
            enemies = data["enemies"];
            byFirst = phrases.Keys.Where(k => k.Length > 0).GroupBy(k=>k[0])
                .ToDictionary(g=>g.Key, g=>g.OrderByDescending(k=>k.Length).ToArray());
        }
        Language = language;
        log("Mod speech language " + language + ".");
    }

    internal string Description(string id) => Translated ? descriptions.GetValueOrDefault(id) : null;
    internal string EnemyKey(string label)
    {
        // Enemy identity follows the game's visible name even if the player
        // overrides speech and chooses, for example, the English recordings.
        if (game == "pl")
        {
            label = label switch
            {
                "Rudawka" => "Red Bat", "Skrzydlik" => "Bite Bug", "Bomba" => "Bomb",
                "Ifryt" => "Ifrit", "Spadochroniarz" => "Paratrooper", _ => label
            };
        }
        return label != null && enemies != null ? enemies.GetValueOrDefault(label, label) : label;
    }

    internal bool Describe(string id)
    {
        string text = Description(id);
        if (string.IsNullOrWhiteSpace(text)) return false;
        bool ok = output.Speak(text, false);
        if (ok) log("Prism accepted " + Language + " description " + id + ".");
        return ok;
    }

    public bool Speak(string text, bool interrupt) => output.Speak(Translate(text), interrupt);

    internal string Translate(string text)
    {
        if (!Translated || string.IsNullOrWhiteSpace(text)) return text;
        if (phrases.TryGetValue(text, out string exact)) return exact;
        // Never translate inside a reported line of game dialogue. Match entire
        // mod phrases, leaving names, values, input prompts and native text intact.
        var result = new StringBuilder(text.Length);
        bool boundary = true, quoted = false;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (c == '“') quoted = true;
            if (c == '”') quoted = false;
            if (!quoted && boundary && byFirst.TryGetValue(c, out var candidates))
            {
                string token = null;
                foreach (string key in candidates)
                {
                    int end = i + key.Length;
                    if (end > text.Length || end < text.Length && char.IsLetterOrDigit(text[end]) ||
                        !text.AsSpan(i,key.Length).SequenceEqual(key.AsSpan())) continue;
                    token = key;
                    break;
                }
                if (token != null)
                {
                    result.Append(phrases[token]);
                    i += token.Length;
                    boundary = true;
                    continue;
                }
            }
            boundary = char.IsPunctuation(c) || char.IsDigit(c) || char.IsWhiteSpace(c) && boundary;
            result.Append(c);
            i++;
        }
        return result.ToString();
    }
}
