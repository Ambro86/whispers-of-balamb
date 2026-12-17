using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Navigation;

// Passive observation of accepted speech. Menu speech never has to wait for a recording.
internal sealed class SpeechPriority : ISpeechOutput
{
    private readonly ISpeechOutput output;
    private long busyUntil;
    internal bool Busy => Environment.TickCount64 < busyUntil;
    internal SpeechPriority(ISpeechOutput output) => this.output = output;
    public bool Speak(string text, bool interrupt)
    {
        if (!output.Speak(text, interrupt)) return false;
        long tick = Environment.TickCount64;
        busyUntil = Math.Min(tick + 9000, (interrupt ? tick : Math.Max(tick, busyUntil)) +
            Math.Clamp(300 + text.Length * 43, 850, 6800));
        return true;
    }
}

internal sealed class AudioDescriptions
{
    private readonly DescriptionBank bank;
    private readonly DescriptionMixer mixer;
    private readonly AccessibilityAudio audio;
    private readonly GuestMemory memory;
    private readonly Action<string> log;
    private readonly byte[] camera = new byte[52];
    private readonly HashSet<string> bad = new();
    private string track, movie;
    private string language;
    private DescriptionClip[] cues;
    private DescriptionClip live;
    private Task<short[]> pending;
    private DescriptionKind category;
    private int next, revision, lastFrame = -1;
    private long lastProgress, settled, lastCameraRead;
    private bool started;
    internal bool InMovie => movie != null;
    internal AudioDescriptions(DescriptionBank bank, DescriptionMixer mixer, AccessibilityAudio audio,
        GuestMemory memory, Action<string> log)
    {
        this.bank = bank;
        this.mixer = mixer;
        this.audio = audio;
        this.memory = memory;
        this.log = log;
    }

    // The archive's F8P camera header and initial transform identify the actual
    // stream. The active bit can appear seconds before decoding. Use the native
    // 15 fps frame, never time spent loading, as the clock.
    private bool ReadMovie(long now, out int frame)
    {
        frame = 0;
        if (!memory.Byte(0x01d9cec9, out byte mask) || (mask & 2) == 0 ||
            !memory.Word(0x0204e2f0, out ushort current) ||
            !memory.Word(0x0204e2f2, out ushort end) || current == 0 || current > end) return false;
        if (movie == null || current < lastFrame || now - lastCameraRead >= 300)
        {
            if (!memory.Dword(0x00b8ee90, out uint state) || state < 0x00400000 ||
                !memory.Byte(state + 0xcc, out byte disc) || disc is < 1 or > 4 ||
                !memory.Read(0x0204e300, camera, camera.Length) || BitConverter.ToUInt32(camera) != 0x7f503846 ||
                BitConverter.ToUInt16(camera, 6) != end || !memory.Byte(0x01d9cec9, out mask) || (mask & 2) == 0)
                return false;
            string id = MovieIdentity.Read("movie." + disc + "." + Convert.ToHexString(SHA256.HashData(camera)), memory);
            if (id == null) return false;
            if (movie != id || current + 3 < lastFrame) Cancel();
            movie = id;
            lastCameraRead = now;
        }
        if (current != lastFrame) lastProgress = now;
        lastFrame = frame = current;
        return true;
    }

    internal void Tick(long now, bool focused, bool screenBusy, bool fieldLoop,
        int room, string enemy, bool prismBusy)
    {
        Complete();
        if (!focused || screenBusy)
        {
            if (live != null && !audio.Values.CanPlay(category)) Cancel();
            mixer.Pause(true);
            return;
        }
        if (MovieIdentity.ReadCredits(memory, out int creditsFrame))
        {
            if (movie != MovieIdentity.Credits || creditsFrame < lastFrame) Cancel();
            movie = MovieIdentity.Credits;
            if (creditsFrame != lastFrame) lastProgress = now;
            lastFrame = creditsFrame;
            Play(now, DescriptionKind.Movie, movie, creditsFrame * 1000 / 30, prismBusy || now - lastProgress > 220);
            return;
        }
        if (movie == MovieIdentity.Credits) Cancel();
        if (fieldLoop && ReadMovie(now, out int frame))
        {
            Play(now, DescriptionKind.Movie, movie, frame * 1000 / 15, prismBusy || now - lastProgress > 220);
            return;
        }
        if (movie != null) Cancel();
        if (enemy != null) Play(now, DescriptionKind.Battle, "battle." + enemy, 0, prismBusy);
        else if (room >= 0) Play(now, DescriptionKind.Room, "room." + room, 0, prismBusy);
        else Cancel();
    }

    internal void Play(long now, DescriptionKind kind, string target, int ms, bool busy)
    {
        bool timed = kind == DescriptionKind.Movie;
        if (track != target || category != kind || revision != audio.Revision(kind) || language != audio.Speech?.Language)
        {
            bool sameMovie = timed && track == target;
            int consumed = sameMovie ? next : 0;
            ClearTrack();
            next = consumed;
            language = audio.Speech?.Language;
            track = target;
            category = kind;
            revision = audio.Revision(kind);
            cues = bank.Find(track);
            settled = now + (timed ? 0 : 700);
        }
        if (cues == null) return;
        if (!audio.Values.CanPlay(kind))
        {
            ClearTrack();
            return;
        }

        Complete();
        if (live != null)
        {
            if (timed && ms >= live.End)
            {
                mixer.Stop();
                live = null;
            }
            else
            {
                mixer.Pause(busy);
                return;
            }
        }
        while (next < cues.Length)
        {
            var cue = cues[next];
            if ((timed && (ms >= cue.End || ms > cue.Start + 400)) || bad.Contains(cue.Id) ||
                (!timed && audio.Heard(kind, cue.Id)))
            {
                next++;
                pending = null;
                continue;
            }
            if (timed && ms + 1200 < cue.Start) return;
            if (audio.Speech?.Translated == true)
            {
                if (busy || now < settled || timed && ms < cue.Start) return;
                if (!audio.Speech.Describe(cue.Id))
                {
                    settled = now + 250;
                    return;
                }
                next++;
                if (!timed) audio.Finished(kind, cue.Id, revision);
                return;
            }
            pending ??= bank.Read(cue);
            if (busy || now < settled || !pending.IsCompleted || (timed && ms < cue.Start)) return;
            short[] buffer = pending.IsCompletedSuccessfully ? pending.Result : null;
            pending = null;
            next++;
            if (buffer == null)
            {
                if (bad.Add(cue.Id)) log("Unreadable description " + cue.Id + ".");
                continue;
            }
            if (timed && ms + buffer.Length / 24 > cue.End + 75) continue;
            live = cue;
            started = true;
            mixer.Start(kind, buffer);
            log("Playing description " + cue.Id + " at " + ms + " ms.");
            return;
        }
    }

    private void Complete()
    {
        if (live == null || mixer.Playing) return;
        if (category != DescriptionKind.Movie) audio.Finished(category, live.Id, revision);
        log("Finished description " + live.Id + ".");
        live = null;
    }

    private void ClearTrack()
    {
        if (started) mixer.Stop();
        started = false;
        next = 0;
        track = null;
        pending = null;
        cues = null;
        live = null;
    }

    internal void Cancel()
    {
        ClearTrack();
        lastFrame = -1;
        movie = null;
    }
}
