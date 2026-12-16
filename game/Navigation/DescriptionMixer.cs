using System;

namespace Ff8.Accessibility.Navigation;

// Source recordings are 24 kHz mono. Advance at 48 kHz, interpolating the
// half samples. Narration uses the same device and peak ceiling as the cues.
internal sealed class DescriptionMixer
{
    private readonly object gate = new();
    private short[] samples;
    private int position;
    private DescriptionKind kind;
    private bool paused;
    private double amplitude;
    internal bool Playing { get { lock (gate) return samples != null; } }
    internal void Start(DescriptionKind category, short[] pcm)
    {
        lock (gate)
        {
            position = 0;
            samples = pcm;
            kind = category;
            amplitude = 0;
            paused = false;
        }
    }
    internal void Pause(bool value) { lock (gate) paused = value; }
    internal void Stop() { lock (gate) { samples = null; position = 0; } }

    internal void Mix(int[] stereo, int count, AudioPreferences settings)
    {
        lock (gate)
        {
            if (paused || samples == null || !settings.CanPlay(kind)) return;
            int remaining = samples.Length * 2;
            int length = Math.Min(count / 2, remaining - position);
            double level = settings.Narration / 100.0;
            for (int i = 0; i < length; i++, position++)
            {
                int j = position / 2;
                int mono = samples[j];
                if (position % 2 == 1 && j + 1 < samples.Length) mono = (mono + samples[j + 1]) / 2;
                amplitude += Math.Clamp(level - amplitude, -1.0 / 240, 1.0 / 240);
                double envelope = Math.Min(1, (remaining - position) / 240.0);
                int value = (int)(mono * amplitude * envelope);
                stereo[i * 2] += value;
                stereo[i * 2 + 1] += value;
            }
            if (position == remaining) samples = null;
        }
    }
}
