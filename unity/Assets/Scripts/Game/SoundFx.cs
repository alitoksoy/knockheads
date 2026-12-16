using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Ses efektleri (YGD GNL-FR-050). Prototipte ses dosyası yoktur: her ses ilk kullanımda kodla üretilir
    /// (lisans ve maliyet yok; kalıcı ses tasarımı AK-023). Yalnız grafikli istemcide çalışır; sunucu ve ölçüm
    /// istemcileri (batchmode) sessizdir. Sesler olayın konumundan duyulur; dinleyici kendi kafanın yerinde,
    /// kameranın yönündedir (yukarıdan görünümde de yakındaki olaylar duyulsun).
    /// </summary>
    public static class SoundFx
    {
        public enum Kind { Shot, HeavyShot, EggShot, HitHead, HitWall, HitProjectile, EggCrack, Jump, Squawk, Count }

        const int Rate = 22050;
        const int Voices = 20;

        static AudioClip[] _clips;
        static AudioSource[] _pool;
        static int _next;
        static bool _ready, _disabled;

        /// <summary>Ses ayarı (kaydedilir).</summary>
        public static bool Muted
        {
            get => PlayerPrefs.GetInt("sound", 1) == 0;
            set
            {
                PlayerPrefs.SetInt("sound", value ? 0 : 1);
                AudioListener.volume = value ? 0f : 1f;
            }
        }

        public static void Play(Kind kind, Vector3 position, float volume = 1f, float pitch = 1f)
        {
            if (!Ensure()) return;
            var src = _pool[_next];
            _next = (_next + 1) % Voices;
            src.transform.position = position;
            src.pitch = pitch * Random.Range(0.94f, 1.06f);
            src.volume = Mathf.Clamp01(volume);
            src.clip = _clips[(int)kind];
            src.Play();
        }

        static bool Ensure()
        {
            if (_ready) return true;
            if (_disabled) return false;
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                _disabled = true;
                return false;
            }

            var root = new GameObject("SoundFx");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<SoundListener>();
            _pool = new AudioSource[Voices];
            for (var i = 0; i < Voices; i++)
            {
                var go = new GameObject("Voice");
                go.transform.SetParent(root.transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 1f;
                s.rolloffMode = AudioRolloffMode.Linear;
                s.minDistance = 6f;
                s.maxDistance = 60f;
                s.dopplerLevel = 0f;
                _pool[i] = s;
            }

            _clips = new AudioClip[(int)Kind.Count];
            for (var k = 0; k < (int)Kind.Count; k++) _clips[k] = Make((Kind)k);
            AudioListener.volume = Muted ? 0f : 1f;
            _ready = true;
            return true;
        }

        // --- üretim ---

        static AudioClip Make(Kind kind)
        {
            var data = Samples(kind);
            var clip = AudioClip.Create(kind.ToString(), data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public const int SampleRate = Rate;

        /// <summary>Sesin örnekleri (mono, SampleRate Hz). Editörde dinlemek için WAV olarak da dışa aktarılır.</summary>
        public static float[] Samples(Kind kind)
        {
            var rng = new System.Random(17 + (int)kind);
            float Noise() => (float)(rng.NextDouble() * 2 - 1);
            float len;
            System.Func<float, float> f;
            var phase = 0f;
            var phase2 = 0f;
            var lp = 0f;

            // faz biriktirerek frekans süpürmesi (tıkırtısız)
            float Sine(ref float ph, float hz)
            {
                ph += hz / Rate;
                return Mathf.Sin(ph * Mathf.PI * 2f);
            }
            float Sweep(float t, float from, float to, float time) => from * Mathf.Pow(to / from, Mathf.Clamp01(t / time));

            switch (kind)
            {
                case Kind.Shot: // sapan "fiyuv": lastik tıngırtısı + hızla uzaklaşan hava sesi (çarpma seslerinden ayrı, tiz)
                    len = 0.22f;
                    var bp = 0f;
                    f = t =>
                    {
                        var twang = Sine(ref phase, Sweep(t, 900f, 520f, 0.05f)) * Mathf.Exp(-t * 45f);
                        // iki kutuplu süzgeç: kesim frekansı 3,2 kHz'den 700 Hz'e iner ("fiyuv")
                        var cut = Sweep(t, 3200f, 700f, 0.2f);
                        var a = Mathf.Clamp01(2f * Mathf.PI * cut / Rate);
                        lp += (Noise() - lp) * a;
                        bp += (lp - bp) * a;
                        var whoosh = (lp - bp) * 2.2f * Mathf.Min(1f, t * 60f) * Mathf.Exp(-t * 13f);
                        return twang * 0.55f + whoosh;
                    };
                    break;
                case Kind.HeavyShot: // derin "gümp" + kısa hava sesi
                    len = 0.32f;
                    f = t =>
                    {
                        var tone = Sine(ref phase, Sweep(t, 170f, 42f, 0.25f)) * Mathf.Exp(-t * 11f);
                        lp += (Noise() - lp) * 0.2f;
                        return Mathf.Clamp(tone * 1.4f, -1f, 1f) * 0.9f + lp * Mathf.Exp(-t * 35f);
                    };
                    break;
                case Kind.EggShot: // yumurta fırlatma: yukarı kayan "plop" (gıdaklama can kaybına ayrıldı)
                    len = 0.12f;
                    f = t =>
                    {
                        var s1 = Sine(ref phase, Sweep(t, 280f, 950f, 0.06f));
                        return s1 * Mathf.Min(1f, t * 400f) * Mathf.Exp(-t * 32f) * 0.8f;
                    };
                    break;
                case Kind.HitHead: // çizgi film "bonk"
                    len = 0.26f;
                    f = t =>
                    {
                        var hz = Sweep(t, 720f, 250f, 0.18f);
                        var s = Sine(ref phase, hz) + 0.45f * Sine(ref phase2, hz * 1.52f);
                        var click = t < 0.004f ? Noise() * 0.6f : 0f;
                        return (s * 0.6f + click) * Mathf.Exp(-t * 13f);
                    };
                    break;
                case Kind.HitWall: // "tok"
                    len = 0.12f;
                    f = t =>
                    {
                        var s = Sine(ref phase, Sweep(t, 230f, 150f, 0.08f));
                        lp += (Noise() - lp) * 0.5f;
                        return (s * 0.8f + lp * 0.6f * Mathf.Exp(-t * 50f)) * Mathf.Exp(-t * 38f);
                    };
                    break;
                case Kind.HitProjectile: // "tık"
                    len = 0.07f;
                    f = t => Sine(ref phase, Sweep(t, 1500f, 1000f, 0.05f)) * Mathf.Exp(-t * 70f) * 0.7f;
                    break;
                case Kind.EggCrack: // kabuk çatırtısı + "şlap"
                    len = 0.4f;
                    var crackles = new float[9];
                    for (var i = 0; i < crackles.Length; i++) crackles[i] = (float)rng.NextDouble() * 0.11f;
                    f = t =>
                    {
                        var c = 0f;
                        foreach (var at in crackles)
                            if (t >= at && t < at + 0.004f) c += Noise() * (1f - (t - at) / 0.004f);
                        lp += (Noise() - lp) * 0.08f;
                        var splat = t > 0.05f ? lp * 3f * Mathf.Exp(-(t - 0.05f) * 9f) * Mathf.Min(1f, (t - 0.05f) * 60f) : 0f;
                        return Mathf.Clamp(c * 0.8f + splat, -1f, 1f);
                    };
                    break;
                case Kind.Jump: // "boing"
                    len = 0.36f;
                    f = t =>
                    {
                        var hz = Mathf.Lerp(170f, 560f, t / 0.36f) * (1f + 0.07f * Mathf.Sin(t * 2f * Mathf.PI * 17f));
                        var attack = Mathf.Min(1f, t * 200f);
                        return Sine(ref phase, hz) * attack * Mathf.Exp(-t * 6f) * 0.55f;
                    };
                    break;
                default: // Squawk: can kaybında tavuk gıdaklaması "gıt-gıt-gıdaaak"
                    len = 0.55f;
                    var syll = new[] { (0f, 0.06f, 640f, 600f), (0.09f, 0.06f, 700f, 650f), (0.19f, 0.34f, 980f, 620f) };
                    var saw = 0f;
                    f = t =>
                    {
                        foreach (var (at, dur, from, to) in syll)
                        {
                            var local = t - at;
                            if (local < 0f || local >= dur) continue;
                            var hz = Sweep(local, from, to, dur) * (1f + 0.05f * Mathf.Sin(local * 2f * Mathf.PI * 28f));
                            saw += hz / Rate;
                            saw -= Mathf.Floor(saw);
                            var raw = saw * 2f - 1f + Noise() * 0.35f; // testere dişi + hırıltı
                            lp += (raw - lp) * 0.45f;
                            var env = Mathf.Min(1f, local * 250f) * Mathf.Min(1f, (dur - local) * 60f);
                            if (dur > 0.1f) env *= 1f - 0.4f * local / dur;
                            return (float)System.Math.Tanh(lp * 2.5f) * env;
                        }
                        return 0f;
                    };
                    break;
            }

            var n = Mathf.CeilToInt(len * Rate);
            var data = new float[n];
            var peak = 0.0001f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / Rate;
                var fade = Mathf.Min(1f, (n - i) / (Rate * 0.01f)); // sonda tıkırtı olmasın
                data[i] = f(t) * fade;
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            var gain = 0.85f / peak;
            for (var i = 0; i < n; i++) data[i] *= gain;
            return data;
        }
    }
}
