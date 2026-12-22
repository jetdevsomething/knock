using System.Collections;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// Placeholder sounds made in code, so the greybox needs no audio files. Sounds carry about 25 m and rooms
    /// are 60 m apart, so you only hear knocks on doors in the room you're in.
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        static Sfx instance;
        static AudioClip thump, slam, click, crank, chime, sting;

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

        static AudioClip Make(string name, float seconds, System.Func<float, float> wave)
        {
            const int rate = 44100;
            int n = (int)(seconds * rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)rate), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static void Build()
        {
            float lowpass = 0f;
            float Noise(float smooth) { lowpass = Mathf.Lerp(lowpass, Random.value * 2f - 1f, smooth); return lowpass; }

            thump = Make("knock", 0.3f, t => (Mathf.Sin(2f * Mathf.PI * 95f * t) * 0.8f + Noise(0.15f) * 1.4f) * Mathf.Exp(-t * 26f));
            slam = Make("slam", 0.8f, t => (Mathf.Sin(2f * Mathf.PI * 55f * t) + Noise(0.3f) * 1.6f) * Mathf.Exp(-t * 7f));
            click = Make("click", 0.08f, t => (Random.value * 2f - 1f) * Mathf.Exp(-t * 90f) * 0.6f);
            crank = Make("crank", 0.5f, t => (Random.value * 2f - 1f) * Mathf.Exp(-Mathf.Repeat(t * 22f, 1f) * 30f) * 0.5f);
            chime = Make("chime", 1.2f, t => (Mathf.Sin(2f * Mathf.PI * 660f * t) + Mathf.Sin(2f * Mathf.PI * 990f * t) * 0.5f) * Mathf.Exp(-t * 3f) * 0.4f);
            sting = Make("sting", 1.6f, t =>
            {
                float a = Mathf.Repeat(t * 48f, 1f) * 2f - 1f, b = Mathf.Repeat(t * 51f, 1f) * 2f - 1f;
                return (a + b) * 0.25f * Mathf.Min(1f, t * 20f) * Mathf.Exp(-t * 1.2f);
            });
        }

        static void At(AudioClip clip, Vector3 pos, float volume = 1f, float pitch = 1f, float range = 25f)
        {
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
        }

        /// <summary>One knock. Dead players' knocks sound hollow (higher, quieter).</summary>
        public static void Knock(Vector3 pos, byte style)
        {
            _ = Instance;
            bool hollow = style == House.StyleHollow;
            At(thump, pos, hollow ? 0.55f : 1f, hollow ? 1.45f : Random.Range(0.95f, 1.05f));
        }

        /// <summary>A rhythm of knocks. The Caller's timing is slightly off; the house knocks once, heavily.</summary>
        public static void Knocks(Vector3 pos, int count, byte style) => Instance.StartCoroutine(Instance.Pattern(pos, count, style));

        IEnumerator Pattern(Vector3 pos, int count, byte style)
        {
            if (style == House.StyleHouse)
            {
                At(thump, pos, 1f, 0.7f);
                yield break;
            }
            for (int i = 0; i < count; i++)
            {
                Knock(pos, style);
                float gap = style == House.StyleWrong ? Random.Range(0.12f, 0.36f) : 0.22f;
                yield return new WaitForSeconds(gap);
            }
        }

        public static void Slam(Vector3 pos) { _ = Instance; At(slam, pos, 1f, 1f, 40f); }
        public static void Click(Vector3 pos) { _ = Instance; At(click, pos); }
        public static void Crank(Vector3 pos) { _ = Instance; At(crank, pos, 0.8f); }
        public static void Chime(Vector3 pos) { _ = Instance; At(chime, pos, 0.8f, 1f, 30f); }

        public static void Sting()
        {
            _ = Instance;
            var cam = LocalPlayer.I != null ? LocalPlayer.I.CameraTransform : null;
            if (cam != null) At(sting, cam.position, 0.7f, 1f, 5f);
        }
    }
}
