using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace Ff8.Accessibility.Navigation;

internal enum DescriptionKind { Movie, Room, Battle }

internal sealed record AudioPreferences
{
    public int SpeechLanguage { get; init; }
    public int Beacon { get; init; } = 100;
    public int Notifications { get; init; } = 100;
    public int People { get; init; } = 100;
    public int Objects { get; init; } = 100;
    public int Exits { get; init; } = 100;
    public int Narration { get; init; } = 100;
    public bool Descriptions { get; init; } = true;
    public bool Movies { get; init; } = true;
    public bool Rooms { get; init; } = true;
    public bool Battles { get; init; } = true;
    public bool GunbladeCue { get; init; } = true;

    internal double Level(CueKind kind) => kind switch
    {
        CueKind.Beacon => Beacon / 100.0,
        CueKind.Person => Notifications * People / 10000.0,
        CueKind.Object => Notifications * Objects / 10000.0,
        CueKind.Exit => Notifications * Exits / 10000.0,
        _ => Notifications / 100.0
    };

    internal bool CanPlay(DescriptionKind kind) => Descriptions && Narration > 0 &&
        (kind switch { DescriptionKind.Movie => Movies, DescriptionKind.Room => Rooms, _ => Battles });

    internal bool Valid => Beacon is >= 0 and <= 100 && Notifications is >= 0 and <= 100 &&
        People is >= 0 and <= 100 && Objects is >= 0 and <= 100 && Exits is >= 0 and <= 100 &&
        Narration is >= 0 and <= 200 && SpeechLanguage >= 0 && SpeechLanguage < SpeechCatalog.Codes.Length;
}

// Files live beside this mod, never inside a save, the Steam cloud or the game's config.
// Settings are global to the installation. History is stored separately for each category.
internal sealed class AccessibilityAudio
{
    private readonly string directory;
    private readonly Action<string> log;
    private AudioPreferences values;
    internal AudioPreferences Values => Volatile.Read(ref values);
    internal SpeechCatalog Speech { get; private set; }
    internal void AttachSpeech(SpeechCatalog speech)
    {
        Speech = speech;
        if (speech.Translated) LoadHistory();
    }
    private readonly Dictionary<DescriptionKind, HashSet<string>> heard = new();
    private readonly HashSet<string> unreadable = new();
    private const string Settings = "audio-settings.json";

    internal AccessibilityAudio(string directory, Action<string> log)
    {
        this.directory = directory;
        this.log = log;
        values = Load<AudioPreferences>(Settings, v => v.Valid);
        LoadHistory();
    }

    private void LoadHistory()
    {
        foreach (var category in new[] { DescriptionKind.Room, DescriptionKind.Battle })
            heard[category] = Load<HashSet<string>>(FileName(category), s => s.Count < 30000 && !s.Contains(null));
    }

    private T Load<T>(string file, Func<T, bool> valid) where T : class, new()
    {
        string path = Path.Combine(directory, file);
        try
        {
            if (!File.Exists(path)) return new T();
            if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException();
            T parsed = JsonSerializer.Deserialize<T>(File.ReadAllBytes(path));
            if (parsed == null || !valid(parsed)) throw new InvalidDataException();
            return parsed;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            unreadable.Add(file);
            log("Keeping unreadable accessibility file " + file + ". " + e.Message);
            return new T();
        }
    }

    private bool Save<T>(string file, T value)
    {
        string path = Path.Combine(directory, file);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(value));
            if (unreadable.Contains(file) && File.Exists(path))
                File.Copy(path, path + "." + Guid.NewGuid().ToString("N") + ".bak");
            File.Move(temp, path, true);
            unreadable.Remove(file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log("Could not save " + file + ". " + e.Message);
            try { File.Delete(temp); } catch (Exception) { }
            return false;
        }
    }

    internal bool Change(AudioPreferences next)
    {
        if (!next.Valid) return false;
        bool saved = Save(Settings, next);
        if (Speech != null && values.SpeechLanguage != next.SpeechLanguage)
        {
            string previous = Speech.Language;
            Speech.Select(next.SpeechLanguage);
            if (previous != Speech.Language)
            {
                roomsRevision++;
                battlesRevision++;
                LoadHistory();
            }
        }
        Volatile.Write(ref values, next);
        return saved;
    }

    private string FileName(DescriptionKind kind)
    {
        string prefix = kind switch
        {
            DescriptionKind.Room => "rooms-heard",
            DescriptionKind.Battle => "battles-heard",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        return prefix + (Speech?.Translated == true ? "." + Speech.Language : "") + ".json";
    }

    internal bool Heard(DescriptionKind kind, string id) =>
        heard.TryGetValue(kind, out var set) && set.Contains(id);

    internal int Count(DescriptionKind kind) => heard.TryGetValue(kind, out var set) ? set.Count : 0;
    internal int Revision(DescriptionKind kind) => kind == DescriptionKind.Room ? roomsRevision : battlesRevision;
    private int roomsRevision, battlesRevision;

    // The mixer reports completion to the worker. Never mark a clip merely for starting it.
    internal void Finished(DescriptionKind kind, string id, int revision)
    {
        if (Revision(kind) != revision || !heard.TryGetValue(kind, out var set) ||
            string.IsNullOrWhiteSpace(id) || !set.Add(id)) return;
        Save(FileName(kind), set);
    }

    internal bool Reset(DescriptionKind kind)
    {
        if (!heard.ContainsKey(kind)) return false;
        var empty = new HashSet<string>();
        if (!Save(FileName(kind), empty)) return false;
        heard[kind] = empty;
        if (kind == DescriptionKind.Room) roomsRevision++; else battlesRevision++;
        return true;
    }
}

