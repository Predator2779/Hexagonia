using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Собирает короткие звуки из тона, шума и звона при загрузке рейса.</summary>
    internal static class SoundSynth
    {
        private const int SampleRate = 24000;

        /// <summary>Задаёт характер удара по породе.</summary>
        internal struct Rock
        {
            /// <summary>Длительность в секундах.</summary>
            internal float Seconds;
            /// <summary>Частота низкого удара в герцах.</summary>
            internal float Thump;
            /// <summary>Громкость каменного хруста от нуля до единицы.</summary>
            internal float Crunch;
            /// <summary>Скорость затухания удара и хруста.</summary>
            internal float Decay;
            /// <summary>Число осыпающихся крупинок после удара.</summary>
            internal int Grains;
            /// <summary>Частоты звона в герцах. Пустой набор даёт глухой звук.</summary>
            internal float[] Ring;
            internal float RingLevel;
            internal float RingDecay;
        }

        /// <summary>Создаёт удар: низкий толчок, хруст породы, осыпание и звон. Разные зёрна дают варианты одного звука.</summary>
        internal static AudioClip Hit(string name, Rock shape, int seed)
        {
            int length = Mathf.RoundToInt(SampleRate * shape.Seconds);
            var samples = new float[length];
            var random = new System.Random(seed);
            float grainDecay = Mathf.Exp(-95f / SampleRate);
            float grain = 0, crunch = 0, phase = 0;
            var falls = new float[length];
            for (int i = 0; i < shape.Grains; i++)
            {
                // Крупинки сыплются гуще сразу после удара и стихают к концу.
                float at = 0.06f + 0.80f * Mathf.Pow((float)random.NextDouble(), 1.5f);
                falls[Mathf.Min(length - 1, (int)(at * length))] += (0.35f + 0.65f * (float)random.NextDouble()) * (1.05f - at);
            }
            float detune = 1f + ((float)random.NextDouble() - 0.5f) * 0.05f;
            int partials = shape.Ring?.Length ?? 0;
            // Каждый обертон звона считается из двух прошлых значений: так рейс загружается быстрее, чем с синусом на каждый отсчёт.
            var current = new double[partials];
            var previous = new double[partials];
            var turn = new double[partials];
            var fade = new double[partials];
            for (int k = 0; k < partials; k++)
            {
                double step = 2 * System.Math.PI * shape.Ring[k] * detune / SampleRate;
                double decay = System.Math.Exp(-shape.RingDecay * (1 + 0.45 * k) / SampleRate);
                previous[k] = -System.Math.Sin(step) / (decay * (1 + 0.6 * k));
                turn[k] = 2 * decay * System.Math.Cos(step);
                fade[k] = decay * decay;
            }
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / SampleRate;
                float envelope = Mathf.Exp(-shape.Decay * t);
                phase += 2 * Mathf.PI * shape.Thump * (1 + 1.4f * Mathf.Exp(-55f * t)) / SampleRate;
                float sine = Mathf.Sin(phase);
                // Обертоны делают низкий толчок слышным на маленьких динамиках.
                float thump = (sine * (1.66f - 0.88f * sine * sine) + 0.45f * Mathf.Sin(2 * phase)) * envelope;
                float noise = (float)random.NextDouble() * 2 - 1;
                crunch += (noise - crunch) * 0.42f;
                grain = grain * grainDecay + falls[i];
                float dirt = crunch * shape.Crunch * (Mathf.Exp(-shape.Decay * 1.7f * t) * 1.5f + grain * 1.1f);
                double ring = 0;
                for (int k = 0; k < partials; k++)
                {
                    ring += current[k];
                    (current[k], previous[k]) = (turn[k] * current[k] - fade[k] * previous[k], current[k]);
                }
                float mix = thump * 0.75f + dirt + (float)ring * shape.RingLevel;
                float ends = Mathf.Min(1, i / 24f) * Mathf.Min(1, (length - i) / (0.12f * length));
                samples[i] = (float)System.Math.Tanh(mix * 1.25f) * 0.62f * ends;
            }
            return Clip(name, samples);
        }

        /// <summary>Создаёт тон, который скользит от одной частоты к другой, с примесью шума.</summary>
        internal static AudioClip Sweep(string name, float duration, float start, float end, float grit)
        {
            int length = Mathf.RoundToInt(SampleRate * duration);
            var samples = new float[length];
            var random = new System.Random(length);
            float phase = 0;
            float noise = 0;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / (length - 1);
                phase += Mathf.Lerp(start, end, t) * (2 * Mathf.PI / SampleRate);
                noise = noise * 0.35f + ((float)random.NextDouble() * 2 - 1) * 0.65f;
                float envelope = Mathf.Min(1, t * 70) * (1 - t) * Mathf.Exp(-3.1f * t);
                float tone = Mathf.Sin(phase) * 0.78f + Mathf.Sin(phase * 2.03f) * 0.22f;
                samples[i] = Mathf.Lerp(tone, noise, grit) * envelope * 0.48f;
            }
            return Clip(name, samples);
        }

        private static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
