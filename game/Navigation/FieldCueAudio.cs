using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;

namespace Ff8.Accessibility.Navigation;

internal enum CueKind { Beacon, Exit, Person, Object, Trigger, Machine }

internal sealed class FieldCueAudio : IWaveProvider, IDisposable
{
    private const int SampleRate = 48000;
    private const int TriggerVoice = int.MinValue;
    internal const int MachineVoice = -3;
    private static readonly short[][] MachineSounds = BuildMachineSounds();
    private static readonly short[] TriggerApproaching = TriggerTone(540);
    private static readonly short[] TriggerReady = TriggerTone(1080);
    private readonly object sync = new();
    private readonly DirectionalBank beacon;
    private readonly DirectionalBank person;
    private readonly DirectionalBank interactable;
    private readonly DirectionalBank exit;
    private readonly List<Voice> voices = new();
    private readonly WaveOutEvent device;
    private readonly AccessibilityAudio audio;
    internal readonly DescriptionMixer Descriptions = new();
    private int[] mixed = Array.Empty<int>();

    public WaveFormat WaveFormat { get; } = new WaveFormat(SampleRate, 16, 2);

    internal FieldCueAudio(string directory, AccessibilityAudio audio)
    {
        this.audio = audio;
        beacon = new DirectionalBank(Path.Combine(directory, "route-beacon.bin"), 72, 8704, true);
        person = new DirectionalBank(Path.Combine(directory, "field-npc.bin"), 36, 24576);
        interactable = new DirectionalBank(Path.Combine(directory, "field-interactable.bin"), 36, 48640);
        exit = new DirectionalBank(Path.Combine(directory, "field-exit.bin"), 36, 143872);
        device = new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 3 };
        try
        {
            device.Init(this);
            device.Play();
        }
        catch
        {
            device.Dispose();
            throw;
        }
    }

    internal void Play(int voiceId, CueKind kind, double azimuth, double gain)
    {
        Voice voice;
        switch (kind)
        {
            case CueKind.Exit:
                voice = exit.Voice(voiceId, azimuth, gain);
                break;
            case CueKind.Person:
                voice = person.Voice(voiceId, azimuth, gain);
                break;
            case CueKind.Object:
                voice = interactable.Voice(voiceId, azimuth, gain);
                break;
            default:
                voice = beacon.Voice(voiceId, azimuth, gain);
                break;
        }

        voice.Kind = kind;
        lock (sync)
        {
            voices.RemoveAll(playing => playing.Id == voiceId);
            if (audio.Values.Level(kind) <= 0) return;
            if (voices.Count >= 16)
            {
                // Reserve a slot for the selected route and prefer nearby voices.
                int quietest = -1;
                for (int i = 0; i < voices.Count; i++)
                    if (voices[i].Id != -1 && (quietest < 0 || voices[i].Gain < voices[quietest].Gain)) quietest = i;
                if (quietest < 0 || (voiceId != -1 && voice.Gain < voices[quietest].Gain)) return;
                voices.RemoveAt(quietest);
            }
            voices.Add(voice);
        }
    }

    // Short, panned double knocks, separate from the navigation beacon.
    // The back half uses a lower register. Build once, outside the audio callback.
    private static short[][] BuildMachineSounds()
    {
        var sounds = new short[3 * 16][];
        for (int kind = 0; kind < 3; kind++)
        for (int angle = 0; angle < 16; angle++)
        {
            const int length = SampleRate * 60 / 1000;
            const int gap = SampleRate * 79 / 1000;
            var pcm = new short[(gap + length) * 2];
            double pan = Math.Sin(angle * Math.PI / 8);
            double register = angle is > 4 and < 12 ? 300 : 455;
            for (int note = 0; note < 2; note++)
            {
                double hz = kind switch
                {
                    1 => register * (note == 0 ? 1.4 : 2.2),
                    2 => register * (note == 0 ? 1.2 : 0.65),
                    _ => register
                };
                for (int i = 0; i < length; i++)
                {
                    double phase = i * 2 * Math.PI * hz / SampleRate;
                    double envelope = Math.Min(1, i / 100.0) * (1 - i / (double)length);
                    double sample = envelope * (12500 * Math.Sin(phase) + 3300 * Math.Sin(phase * 2.4));
                    int offset = 2 * (i + note * gap);
                    pcm[offset] = (short)(sample * Math.Sqrt((1 - pan * .94) / 2));
                    pcm[offset + 1] = (short)(sample * Math.Sqrt((1 + pan * .94) / 2));
                }
            }
            sounds[kind * 16 + angle] = pcm;
        }
        return sounds;
    }

    internal static short[] MachineTone(int direction, ChaseBeat beat) =>
        MachineSounds[(int)beat * 16 + (direction & 15)];

    internal void PlayMachine(int direction, ChaseBeat beat)
    {
        var pcm = MachineTone(direction, beat);
        lock (sync)
        {
            voices.RemoveAll(voice => voice.Id == MachineVoice);
            if (audio.Values.Notifications > 0)
                voices.Add(new Voice(MachineVoice, pcm, 0, pcm.Length / 2, 1) { Kind = CueKind.Machine });
        }
    }

    internal void PlayTriggerCue(bool ready)
    {
        short[] tone = ready ? TriggerReady : TriggerApproaching;
        lock (sync)
        {
            voices.RemoveAll(voice => voice.Id == TriggerVoice);
            if (audio.Values.Notifications > 0)
                voices.Add(new Voice(TriggerVoice, tone, 0, tone.Length / 2, 1) { Kind = CueKind.Trigger });
        }
    }

    private static short[] TriggerTone(int frequency)
    {
        const int frames = SampleRate * 42 / 1000;
        var pcm = new short[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            double envelope = Math.Min(1, Math.Min(i / 96.0, (frames - 1 - i) / 576.0));
            short sample = (short)(14000 * envelope * Math.Sin(2 * Math.PI * frequency * i / SampleRate));
            pcm[i * 2] = pcm[i * 2 + 1] = sample;
        }
        return pcm;
    }

    internal void Stop(int voiceId)
    {
        lock (sync) voices.RemoveAll(voice => voice.Id == voiceId);
    }

    internal void Clear()
    {
        lock (sync) voices.Clear();
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        int samples = count / 2;
        lock (sync)
        {
            if (mixed.Length < samples) mixed = new int[samples];
            Array.Clear(mixed, 0, samples);
            AudioPreferences settings = audio.Values;
            Descriptions.Mix(mixed, samples, settings);
            for (int i = voices.Count - 1; i >= 0; i--)
            {
                Voice voice = voices[i];
                double level = voice.Gain * settings.Level(voice.Kind);
                int frames = Math.Min(samples / 2, voice.Frames - voice.Frame);
                int source = voice.Offset + 2 * voice.Frame;
                for (int frame = 0; frame < frames; frame++)
                {
                    int index = source + 2 * frame;
                    mixed[2 * frame] += (int)(voice.Samples[index] * level);
                    mixed[2 * frame + 1] += (int)(voice.Samples[index + 1] * level);
                }
                voice.Frame += frames;
                if (voice.Frame == voice.Frames) voices.RemoveAt(i);
            }
        }
        int peak = 30000;
        for (int i = 0; i < samples; i++) peak = Math.Max(peak, Math.Abs(mixed[i]));
        double gain = 30000.0 / peak;
        for (int i = 0; i < samples; i++)
        {
            int value = (int)(mixed[i] * gain);
            buffer[offset + 2 * i] = unchecked((byte)value);
            buffer[offset + 2 * i + 1] = unchecked((byte)(value >> 8));
        }
        return count;
    }

    public void Dispose() => device.Dispose();

    private sealed class DirectionalBank
    {
        private readonly short[] pcm;
        private readonly int angles;
        private readonly int frames;
        private readonly bool rearSignature;

        internal DirectionalBank(string path, int angleCount, int frameCount, bool rearSignature = false)
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            if (reader.ReadUInt32() != 0x31424152 || reader.ReadInt32() != SampleRate ||
                reader.ReadInt32() != angleCount || reader.ReadInt32() != frameCount ||
                reader.BaseStream.Length != 16 + 4 * angleCount * frameCount)
                throw new InvalidDataException("Unexpected Resonance cue bank " + Path.GetFileName(path));
            angles = angleCount;
            frames = frameCount;
            this.rearSignature = rearSignature;
            byte[] bytes = reader.ReadBytes(4 * angles * frames);
            pcm = new short[bytes.Length / 2];
            Buffer.BlockCopy(bytes, 0, pcm, 0, bytes.Length);
        }

        internal Voice Voice(int id, double degrees, double gain)
        {
            int step = 360 / angles;
            int angle = ((int)Math.Round(degrees / step, MidpointRounding.AwayFromZero) + angles) % angles;
            // Preserve the quieter/lower rear signature just behind either ear.
            if (rearSignature && degrees > 90 && angle == 90 / step) angle++;
            if (rearSignature && degrees < -90 && angle == 270 / step) angle--;
            return new Voice(id, pcm, angle * frames * 2, frames, gain);
        }
    }

    private sealed class Voice
    {
        internal readonly int Id, Offset, Frames;
        internal readonly short[] Samples;
        internal readonly double Gain;
        internal CueKind Kind;
        internal int Frame;

        internal Voice(int id, short[] samples, int offset, int frames, double gain)
        {
            Id = id;
            Samples = samples;
            Offset = offset;
            Frames = frames;
            Gain = gain;
        }
    }
}

