using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// All sounds. Door open, quiet close, slam and the chase music are recordings in Assets/Resources/Sounds;
    /// the rest are made in code. Every sound is levelled to the same loudness when it loads (see
    /// <see cref="Loudness"/>). Sounds carry about 25 m and rooms are 60 m apart, so you only hear doors in
    /// the room you're in.
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        static Sfx instance;
        static AudioClip thump, slam, click, crank, chime, sting, rattle;
        // Recorded sounds. Each falls back to a made-up one if it's missing.
        static AudioClip doorOpen, doorCreak, doorSlam, doorKnock, doorRattle, chaseMusic;
        // Winding the torch: six strokes, then 'almost full' and 'full', all cut from ratchet.mp3.
        static AudioClip[] ratchetStrokes;
        static AudioClip ratchetAlmost, ratchetFull;
        AudioSource music;
        float musicVolume = 1f, musicTarget;

        /// <summary>The loudness every sound is set to: RMS of its loud part, about -18 dBFS.</summary>
        static float TargetLoudness => K.S.loudness;
        /// <summary>Seconds the chase music takes to fade in or out.</summary>
        static float MusicFade => Mathf.Max(0.01f, K.S.musicFade);

        static Sfx Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new GameObject("Sfx").AddComponent<Sfx>();
                    DontDestroyOnLoad(instance.gameObject);
                    Build();
                }
                return instance;
            }
        }

        // =====================================================================================
        //  Levelling
        // =====================================================================================

        /// <summary>
        /// How loud a sound is: the RMS of its loud part (the 90th percentile of 50 ms windows), so a short
        /// hit with a silent tail isn't judged as quiet.
        /// </summary>
        static float Loudness(float[] data, int channels, int rate)
        {
            int window = Mathf.Max(1, rate / 20) * channels;
            var levels = new List<float>();
            for (int start = 0; start < data.Length; start += window)
            {
                int end = Mathf.Min(data.Length, start + window);
                double sum = 0;
                for (int i = start; i < end; i++) sum += data[i] * data[i];
                levels.Add(Mathf.Sqrt((float)(sum / Mathf.Max(1, end - start))));
            }
            if (levels.Count == 0) return 0f;
            levels.Sort();
            return levels[Mathf.Min(levels.Count - 1, (int)(levels.Count * 0.9f))];
        }

        /// <summary>Scales samples to <see cref="TargetLoudness"/>, rounding off peaks that would clip.</summary>
        static void Level(float[] data, int channels, int rate)
        {
            float loud = Loudness(data, channels, rate);
            if (loud < 1e-5f) return;
            float gain = TargetLoudness / loud;
            for (int i = 0; i < data.Length; i++)
            {
                float x = data[i] * gain, a = Mathf.Abs(x);
                // Soft limiter above 0.35 so sudden peaks (slams, hits) bend instead of blasting: they never pass 0.5.
                if (a > 0.35f) x = Mathf.Sign(x) * (0.35f + 0.15f * (float)System.Math.Tanh((a - 0.35f) / 0.15f));
                data[i] = x;
            }
        }

        /// <summary>
        /// A recorded sound from Resources/Sounds, copied and levelled. Null if it isn't there. With
        /// <paramref name="from"/>/<paramref name="to"/> (seconds) only that part is kept, faded in and out so it doesn't click.
        /// </summary>
        static AudioClip LoadLevelled(string name, float from = 0f, float to = -1f)
        {
            var src = Resources.Load<AudioClip>("Sounds/" + name);
            if (src == null) return null;
            if (src.loadState != AudioDataLoadState.Loaded) src.LoadAudioData();
            var all = new float[src.samples * src.channels];
            if (!src.GetData(all, 0)) return src; // can't read it (e.g. streamed): play it as it is
            int ch = src.channels, rate = src.frequency;
            int start = Mathf.Clamp((int)(from * rate), 0, src.samples - 1);
            int end = to < 0f ? src.samples : Mathf.Clamp((int)(to * rate), start + 1, src.samples);
            int frames = end - start;
            var data = new float[frames * ch];
            System.Array.Copy(all, start * ch, data, 0, data.Length);
            if (from > 0f || to >= 0f)
            {
                int fadeIn = Mathf.Min(frames / 4, rate / 200), fadeOut = Mathf.Min(frames / 3, rate / 12);
                for (int f = 0; f < frames; f++)
                {
                    float g = Mathf.Min(1f, f / (float)Mathf.Max(1, fadeIn), (frames - 1 - f) / (float)Mathf.Max(1, fadeOut));
                    for (int c = 0; c < ch; c++) data[f * ch + c] *= g;
                }
            }
            Level(data, ch, rate);
            var clip = AudioClip.Create(name, frames, ch, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Volume that brings a long track (the music) to <see cref="TargetLoudness"/>. It's measured from a
        /// few seconds spread through the track, without copying the whole thing.
        /// </summary>
        static float VolumeFor(AudioClip clip)
        {
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            int sliceFrames = clip.frequency * 2, slices = 8;
            var all = new List<float>();
            var slice = new float[sliceFrames * clip.channels];
            for (int s = 0; s < slices; s++)
            {
                int offset = (int)((clip.samples - sliceFrames) * (s + 0.5f) / slices);
                if (offset < 0 || !clip.GetData(slice, offset)) continue;
                all.AddRange(slice);
            }
            float loud = Loudness(all.ToArray(), clip.channels, clip.frequency);
            return loud < 1e-5f ? 1f : Mathf.Clamp01(TargetLoudness / loud);
        }

        /// <summary>
        /// A copy of a track without the quiet stretch at its end, so it loops without a gap. The track as it is
        /// if it can't be read or has no quiet end.
        /// </summary>
        static AudioClip TrimSilentEnd(AudioClip src)
        {
            if (src.loadState != AudioDataLoadState.Loaded) src.LoadAudioData();
            var data = new float[src.samples * src.channels];
            if (!src.GetData(data, 0)) return src;
            int ch = src.channels, win = src.frequency / 10, end = src.samples;
            // Walk back from the end in 0.1 s steps while it stays below about -34 dBFS.
            while (end - win > src.frequency)
            {
                double sum = 0;
                for (int i = (end - win) * ch; i < end * ch; i++) sum += data[i] * data[i];
                if (System.Math.Sqrt(sum / (win * ch)) > 0.02) break;
                end -= win;
            }
            if (end >= src.samples - win) return src;
            // A short fade so the loop point doesn't click.
            int fade = Mathf.Min(src.frequency / 20, end / 4);
            for (int f = 0; f < fade; f++)
                for (int c = 0; c < ch; c++) data[(end - 1 - f) * ch + c] *= f / (float)fade;
            var clip = AudioClip.Create(src.name, end, ch, src.frequency, false);
            var kept = new float[end * ch];
            System.Array.Copy(data, kept, kept.Length);
            clip.SetData(kept, 0);
            return clip;
        }

        static AudioClip Make(string name, float seconds, System.Func<float, float> wave)
        {
            const int rate = 44100;
            int n = (int)(seconds * rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)rate), -1f, 1f);
            Level(data, 1, rate);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static void Build()
        {
            doorOpen = LoadLevelled("door-open");
            doorCreak = LoadLevelled("door-creak");
            doorSlam = LoadLevelled("door-slam");
            // The recording has three knocks; one is cut out and played on each beat of a rhythm.
            doorKnock = LoadLevelled("door knock", 0.18f, 0.55f);
            // The rattling starts about 2.4 s in; one try of the handle is about 1.6 s of it.
            doorRattle = LoadLevelled("door-rattle", 2.3f, 3.9f);
            // ratchet.mp3: strokes start at 0.44, 1.13, 1.76, 2.40, 3.02, 3.66 s; then 5.65 s (almost full) and 6.23 s (full).
            float[] strokeAt = { 0.44f, 1.13f, 1.76f, 2.40f, 3.02f, 3.66f, 4.30f };
            ratchetStrokes = new AudioClip[6];
            for (int i = 0; i < 6; i++) ratchetStrokes[i] = LoadLevelled("ratchet", strokeAt[i] - 0.04f, strokeAt[i + 1] - 0.04f);
            if (ratchetStrokes[0] == null) ratchetStrokes = null;
            ratchetAlmost = LoadLevelled("ratchet", 5.61f, 6.15f);
            ratchetFull = LoadLevelled("ratchet", 6.19f, 6.95f);
            var track = K.S.chaseMusic != null ? K.S.chaseMusic : Resources.Load<AudioClip>("Sounds/chase-music");
            chaseMusic = track != null ? TrimSilentEnd(track) : null;
            if (chaseMusic != null) instance.musicVolume = VolumeFor(chaseMusic);

            float lowpass = 0f;
            float Noise(float smooth) { lowpass = Mathf.Lerp(lowpass, Random.value * 2f - 1f, smooth); return lowpass; }

            thump = Make("knock", 0.3f, t => (Mathf.Sin(2f * Mathf.PI * 95f * t) * 0.8f + Noise(0.15f) * 1.4f) * Mathf.Exp(-t * 26f));
            slam = Make("slam", 0.8f, t => (Mathf.Sin(2f * Mathf.PI * 55f * t) + Noise(0.3f) * 1.6f) * Mathf.Exp(-t * 7f));
            click = Make("click", 0.08f, t => (Random.value * 2f - 1f) * Mathf.Exp(-t * 90f) * 0.6f);
            // A handle that won't turn: a few quick metal knocks.
            rattle = Make("rattle", 0.45f, t => (Random.value * 2f - 1f) * Mathf.Exp(-Mathf.Repeat(t * 11f, 1f) * 18f) * 0.55f);
            crank = Make("crank", 0.5f, t => (Random.value * 2f - 1f) * Mathf.Exp(-Mathf.Repeat(t * 22f, 1f) * 30f) * 0.5f);
            chime = Make("chime", 1.2f, t => (Mathf.Sin(2f * Mathf.PI * 660f * t) + Mathf.Sin(2f * Mathf.PI * 990f * t) * 0.5f) * Mathf.Exp(-t * 3f) * 0.4f);
            sting = Make("sting", 1.6f, t =>
            {
                float a = Mathf.Repeat(t * 48f, 1f) * 2f - 1f, b = Mathf.Repeat(t * 51f, 1f) * 2f - 1f;
                return (a + b) * 0.25f * Mathf.Min(1f, t * 20f) * Mathf.Exp(-t * 1.2f);
            });
        }

        // =====================================================================================
        //  Playing
        // =====================================================================================

        /// <summary>
        /// Where the local player hears a sound made at a point, and how loud (set by the house): sounds in other
        /// rooms are carried through open doorways, or not heard at all.
        /// </summary>
        public static System.Func<Vector3, (bool heard, Vector3 pos, float volume)> Route;

        /// <summary>Plays a sound at a point. Every sound is levelled already, so it plays at full volume unless it's carried from another room.</summary>
        static void At(AudioClip clip, Vector3 pos, float pitch = 1f, float range = 25f)
        {
            var origin = pos;
            float volume = 1f;
            if (Route != null)
            {
                var r = Route(pos);
                pos = r.pos;
                volume = r.heard ? r.volume : 0f;
            }
            var go = new GameObject("sound");
            go.transform.position = pos;
            var a = go.AddComponent<AudioSource>();
            a.clip = clip;
            a.volume = volume;
            a.pitch = pitch;
            a.spatialBlend = 1f;
            a.rolloffMode = AudioRolloffMode.Linear;
            a.minDistance = 1f;
            a.maxDistance = range;
            a.dopplerLevel = 0f;
            a.Play();
            Destroy(go, clip.length / pitch + 0.1f);
            // Keep it where the listener hears it from as they move: walk through a doorway mid-sound and
            // the rest of it comes from the doorway behind you, instead of cutting off.
            if (Route != null) live.Add((a, origin));
        }

        static readonly List<(AudioSource source, Vector3 origin)> live = new List<(AudioSource, Vector3)>();

        static void FollowListener()
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var (a, origin) = live[i];
                if (a == null) { live.RemoveAt(i); continue; }
                var r = Route(origin);
                a.transform.position = r.pos;
                // Quick fades, so a sound cut off by a closing door doesn't click.
                a.volume = Mathf.MoveTowards(a.volume, r.heard ? r.volume : 0f, 8f * Time.unscaledDeltaTime);
            }
        }

        /// <summary>One knock. Dead players' knocks sound hollow (higher pitched).</summary>
        public static void Knock(Vector3 pos, byte style)
        {
            _ = Instance;
            bool hollow = style == House.StyleHollow;
            At(doorKnock != null ? doorKnock : thump, pos, hollow ? 1.45f : Random.Range(0.95f, 1.05f));
        }

        /// <summary>A rhythm of knocks. The Caller's timing is slightly off; the house knocks once, heavily.</summary>
        public static void Knocks(Vector3 pos, int count, byte style) => Instance.StartCoroutine(Instance.Pattern(pos, count, style));

        IEnumerator Pattern(Vector3 pos, int count, byte style)
        {
            if (style == House.StyleHouse)
            {
                At(doorKnock != null ? doorKnock : thump, pos, 0.7f);
                yield break;
            }
            for (int i = 0; i < count; i++)
            {
                Knock(pos, style);
                float gap = style == House.StyleWrong ? Random.Range(0.12f, 0.36f) : 0.22f;
                yield return new WaitForSeconds(gap);
            }
        }

        public static void Slam(Vector3 pos) { _ = Instance; At(doorSlam != null ? doorSlam : slam, pos, 1f, 40f); }
        public static void Open(Vector3 pos) { _ = Instance; At(doorOpen != null ? doorOpen : click, pos); }
        /// <summary>A quiet close: the creak of the door being eased shut.</summary>
        public static void Creak(Vector3 pos) { _ = Instance; At(doorCreak != null ? doorCreak : click, pos); }
        /// <summary>A lock turning, as someone arrives in or leaves the room behind a door.</summary>
        public static void Click(Vector3 pos) { _ = Instance; At(click, pos); }
        /// <summary>Someone tried the handle of a door that won't open. Heard on both sides.</summary>
        public static void Rattle(Vector3 pos) { _ = Instance; At(doorRattle != null ? doorRattle : rattle, pos); }
        public static void Crank(Vector3 pos) { _ = Instance; At(crank, pos); }

        /// <summary>One stroke of winding the torch (they cycle through six). Returns how long it lasts.</summary>
        public static float RatchetStroke(Vector3 pos, int i)
        {
            _ = Instance;
            if (ratchetStrokes == null) { At(crank, pos); return 0.6f; }
            var clip = ratchetStrokes[((i % ratchetStrokes.Length) + ratchetStrokes.Length) % ratchetStrokes.Length];
            At(clip, pos);
            return clip.length;
        }

        /// <summary>The stroke as the torch is almost full. Returns how long it lasts.</summary>
        public static float RatchetAlmostFull(Vector3 pos) { _ = Instance; var c = ratchetAlmost != null ? ratchetAlmost : crank; At(c, pos); return c.length; }

        /// <summary>The last stroke: the torch is full. Returns how long it lasts.</summary>
        public static float RatchetFull(Vector3 pos) { _ = Instance; var c = ratchetFull != null ? ratchetFull : chime; At(c, pos); return c.length; }
        public static void Chime(Vector3 pos) { _ = Instance; At(chime, pos, 1f, 30f); }

        public static void Sting()
        {
            _ = Instance;
            var cam = LocalPlayer.I != null ? LocalPlayer.I.CameraTransform : null;
            if (cam != null) At(sting, cam.position, 1f, 5f);
        }

        /// <summary>Chase music on or off for this player. It fades in or out over <see cref="MusicFade"/> s and loops.</summary>
        public static void Chase(bool on)
        {
            var s = Instance;
            if (chaseMusic == null) return;
            if (s.music == null)
            {
                s.music = s.gameObject.AddComponent<AudioSource>();
                s.music.clip = chaseMusic;
                s.music.loop = true;
                s.music.spatialBlend = 0f;
                s.music.volume = 0f;
            }
            s.musicTarget = on ? s.musicVolume * K.S.musicVolume : 0f;
        }

        /// <summary>This player's overall volume, 0-1. Starts at the settings' master volume; - and = change it and it's remembered.</summary>
        public static float Master
        {
            get => PlayerPrefs.GetFloat("knock.volume", K.S.masterVolume);
            set { PlayerPrefs.SetFloat("knock.volume", Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        void Update()
        {
            AudioListener.volume = Master;
            if (Route != null) FollowListener();
            if (music == null) return;
            music.volume = Mathf.MoveTowards(music.volume, musicTarget, Mathf.Max(musicVolume * K.S.musicVolume, 0.01f) / MusicFade * Time.unscaledDeltaTime);
            if (musicTarget > 0f && !music.isPlaying) music.Play();
            else if (musicTarget <= 0f && music.volume <= 0f && music.isPlaying) music.Stop();
        }
    }
}
