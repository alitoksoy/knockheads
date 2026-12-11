using System;
using System.Globalization;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Mühimmat türünün atış düzeni (YGD MHM-FR-050…070): şarjör kapasitesi, ardışık atışlar arası en kısa süre,
    /// şarjör doldurma süresi. Değerler AK-015 önerisi; kesinleşene kadar sunucuya komut satırıyla verilebilir:
    /// <c>-ammo0 8,200,2000</c> (temel), -ammo1 orta, -ammo2 gelişmiş, -ammo3 ağır → kapasite, aralık ms, doldurma ms.
    /// İleride Nakama storage'dan sürümlü okunacak (YTD) ve silah türleri eklenirse silaha bağlanacak.
    /// </summary>
    [Serializable]
    public sealed class AmmoType
    {
        public string Name;
        public int MagazineSize;
        public int ShotIntervalMs;
        public int ReloadMs;

        // Mermi davranışı. 11.12.2026: Orta/Gelişmiş değerleri ayrıntılı mühimmat çalışmasına kadar uydurma.
        public float SpeedMultiplier = 1f; // GameConfig.ProjectileSpeed çarpanı
        public int Damage = GameConfig.BaseDamage;
        public float MassMultiplier = 1f;  // kafaya çarpınca itme
        public int MaxBounces = GameConfig.MaxBounces; // zemin teması sayılmaz
        public Color Tint = Color.white;   // istemcide mermi rengi

        public AmmoType(string name, int magazineSize, int shotIntervalMs, int reloadMs)
        {
            Name = name;
            MagazineSize = magazineSize;
            ShotIntervalMs = shotIntervalMs;
            ReloadMs = reloadMs;
        }

        public AmmoType WithProjectile(float speedMultiplier, int damage, float massMultiplier, int maxBounces, Color tint)
        {
            SpeedMultiplier = speedMultiplier;
            Damage = damage;
            MassMultiplier = massMultiplier;
            MaxBounces = maxBounces;
            Tint = tint;
            return this;
        }

        public override string ToString() =>
            $"{Name}: şarjör {MagazineSize}, aralık {ShotIntervalMs} ms, doldurma {ReloadMs} ms, hız ×{SpeedMultiplier:0.00}, " +
            $"hasar {Damage}, kütle ×{MassMultiplier:0.0}, sekme {MaxBounces}";
    }

    public static class AmmoConfig
    {
        // Seçicideki sıra. Orta ve Gelişmiş şimdilik yalnız şarjör değerleriyle ayrışan yer tutucular
        // (mermi davranışı temelle aynı); davranışları YGD'de tanımlanınca eklenecek.
        public const int Basic = 0, Medium = 1, Advanced = 2, Heavy = 3, Count = 4;

        public static readonly AmmoType[] Types =
        {
            // şarjör: kapasite, aralık ms, doldurma ms | mermi: hız çarpanı, hasar, kütle çarpanı, en çok sekme, renk
            new AmmoType("Temel", 8, 200, 2000) // 11.12.2026 oyun testi: 8 atış / 200 ms uygun bulundu
                .WithProjectile(1f, GameConfig.BaseDamage, 1f, GameConfig.MaxBounces, Color.white),
            new AmmoType("Orta", 6, 300, 2200)
                .WithProjectile(1.15f, 26, 1.5f, 3, new Color(0.55f, 0.95f, 0.55f)),
            new AmmoType("Gelişmiş", 4, 450, 2600)
                .WithProjectile(1.3f, 30, 2f, 4, new Color(0.55f, 0.85f, 1f)),
            new AmmoType("Ağır", 1, 0, 2000)
                .WithProjectile(GameConfig.HeavySpeedMultiplier, GameConfig.HeavyDamage, GameConfig.HeavyMassMultiplier, GameConfig.MaxBounces, new Color(1f, 0.6f, 0.3f)),
        };

        /// <summary>"kapasite,aralıkMs,doldurmaMs" biçimindeki komut satırı değerini uygular.</summary>
        public static bool TryOverride(int type, string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            var parts = value.Split(',');
            if (parts.Length != 3) return false;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mag) || mag < 1 || mag > 15) return false;
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var interval) || interval < 0) return false;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var reload) || reload < 0) return false;
            var t = Types[type];
            t.MagazineSize = mag; t.ShotIntervalMs = interval; t.ReloadMs = reload;
            return true;
        }
    }

    /// <summary>
    /// Bir kafanın şarjör durumu; yalnız sahibine gider (gösterge için), yalnız değişince.
    /// ReloadEnd sunucu zamanıdır (<see cref="Net.NetClock"/>); 0 ise doldurma yok.
    /// </summary>
    public struct MagazineState : INetworkSerializable, IEquatable<MagazineState>
    {
        // AmmoConfig.Count (4) tür için sabit alanlar: ağ değişkeni dizisiz, kopyalanabilir kalsın
        public byte Rounds0, Rounds1, Rounds2, Rounds3, Capacity0, Capacity1, Capacity2, Capacity3;
        public float ReloadEnd0, ReloadEnd1, ReloadEnd2, ReloadEnd3;
        public float ReloadDuration0, ReloadDuration1, ReloadDuration2, ReloadDuration3;

        public byte Rounds(int t) => t switch { 0 => Rounds0, 1 => Rounds1, 2 => Rounds2, _ => Rounds3 };
        public byte Capacity(int t) => t switch { 0 => Capacity0, 1 => Capacity1, 2 => Capacity2, _ => Capacity3 };
        public float ReloadEnd(int t) => t switch { 0 => ReloadEnd0, 1 => ReloadEnd1, 2 => ReloadEnd2, _ => ReloadEnd3 };
        public float ReloadDuration(int t) => t switch { 0 => ReloadDuration0, 1 => ReloadDuration1, 2 => ReloadDuration2, _ => ReloadDuration3 };

        public void Set(int t, byte rounds, byte capacity, float reloadEnd, float reloadDuration)
        {
            switch (t)
            {
                case 0: Rounds0 = rounds; Capacity0 = capacity; ReloadEnd0 = reloadEnd; ReloadDuration0 = reloadDuration; break;
                case 1: Rounds1 = rounds; Capacity1 = capacity; ReloadEnd1 = reloadEnd; ReloadDuration1 = reloadDuration; break;
                case 2: Rounds2 = rounds; Capacity2 = capacity; ReloadEnd2 = reloadEnd; ReloadDuration2 = reloadDuration; break;
                default: Rounds3 = rounds; Capacity3 = capacity; ReloadEnd3 = reloadEnd; ReloadDuration3 = reloadDuration; break;
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Rounds0); s.SerializeValue(ref Rounds1); s.SerializeValue(ref Rounds2); s.SerializeValue(ref Rounds3);
            s.SerializeValue(ref Capacity0); s.SerializeValue(ref Capacity1); s.SerializeValue(ref Capacity2); s.SerializeValue(ref Capacity3);
            s.SerializeValue(ref ReloadEnd0); s.SerializeValue(ref ReloadEnd1); s.SerializeValue(ref ReloadEnd2); s.SerializeValue(ref ReloadEnd3);
            s.SerializeValue(ref ReloadDuration0); s.SerializeValue(ref ReloadDuration1); s.SerializeValue(ref ReloadDuration2); s.SerializeValue(ref ReloadDuration3);
        }

        public bool Equals(MagazineState o)
        {
            for (var t = 0; t < AmmoConfig.Count; t++)
                if (Rounds(t) != o.Rounds(t) || Capacity(t) != o.Capacity(t) ||
                    !ReloadEnd(t).Equals(o.ReloadEnd(t)) || !ReloadDuration(t).Equals(o.ReloadDuration(t))) return false;
            return true;
        }

        public override bool Equals(object obj) => obj is MagazineState o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Rounds0, Rounds1, Rounds2, Rounds3, ReloadEnd0, ReloadEnd3);
    }
}
