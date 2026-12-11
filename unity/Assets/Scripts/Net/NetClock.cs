using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Net
{
    /// <summary>
    /// Ağ olayları için ortak saat (TAK-012).
    /// Sunucuda <see cref="Now"/> sunucunun kendi zamanıdır; olaylar bununla damgalanır.
    /// İstemcide NGO'nun sunucu zamanı tahminidir: gerçek sunucu zamanının yaklaşık tek yön gecikme + 50 ms gerisinde,
    /// saniyede bir eşitlenerek düzgün ilerler. Kafalar ve mermiler <see cref="Render"/> anına göre gösterilir;
    /// böylece paketlerin varış titreşimi konuma yansımaz ve iki tür nesne aynı zaman çizgisinde kalır.
    /// </summary>
    public static class NetClock
    {
        /// <summary>İstemcide sunucu zamanı tahmininin ayrıca ne kadar gerisinden gösterileceği (sn).</summary>
        public static float ExtraDelay = 0.05f;

        static double _offset;

        /// <summary>Her karede çağrılır: NGO zamanı ile Unity saatinin farkını günceller.</summary>
        public static void Sync(NetworkManager nm)
        {
            if (nm == null || !nm.IsListening) return;
            _offset = nm.ServerTime.Time - Time.timeAsDouble;
        }

        /// <summary>FixedUpdate içinde de doğru: Unity orada fizik zamanını döndürür.</summary>
        public static double Now => Time.timeAsDouble + _offset;

        public static double Render => Now - ExtraDelay;
    }
}
