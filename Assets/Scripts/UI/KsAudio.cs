using System;
using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Sound and music for the whole game. Display only: nothing here is read by a scheduler or simulator.
    // Sound effects: the four recorded clips when the art library has them (laser, bomb, crystal, minigun in
    // Assets/Audio/SFX), everything else synthesised once at start-up (no files, no licences). Music: two short
    // synthesised loops ("menu" and "battle"). Volumes come from Settings (master x music / effects).
    public class KsAudio : MonoBehaviour
    {
        public const int Rate = 22050;
        static KsAudio instance;
        AudioSource musicA, musicB, sfx;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        string track = "", fadingTo;
        float fade = 1;
        int shotsThisFrame, lastFrame;
        KernelSiegeArt art;

        // ------------------------------------------------------------------ static API (safe to call with no instance)
        public static void Ensure(Transform parent)
        {
            if (instance != null) return;
            var go = new GameObject("KsAudio");
            if (parent != null) go.transform.SetParent(parent, false);
            instance = go.AddComponent<KsAudio>();
        }

        public static void Sfx(string cue, float volume = 1, float pitch = 1)
        {
            if (instance == null) return;
            instance.Play(cue, volume, pitch);
        }

        // One shot per tower type; at most four shots a frame (many towers fire on the same turn).
        public static void Shot(SchedulingAlgorithm a)
        {
            if (instance == null) return;
            if (Time.frameCount != instance.lastFrame) { instance.lastFrame = Time.frameCount; instance.shotsThisFrame = 0; }
            if (++instance.shotsThisFrame > 4) return;
            float jitter = 0.94f + 0.12f * UnityEngine.Random.value;
            switch (a)
            {
                case SchedulingAlgorithm.FCFS: instance.Play("shot.fcfs", 0.45f, jitter); break;
                case SchedulingAlgorithm.SJF: instance.Play("shot.sjf", 0.5f, 0.8f * jitter); break;
                case SchedulingAlgorithm.SRTF: instance.Play("shot.srtf", 0.5f, jitter); break;
                case SchedulingAlgorithm.Priority: instance.Play("shot.priority", 0.45f, jitter); break;
                default: instance.Play("shot.rr", 0.55f, jitter); break;
            }
        }

        // "menu", "battle" or "" (silence). Crossfades over a second.
        public static void Music(string name)
        {
            if (instance == null || instance.track == name || instance.fadingTo == name) return;
            instance.StartTrack(name);
        }

        // ------------------------------------------------------------------ setup
        void Awake()
        {
            art = KernelSiegeArt.Load();
            musicA = Source(true); musicB = Source(true); sfx = Source(false);
            MenuSounds.Cue += OnCue;
            MenuSounds.Volume += OnVolume;
            ApplyVolumes();
        }

        void OnDestroy()
        {
            MenuSounds.Cue -= OnCue; MenuSounds.Volume -= OnVolume;
            foreach (var c in clips.Values) if (c != null) Destroy(c);
            if (instance == this) instance = null;
        }

        AudioSource Source(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0; s.volume = 0;
            return s;
        }

        void OnCue(string cue) { Play("ui." + cue, 0.6f, 1); }
        void OnVolume(string channel, float v) { ApplyVolumes(); }

        float MusicVolume { get { return MenuSettings.Volume("master") * MenuSettings.Volume("music") * 0.35f; } }
        float EffectsVolume { get { return MenuSettings.Volume("master") * MenuSettings.Volume("effects"); } }

        void ApplyVolumes()
        {
            if (sfx != null) sfx.volume = EffectsVolume;
            if (fadingTo == null) { if (musicA != null) musicA.volume = MusicVolume; }
        }

        void Play(string cue, float volume, float pitch)
        {
            var c = Clip(cue);
            if (c == null || sfx == null) return;
            sfx.pitch = 1;
            if (Mathf.Abs(pitch - 1) < 0.001f) { sfx.PlayOneShot(c, volume); return; }
            // a pitched one-shot needs its own short-lived source
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.spatialBlend = 0; s.volume = EffectsVolume * volume; s.pitch = pitch; s.clip = c; s.Play();
            Destroy(s, c.length / Mathf.Max(0.1f, pitch) + 0.1f);
        }

        void StartTrack(string name)
        {
            fadingTo = name; fade = 0;
            // musicB takes the new track; on the end of the fade the roles swap
            musicB.Stop();
            var c = string.IsNullOrEmpty(name) ? null : Clip("music." + name);
            if (c != null) { musicB.clip = c; musicB.volume = 0; musicB.Play(); }
        }

        void Update()
        {
            if (fadingTo == null) return;
            fade = Mathf.MoveTowards(fade, 1, Time.unscaledDeltaTime);
            musicA.volume = MusicVolume * (1 - fade);
            musicB.volume = MusicVolume * fade;
            if (fade < 1) return;
            musicA.Stop();
            var t = musicA; musicA = musicB; musicB = t;
            track = fadingTo; fadingTo = null;
            musicA.volume = MusicVolume;
        }

        // ------------------------------------------------------------------ clips
        AudioClip Clip(string cue)
        {
            AudioClip c;
            if (clips.TryGetValue(cue, out c)) return c;
            c = Recorded(cue) ?? Make(cue);
            clips[cue] = c;
            return c;
        }

        AudioClip Recorded(string cue)
        {
            if (art == null) return null;
            switch (cue)
            {
                case "shot.fcfs": case "shot.sjf": return art.SfxLaser;
                case "shot.rr": return art.SfxBomb;
                case "steal": return art.SfxCrystal;
                default: return null;
            }
        }

        AudioClip Make(string cue)
        {
            float[] d = KsSynth.Make(cue);
            if (d == null) return null;
            var c = AudioClip.Create("ks_" + cue, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }
    }

    // Pure sample synthesis (mono, KsAudio.Rate). No Unity calls, so the self tests can check every cue.
    public static class KsSynth
    {
        const int R = KsAudio.Rate;
        public static readonly string[] Cues =
        {
            "ui.hover", "ui.click", "ui.back", "ui.launch", "ui.boot",
            "shot.fcfs", "shot.sjf", "shot.srtf", "shot.priority", "shot.rr",
            "destroy", "steal", "promote", "wave", "victory", "defeat", "place", "remove", "unlock", "music.menu", "music.battle"
        };

        public static float[] Make(string cue)
        {
            switch (cue)
            {
                case "ui.hover": return Tone(0.035f, t => 1900, Square, 0.18f, 0.004f);
                case "ui.click": return Tone(0.07f, t => Mathf.Lerp(900, 1500, t), Square, 0.22f, 0.005f);
                case "ui.back": return Tone(0.09f, t => Mathf.Lerp(1300, 700, t), Square, 0.22f, 0.005f);
                case "ui.launch": return Mix(Tone(0.45f, t => Mathf.Lerp(260, 1300, t * t), Saw, 0.25f, 0.01f), Noise(0.45f, 0.08f, 3000));
                case "ui.boot": return Seq(0.09f, new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, Triangle, 0.3f);
                case "shot.fcfs": return Tone(0.12f, t => Mathf.Lerp(1600, 420, t), Square, 0.3f, 0.003f);
                case "shot.sjf": return Tone(0.22f, t => Mathf.Lerp(2400, 300, Mathf.Sqrt(t)), Saw, 0.28f, 0.003f);
                case "shot.srtf": return Mix(Tone(0.06f, t => 180, Square, 0.3f, 0.002f), Noise(0.06f, 0.35f, 5000));
                case "shot.priority": return Mix(Tone(0.25f, t => 1318.5f, Sine, 0.25f, 0.003f), Tone(0.25f, t => 1975.5f, Sine, 0.12f, 0.003f));
                case "shot.rr": return Mix(Tone(0.3f, t => Mathf.Lerp(140, 45, t), Sine, 0.6f, 0.003f), Noise(0.3f, 0.4f, 900));
                case "destroy": return Mix(Noise(0.35f, 0.55f, 1800), Tone(0.35f, t => Mathf.Lerp(220, 40, t), Sine, 0.4f, 0.002f));
                case "steal": return Tone(0.45f, t => Mathf.Lerp(880, 160, t) * (1 + 0.08f * Mathf.Sign(Mathf.Sin(t * 120))), Square, 0.22f, 0.005f);
                case "promote": return Seq(0.08f, new[] { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f }, Square, 0.22f);
                case "wave": return Seq(0.18f, new[] { 659.25f, 493.88f, 659.25f, 493.88f }, Triangle, 0.3f);
                case "victory": return Seq(0.14f, new[] { 523.25f, 659.25f, 783.99f, 1046.5f, 783.99f, 1046.5f, 1318.5f, 1568f }, Triangle, 0.3f);
                case "defeat": return Mix(Tone(1.4f, t => Mathf.Lerp(220, 55, t), Saw, 0.3f, 0.02f), Tone(1.4f, t => Mathf.Lerp(222, 56, t), Saw, 0.3f, 0.02f));
                // placing: a low thud as it lands, then a bright two-note "online" chime
                case "place": return Mix(Mix(Tone(0.16f, t => Mathf.Lerp(150, 60, t), Sine, 0.55f, 0.002f), Noise(0.08f, 0.25f, 1200)), Delay(Seq(0.07f, new[] { 880f, 1318.5f }, Triangle, 0.22f), 0.09f));
                // new weapon unlocked: a rising sweep into a bright major arpeggio
                case "unlock": return Mix(Tone(0.5f, t => Mathf.Lerp(200, 1200, t * t), Saw, 0.16f, 0.01f), Delay(Seq(0.09f, new[] { 783.99f, 987.77f, 1174.66f, 1567.98f, 1975.5f }, Triangle, 0.26f), 0.32f));
                case "remove": return Mix(Tone(0.22f, t => Mathf.Lerp(700, 220, t), Triangle, 0.28f, 0.003f), Noise(0.1f, 0.12f, 2500));
                case "music.menu": return MenuLoop();
                case "music.battle": return BattleLoop();
                default: return null;
            }
        }

        // ---------------- building blocks
        static float Sine(float ph) { return Mathf.Sin(ph * 2 * Mathf.PI); }
        static float Square(float ph) { return ph - Mathf.Floor(ph) < 0.5f ? 0.8f : -0.8f; }
        static float Saw(float ph) { return 2 * (ph - Mathf.Floor(ph)) - 1; }
        static float Triangle(float ph) { float x = ph - Mathf.Floor(ph); return 4 * Mathf.Abs(x - 0.5f) - 1; }

        // A tone whose frequency follows freq(0..1), with a short attack and a decay to silence.
        static float[] Tone(float seconds, Func<float, float> freq, Func<float, float> wave, float amp, float attack)
        {
            int n = Mathf.Max(1, (int)(seconds * R));
            var d = new float[n]; double ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                ph += freq(t) / R;
                float env = Mathf.Min(1, i / (attack * R + 1)) * (1 - t) * (1 - t);
                d[i] = wave((float)ph) * amp * env;
            }
            return d;
        }

        // White noise through a one-pole low-pass (cutoff in Hz), decaying.
        static float[] Noise(float seconds, float amp, float cutoff)
        {
            int n = (int)(seconds * R);
            var d = new float[n]; var rng = new System.Random(n * 31 + (int)cutoff);
            float a = Mathf.Clamp01(2 * Mathf.PI * cutoff / R), y = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                y += a * ((float)(rng.NextDouble() * 2 - 1) - y);
                d[i] = y * amp * (1 - t) * (1 - t) * 2;
            }
            return d;
        }

        static float[] Seq(float noteSeconds, float[] notes, Func<float, float> wave, float amp)
        {
            int per = (int)(noteSeconds * R), n = per * notes.Length + per * 2;
            var d = new float[n];
            for (int k = 0; k < notes.Length; k++)
            {
                var tone = Tone(noteSeconds * 2.5f, t => notes[k], wave, amp, 0.004f);
                for (int i = 0; i < tone.Length && k * per + i < n; i++) d[k * per + i] += tone[i];
            }
            return Clip(d);
        }

        static float[] Mix(float[] a, float[] b)
        {
            var d = new float[Mathf.Max(a.Length, b.Length)];
            for (int i = 0; i < d.Length; i++) d[i] = (i < a.Length ? a[i] : 0) + (i < b.Length ? b[i] : 0);
            return Clip(d);
        }

        static float[] Delay(float[] d, float seconds)
        {
            int k = (int)(seconds * R); var o = new float[d.Length + k];
            for (int i = 0; i < d.Length; i++) o[i + k] = d[i];
            return o;
        }

        static float[] Clip(float[] d) { for (int i = 0; i < d.Length; i++) d[i] = Mathf.Clamp(d[i], -1, 1); return d; }

        static float Midi(int note) { return 440f * Mathf.Pow(2, (note - 69) / 12f); }

        // Adds a note (MIDI number) with an attack/release envelope at a time, in a buffer that loops.
        static void Note(float[] d, float start, float seconds, int midi, Func<float, float> wave, float amp, float attack, float release)
        {
            int s = (int)(start * R), n = (int)(seconds * R);
            float f = Midi(midi);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)R;
                float env = Mathf.Min(1, t / attack) * Mathf.Min(1, (seconds - t) / release);
                d[(s + i) % d.Length] += wave(f * t) * amp * Mathf.Max(0, env);
            }
        }

        // 16 s calm loop at 60 bpm: Am - F - C - G pad with a slow triangle arpeggio.
        static float[] MenuLoop()
        {
            float bar = 4f; var d = new float[(int)(bar * 4 * R)];
            int[][] chords = { new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 48, 52, 55 }, new[] { 55, 59, 62 } };
            for (int c = 0; c < 4; c++)
            {
                foreach (int m in chords[c]) { Note(d, c * bar, bar, m, Sine, 0.07f, 0.8f, 0.8f); Note(d, c * bar, bar, m + 12, Triangle, 0.02f, 1f, 1f); }
                Note(d, c * bar, bar, chords[c][0] - 12, Sine, 0.08f, 0.3f, 0.6f);
                for (int k = 0; k < 8; k++) Note(d, c * bar + k * 0.5f, 0.45f, chords[c][k % 3] + 24, Triangle, 0.025f, 0.01f, 0.3f);
            }
            return Clip(d);
        }

        // 8 s driving loop at 120 bpm: pulsing bass on eighths, a kick on every beat, a minor arpeggio.
        static float[] BattleLoop()
        {
            float beat = 0.5f; var d = new float[(int)(beat * 16 * R)];
            int[] roots = { 45, 45, 41, 43 };   // one root per bar of 4 beats: A A F G
            for (int b = 0; b < 16; b++)
            {
                int root = roots[b / 4];
                // kick: a falling sine thump
                int s = (int)(b * beat * R);
                for (int i = 0; i < (int)(0.16f * R); i++) { float t = i / (float)R; d[(s + i) % d.Length] += Mathf.Sin(2 * Mathf.PI * (60 + 90 * Mathf.Exp(-t * 30)) * t) * 0.22f * Mathf.Exp(-t * 18); }
                for (int e = 0; e < 2; e++) Note(d, b * beat + e * beat / 2, beat / 2 * 0.9f, root - 12, Saw, 0.06f, 0.005f, 0.05f);
                int[] arp = { root + 12, root + 15, root + 19, root + 24 };
                for (int q = 0; q < 4; q++) Note(d, b * beat + q * beat / 4, beat / 4 * 0.8f, arp[(b + q) % 4], Square, 0.018f, 0.003f, 0.04f);
            }
            for (int c = 0; c < 4; c++) foreach (int m in new[] { roots[c] + 12, roots[c] + 15, roots[c] + 19 }) Note(d, c * 4 * beat, 4 * beat, m, Sine, 0.035f, 0.2f, 0.4f);
            return Clip(d);
        }
    }
}
