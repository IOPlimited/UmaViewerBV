using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio
    {
        private readonly struct SePitch
        {
            internal readonly float Cents;
            internal readonly float PcmRatio;
            internal readonly bool HalfFrames;

            // JP StoryTimelineSeClipData and TimelineSoundController select one mode.
            internal SePitch(bool detailed, float pitch, float stretch, float shift)
            {
                Cents = detailed ? Mathf.Clamp(shift, -1200f, 1200f) : pitch;
                // Unity limits AudioSource.pitch to 3. Bake one octave for +2000/+2400.
                HalfFrames = Cents > 1200f * Mathf.Log(3f, 2f);
                if (HalfFrames) Cents -= 1200f;
                PcmRatio = detailed ? Mathf.Clamp(stretch, .5f, 2f) * Mathf.Pow(2f, Cents / 1200f) :
                    HalfFrames ? .5f : 1f;
            }

            internal bool NeedsPcm => PcmRatio > 0f && !Mathf.Approximately(PcmRatio, 1f);
        }

        private readonly Dictionary<(AudioClip, float, bool), AudioClip> tunedClips = new();

        private AudioClip TuneSound(AudioClip source, SePitch pitch)
        {
            if (!source || !pitch.NeedsPcm) return source;
            var key = (source, pitch.PcmRatio, pitch.HalfFrames);
            if (tunedClips.TryGetValue(key, out var clip)) return clip;
            int channels = source.channels;
            var input = new float[source.samples * channels];
            if (!source.GetData(input, 0)) throw new InvalidDataException("Story SE PCM: " + source.name);
            int frames = Mathf.Max(1, Mathf.RoundToInt(source.samples * pitch.PcmRatio));
            var output = new float[frames * channels];
            if (pitch.HalfFrames)
            {
                for (int i = 0; i < frames; i++)
                    for (int c = 0; c < channels; c++)
                        output[i * channels + c] = .5f * (input[2 * i * channels + c] +
                            input[System.Math.Min(2 * i + 1, source.samples - 1) * channels + c]);
            }
            else
                StretchSound(input, output, channels, source.frequency);
            clip = GachaPreviewAudio.CreateClip(source.name + " (Story SE)", output, source.frequency, channels);
            tunedClips.Add(key, clip);
            PrepareWetWave(clip);
            return clip;
        }

        // Waveform similarity overlap-add. Move all channels together so stereo phase
        // is preserved. Only detailed keys need time stretching independent of pitch.
        private static void StretchSound(float[] input, float[] output, int channels, int frequency)
        {
            int sourceFrames = input.Length / channels, frames = output.Length / channels;
            int hop = System.Math.Max(1, System.Math.Min(frequency / 50, sourceFrames / 3));
            int overlap = System.Math.Min(hop / 2, frequency / 125);
            int radius = System.Math.Min(hop / 2, frequency / 160);
            int stride = System.Math.Max(1, frequency / 8000);
            for (int dest = 0; dest < frames; dest += hop)
            {
                int count = System.Math.Min(hop + overlap, frames - dest);
                int limit = sourceFrames - count;
                int expected = System.Math.Min(limit, (int)((long)dest * sourceFrames / frames));
                int best = expected;
                int blend = dest == 0 ? 0 : System.Math.Min(overlap, count);
                if (blend > 0)
                {
                    // Match the existing overlap, with a coarse pass then sample refinement.
                    float bestScore = float.NegativeInfinity;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int center = pass == 0 ? expected : best;
                        int range = pass == 0 ? radius : stride - 1;
                        int step = pass == 0 ? stride : 1;
                        int end = System.Math.Min(limit, center + range);
                        for (int pos = System.Math.Max(0, center - range); pos <= end; pos += step)
                        {
                            float dot = 0f, energy = 1e-12f;
                            for (int i = 0; i < blend; i += stride)
                                for (int c = 0; c < channels; c++)
                                {
                                    float a = output[(dest + i) * channels + c], b = input[(pos + i) * channels + c];
                                    dot += a * b;
                                    energy += a * a + b * b;
                                }
                            float score = dot / energy - .00001f * System.Math.Abs(pos - expected);
                            if (score > bestScore) { bestScore = score; best = pos; }
                        }
                    }
                    for (int i = 0; i < blend; i++)
                        for (int c = 0; c < channels; c++)
                        {
                            int at = (dest + i) * channels + c;
                            output[at] += (input[(best + i) * channels + c] - output[at]) * (i / (float)blend);
                        }
                }
                Array.Copy(input, (best + blend) * channels, output, (dest + blend) * channels, (count - blend) * channels);
            }
        }
    }
}
