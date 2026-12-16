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
        public enum Kind { Shot, HeavyShot, EggShot, HitHead, HitWall, HitProjectile, EggCrack, Jump, Squawk, DeathScream, Count }

        const int Rate = 22050;
        const int Voices = 20;

        static AudioClip[][] _clips; // tür başına bir ya da daha çok çeşit (kayıtlı seslerde rastgele seçilir)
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
            var variants = _clips[(int)kind];
            src.clip = variants[variants.Length == 1 ? 0 : Random.Range(0, variants.Length)];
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

            _clips = new AudioClip[(int)Kind.Count][];
            for (var k = 0; k < (int)Kind.Count; k++) _clips[k] = Recorded((Kind)k) ?? new[] { Make((Kind)k) };
            AudioListener.volume = Muted ? 0f : 1f;
            _ready = true;
            return true;
        }

        /// <summary>
        /// Kayıtlı ses (Resources/Sounds): "Tür.wav" ya da çeşitleri "Tür_1.wav", "Tür_2.wav"… Yoksa null; ses kodla
        /// üretilir. Kaynaklar ve lisanslar Resources/Sounds/KAYNAKLAR.md'de (YGD AK-023).
        /// </summary>
        static AudioClip[] Recorded(Kind kind)
        {
            var single = Resources.Load<AudioClip>("Sounds/" + kind);
            if (single != null) return new[] { single };
            var list = new System.Collections.Generic.List<AudioClip>();
            for (var i = 1; ; i++)
            {
                var c = Resources.Load<AudioClip>($"Sounds/{kind}_{i}");
                if (c == null) break;
                list.Add(c);
            }
            return list.Count > 0 ? list.ToArray() : null;
        }

        // --- üretim ---

        static AudioClip Make(Kind kind)
        {
            var data = Samples(kind);
            var clip = AudioClip.Create(kind.ToString(), data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Tavuk sesi: hece listesi (başlangıç, süre, başlangıç Hz, bitiş Hz). Testere dişi + hırıltı, iki kademe süzgeç
        /// (gaga tınısı), titreme. Başlangıç Hz'i -1 olan hece çığlıktır: hızla yükselir, titreyerek kırılır, sonda iner ve söner.
        /// </summary>
        static System.Func<float, float> Chicken((float at, float dur, float from, float to)[] syll, System.Random rng)
        {
            var saw = 0f;
            var lp1 = 0f;
            var lp2 = 0f;
            float Noise() => (float)(rng.NextDouble() * 2 - 1);
            return t =>
            {
                foreach (var (at, dur, from, to) in syll)
                {
                    var local = t - at;
                    if (local < 0f || local >= dur) continue;
                    float hz, env, rasp;
                    if (from < 0f)
                    {
                        var x = local / dur;
                        // yükseliş → titreyen tepe → düşüş
                        hz = x < 0.15f ? Mathf.Lerp(800f, 1450f, x / 0.15f)
                            : x < 0.62f ? 1450f - 150f * (x - 0.15f) / 0.47f
                            : Mathf.Lerp(1300f, 480f, (x - 0.62f) / 0.38f);
                        hz *= 1f + 0.1f * Mathf.Sin(local * 2f * Mathf.PI * 7f); // feryat titremesi
                        if (Mathf.Repeat(local, 0.13f) < 0.025f) hz *= 1.35f; // ses kırılması
                        env = Mathf.Min(1f, local * 40f) * (x < 0.6f ? 1f : Mathf.Lerp(1f, 0.15f, (x - 0.6f) / 0.4f));
                        env *= Mathf.Min(1f, (dur - local) * 30f);
                        rasp = 0.55f;
                    }
                    else
                    {
                        hz = from * Mathf.Pow(to / from, local / dur) * (1f + 0.05f * Mathf.Sin(local * 2f * Mathf.PI * 28f));
                        env = Mathf.Min(1f, local * 250f) * Mathf.Min(1f, (dur - local) * 60f);
                        if (dur > 0.1f) env *= 1f - 0.4f * local / dur;
                        rasp = 0.35f;
                    }
                    saw += hz / Rate;
                    saw -= Mathf.Floor(saw);
                    var raw = saw * 2f - 1f + Noise() * rasp;
                    lp1 += (raw - lp1) * 0.5f;
                    lp2 += (lp1 - lp2) * 0.6f;
                    return (float)System.Math.Tanh((lp1 * 0.6f + lp2 * 0.8f) * 3f) * env;
                }
                return 0f;
            };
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
                case Kind.Shot: // silah "bang" (ilk deneme; kalıcı atış sesi AK-023): çatlama + gövde + kısa yankı
                    len = 0.5f;
                    var tail = 0f;
                    f = t =>
                    {
                        var n0 = Noise();
                        var crack = t < 0.004f ? n0 : 0f;
                        lp += (n0 - lp) * 0.6f;
                        var body = lp * Mathf.Exp(-t * 28f);
                        var thump = Sine(ref phase, Sweep(t, 120f, 45f, 0.12f)) * Mathf.Exp(-t * 16f);
                        tail += (n0 - tail) * 0.08f;
                        var echo = tail * 1.6f * Mathf.Exp(-t * 7f) * Mathf.Min(1f, t * 30f);
                        return (float)System.Math.Tanh((crack * 1.2f + body * 1.4f + thump * 1.1f + echo * 0.5f) * 1.5f);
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
                case Kind.Jump: // çizgi film kaydırmalı düdüğü "fiuuuu-ıp": yukarı kayan ıslık
                    len = 0.42f;
                    f = t =>
                    {
                        var hz = Sweep(t, 420f, 1750f, 0.34f) * (1f + 0.025f * Mathf.Sin(t * 2f * Mathf.PI * 11f));
                        var s1 = Sine(ref phase, hz);
                        var s2 = Sine(ref phase2, hz * 2f);
                        lp += (Noise() - lp) * 0.3f; // nefes
                        var env = Mathf.Min(1f, t * 60f) * Mathf.Min(1f, (0.42f - t) * 25f);
                        return (s1 * 0.8f + s2 * 0.12f + lp * 0.08f) * env;
                    };
                    break;
                case Kind.Squawk: // vuruluşta kısa tavuk sesi "bı-GAK"
                    len = 0.3f;
                    f = Chicken(new[] { (0f, 0.06f, 640f, 600f), (0.08f, 0.2f, 1000f, 700f) }, rng);
                    break;
                default: // DeathScream: elenirken feryat eden tavuk: telaşlı "bık-bık-bık" + uzun, titreyen, sonda sönen çığlık
                    len = 1.25f;
                    f = Chicken(new[]
                    {
                        (0f, 0.07f, 700f, 660f), (0.1f, 0.07f, 780f, 740f), (0.2f, 0.07f, 880f, 820f),
                        (0.31f, 0.92f, -1f, -1f), // -1: çığlık eğrisi
                    }, rng);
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
