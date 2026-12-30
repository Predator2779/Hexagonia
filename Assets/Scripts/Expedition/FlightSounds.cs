using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Проигрывает короткие синтезированные звуки рейса и учитывает громкость эффектов.</summary>
    internal sealed class FlightSounds
    {
        internal enum Cue
        {
            Pickup, Scan, Lock, StoneStrike, MetalStrike, CrystalStrike, StoneBreak, MetalBreak, CrystalBreak,
            Drill, Laser, Rumble, Impact, Alarm
        }

        private const int CueCount = (int)Cue.Alarm + 1;
        private const int VoiceCount = 10;
        private const float PitchVariation = 0.06f;
        private static readonly float[] MetalRing = { 640, 1130, 1790, 2610 };
        private static readonly float[] CrystalRing = { 1480, 2340, 3510, 4720 };
        private static readonly float[] HullRing = { 171, 263, 418 };

        // Высота тона общая для всех звуков одного источника, поэтому одновременные звуки идут через разные.
        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private readonly AudioClip[][] _clips = new AudioClip[CueCount][];
        private int _nextVoice;

        internal FlightSounds(GameObject root)
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                _voices[i] = root.AddComponent<AudioSource>();
                _voices[i].playOnAwake = false;
                _voices[i].spatialBlend = 0;
            }
            Add(Cue.Pickup, SoundSynth.Sweep("Приёмка", 0.16f, 480, 880, 0.06f));
            Add(Cue.Scan, SoundSynth.Sweep("Скан", 0.24f, 300, 765, 0.03f));
            Add(Cue.Lock, SoundSynth.Sweep("Фиксация", 0.135f, 128, 62, 0.42f));
            Add(Cue.Alarm, SoundSynth.Sweep("Тревога", 0.26f, 880, 660, 0.02f));
            Add(Cue.Drill, SoundSynth.Sweep("Бур 1", 0.17f, 112, 104, 0.34f), SoundSynth.Sweep("Бур 2", 0.17f, 118, 99, 0.40f));
            Add(Cue.Laser, SoundSynth.Sweep("Лазер 1", 0.16f, 255, 330, 0.16f), SoundSynth.Sweep("Лазер 2", 0.16f, 262, 318, 0.22f));

            AddRock(Cue.StoneStrike, "Удар по камню", 3, new() { Seconds = 0.17f, Thump = 125, Crunch = 0.75f, Decay = 24 });
            AddRock(Cue.MetalStrike, "Удар по металлу", 3, new() { Seconds = 0.34f, Thump = 135, Crunch = 0.42f, Decay = 21, Ring = MetalRing, RingLevel = 0.42f, RingDecay = 13 });
            AddRock(Cue.CrystalStrike, "Удар по кристаллу", 3, new() { Seconds = 0.38f, Thump = 165, Crunch = 0.32f, Decay = 27, Ring = CrystalRing, RingLevel = 0.40f, RingDecay = 11 });
            AddRock(Cue.StoneBreak, "Разрушение камня", 2, new() { Seconds = 0.46f, Thump = 74, Crunch = 0.80f, Decay = 10, Grains = 14 });
            AddRock(Cue.MetalBreak, "Разрушение металла", 2, new() { Seconds = 0.62f, Thump = 80, Crunch = 0.60f, Decay = 10, Grains = 11, Ring = MetalRing, RingLevel = 0.42f, RingDecay = 6 });
            AddRock(Cue.CrystalBreak, "Разрушение кристалла", 2, new() { Seconds = 0.70f, Thump = 92, Crunch = 0.48f, Decay = 11, Grains = 12, Ring = CrystalRing, RingLevel = 0.44f, RingDecay = 5 });
            AddRock(Cue.Rumble, "Гул раскола", 1, new() { Seconds = 1.7f, Thump = 48, Crunch = 0.62f, Decay = 2.4f, Grains = 34 });
            AddRock(Cue.Impact, "Удар по корпусу", 2, new() { Seconds = 0.6f, Thump = 60, Crunch = 0.45f, Decay = 8, Grains = 3, Ring = HullRing, RingLevel = 0.40f, RingDecay = 7 });
        }

        /// <summary>Выбирает звук удара по виду материала.</summary>
        internal static Cue StrikeOf(string material) => RecoveryContract.MineralSkill(material) switch
        {
            RecoveryContract.Gear.Metallurgy => Cue.MetalStrike,
            RecoveryContract.Gear.Crystals => Cue.CrystalStrike,
            _ => Cue.StoneStrike
        };

        /// <summary>Выбирает звук разрушения по виду материала.</summary>
        internal static Cue BreakOf(string material) => RecoveryContract.MineralSkill(material) switch
        {
            RecoveryContract.Gear.Metallurgy => Cue.MetalBreak,
            RecoveryContract.Gear.Crystals => Cue.CrystalBreak,
            _ => Cue.StoneBreak
        };

        /// <summary>Проигрывает звук. Звуки породы каждый раз немного отличаются высотой.</summary>
        /// <param name="cue">Вид звука.</param>
        /// <param name="pitch">Множитель высоты.</param>
        /// <param name="volume">Множитель громкости.</param>
        internal void Play(Cue cue, float pitch = 1f, float volume = 1f)
        {
            AudioSource voice = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            if (!voice) return;
            AudioClip[] variants = _clips[(int)cue];
            bool interfaceCue = cue is Cue.Pickup or Cue.Scan or Cue.Lock or Cue.Alarm;
            voice.Stop();
            voice.clip = variants[Random.Range(0, variants.Length)];
            voice.pitch = interfaceCue ? pitch : pitch * Random.Range(1f - PitchVariation, 1f + PitchVariation);
            voice.volume = Mathf.Clamp01(LevelOf(cue) * volume * RunMenu.Effects);
            voice.Play();
        }

        private static float LevelOf(Cue cue) => cue switch
        {
            Cue.Pickup or Cue.Scan or Cue.Lock or Cue.Alarm => 0.70f,
            Cue.Drill => 0.42f,
            Cue.Laser => 0.30f,
            Cue.StoneStrike or Cue.MetalStrike or Cue.CrystalStrike => 0.52f,
            Cue.StoneBreak or Cue.MetalBreak or Cue.CrystalBreak => 0.80f,
            _ => 1f
        };

        private void Add(Cue cue, params AudioClip[] variants) => _clips[(int)cue] = variants;

        private void AddRock(Cue cue, string name, int variants, SoundSynth.Rock shape)
        {
            var clips = new AudioClip[variants];
            for (int i = 0; i < variants; i++) clips[i] = SoundSynth.Hit($"{name} {i + 1}", shape, (int)cue * 31 + i);
            _clips[(int)cue] = clips;
        }

        internal void Release()
        {
            foreach (AudioClip[] variants in _clips)
                foreach (AudioClip clip in variants) Object.Destroy(clip);
        }
    }
}
