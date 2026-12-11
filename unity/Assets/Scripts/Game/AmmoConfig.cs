using System;
using System.Globalization;
using Unity.Netcode;

namespace Knockheads.Game
{
    /// <summary>
    /// Mühimmat türünün atış düzeni (YGD MHM-FR-050…070): şarjör kapasitesi, ardışık atışlar arası en kısa süre,
    /// şarjör doldurma süresi. Değerler AK-015 önerisi; kesinleşene kadar sunucuya komut satırıyla verilebilir:
    /// <c>-ammo0 6,250,1500</c> (temel), <c>-ammo1 1,0,2000</c> (ağır) → kapasite, aralık ms, doldurma ms.
    /// İleride Nakama storage'dan sürümlü okunacak (YTD) ve silah türleri eklenirse silaha bağlanacak.
    /// </summary>
    [Serializable]
    public sealed class AmmoType
    {
        public string Name;
        public int MagazineSize;
        public int ShotIntervalMs;
        public int ReloadMs;

        public AmmoType(string name, int magazineSize, int shotIntervalMs, int reloadMs)
        {
            Name = name;
            MagazineSize = magazineSize;
            ShotIntervalMs = shotIntervalMs;
            ReloadMs = reloadMs;
        }

        public override string ToString() => $"{Name}: şarjör {MagazineSize}, aralık {ShotIntervalMs} ms, doldurma {ReloadMs} ms";
    }

    public static class AmmoConfig
    {
        public const int Basic = 0, Heavy = 1, Count = 2;

        public static readonly AmmoType[] Types =
        {
            new("Temel", 8, 200, 2000), // 11.12.2026 oyun testi: 8 atış / 200 ms uygun bulundu
            new("Ağır", 1, 0, 2000),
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
            Types[type] = new AmmoType(Types[type].Name, mag, interval, reload);
            return true;
        }
    }

    /// <summary>
    /// Bir kafanın şarjör durumu; yalnız sahibine gider (gösterge için), yalnız değişince.
    /// ReloadEnd sunucu zamanıdır (<see cref="Net.NetClock"/>); 0 ise doldurma yok.
    /// </summary>
    public struct MagazineState : INetworkSerializable, IEquatable<MagazineState>
    {
        public byte Rounds0, Capacity0, Rounds1, Capacity1;
        public float ReloadEnd0, ReloadDuration0, ReloadEnd1, ReloadDuration1;

        public byte Rounds(int t) => t == 0 ? Rounds0 : Rounds1;
        public byte Capacity(int t) => t == 0 ? Capacity0 : Capacity1;
        public float ReloadEnd(int t) => t == 0 ? ReloadEnd0 : ReloadEnd1;
        public float ReloadDuration(int t) => t == 0 ? ReloadDuration0 : ReloadDuration1;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Rounds0);
            s.SerializeValue(ref Capacity0);
            s.SerializeValue(ref Rounds1);
            s.SerializeValue(ref Capacity1);
            s.SerializeValue(ref ReloadEnd0);
            s.SerializeValue(ref ReloadDuration0);
            s.SerializeValue(ref ReloadEnd1);
            s.SerializeValue(ref ReloadDuration1);
        }

        public bool Equals(MagazineState o) =>
            Rounds0 == o.Rounds0 && Capacity0 == o.Capacity0 && Rounds1 == o.Rounds1 && Capacity1 == o.Capacity1 &&
            ReloadEnd0.Equals(o.ReloadEnd0) && ReloadDuration0.Equals(o.ReloadDuration0) &&
            ReloadEnd1.Equals(o.ReloadEnd1) && ReloadDuration1.Equals(o.ReloadDuration1);

        public override bool Equals(object obj) => obj is MagazineState o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Rounds0, Rounds1, ReloadEnd0, ReloadEnd1);
    }
}
