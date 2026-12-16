using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Kafanın yüz seçimi (YGD KRK-FR-070): göz, burun, ağız ve aksesuar. Ağda tek ushort olarak gider
    /// (her parça 4 bit). Parça kataloğu prototip içindir; kesin katalog AK-019'da.
    /// </summary>
    public static class Look
    {
        public const int Eyes = 0, Nose = 1, Mouth = 2, Accessory = 3, Parts = 4;

        public static readonly string[] PartNames = { "Göz", "Burun", "Ağız", "Aksesuar" };

        public static readonly string[][] Options =
        {
            new[] { "Boncuk", "Fırıl fırıl", "Uykulu", "Kızgın", "Şaşı", "Güneş gözlüğü", "Tepegöz" },
            new[] { "Yok", "Düğme", "Palyaço", "Pinokyo", "Domuz", "Patates" },
            new[] { "Gülücük", "Sırıtma", "Şaşkın", "Dil dışarı", "Bıyık", "Somurtma", "Tavşan dişi" },
            new[] { "Yok", "Parti şapkası", "Taç", "Pervaneli şapka", "Anten", "Silindir şapka" },
        };

        public static int Get(ushort look, int part) => Mathf.Min((look >> (part * 4)) & 0xF, Options[part].Length - 1);

        public static ushort Set(ushort look, int part, int value)
        {
            var n = Options[part].Length;
            value = ((value % n) + n) % n;
            return (ushort)((look & ~(0xF << (part * 4))) | (value << (part * 4)));
        }

        public static ushort Random(System.Random rng)
        {
            ushort look = 0;
            for (var p = 0; p < Parts; p++) look = Set(look, p, rng.Next(Options[p].Length));
            return look;
        }

        public static string Describe(ushort look)
        {
            var s = "";
            for (var p = 0; p < Parts; p++) s += (p > 0 ? ", " : "") + Options[p][Get(look, p)];
            return s;
        }

        /// <summary>"göz,burun,ağız,aksesuar" (0 tabanlı sayılar; -look test argümanı).</summary>
        public static ushort Parse(string arg)
        {
            ushort look = 0;
            var parts = arg.Split(',');
            for (var p = 0; p < Parts && p < parts.Length; p++)
                if (int.TryParse(parts[p], out var v)) look = Set(look, p, v);
            return look;
        }
    }

    /// <summary>
    /// Maçın teması (YGD KRK-FR-080): klasik kafa ya da tavuk (mermiler yumurta, FZK-FR-080). Maçtaki herkes aynı
    /// temayı görür; sunucu harita mesajıyla bildirir (<see cref="Knockheads.Net.MapSync"/>).
    /// </summary>
    public static class Theme
    {
        public const byte Head = 0, Chicken = 1;
        public static readonly string[] Names = { "Kafa", "Tavuk" };
        public static readonly string[] Keys = { "kafa", "tavuk" };

        public static byte Current { get; private set; }
        public static bool IsChicken => Current == Chicken;

        public static event System.Action Changed;

        public static void Set(byte theme)
        {
            theme = (byte)Mathf.Min(theme, Names.Length - 1);
            if (theme == Current) return;
            Current = theme;
            Changed?.Invoke();
        }

        public static byte ByKey(string key)
        {
            for (var i = 0; i < Keys.Length; i++) if (Keys[i] == key) return (byte)i;
            return Head;
        }
    }
}
