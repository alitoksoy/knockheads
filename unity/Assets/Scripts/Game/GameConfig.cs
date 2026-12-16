namespace Knockheads.Game
{
    /// <summary>
    /// Prototip için oyun parametreleri. Üretimde Nakama'daki sürümlü yapılandırmadan okunacak (YTD ADR-012).
    /// </summary>
    public static class GameConfig
    {
        // Karakter (YGD KRK-FR-020…030)
        public const int MaxHp = 100;
        public const float RespawnDelay = 5f;
        public const float SpawnProtection = 2f;

        // Hareket
        public const float MaxSpeed = 7f;          // m/sn, toprak zeminde
        public const float Acceleration = 25f;     // m/sn²
        // KRK-FR-060 (ilk değerler, AK-017): seyir hızından sonra ileri tutuldukça yavaş hızlanma
        public const float BoostMaxSpeed = 12f;    // m/sn, toprak zeminde üst sınır
        public const float BoostAcceleration = 3f; // m/sn²; 7 → 12 m/sn ≈ 1,7 sn
        public const float HeadDamping = 0.5f;     // kafanın fizik sönümü (prefab), hızlanma hesabında telafi edilir
        // KRK-FR-090 (ilk değerler, AK-022)
        // Kısa dokunuş ≈ 1,5 m; basılı tutulursa 0,3 sn boyunca yükselmeye devam eder, en çok ≈ 2,9 m (sönümle ölçülen)
        public const float JumpHeight = 1.9f;      // m, kalkış hızının hesaplandığı yükseklik (sönümsüz)
        public const float JumpHoldTime = 0.3f;    // sn, basılı tutmanın etkili olduğu en uzun süre (sınır)
        public const float JumpHoldLift = 11f;     // m/sn², basılı tutarken yukarı ek ivme
        public const float JumpCooldown = 0.3f;    // sn, iki zıplama arası

        // Atış ve fizik (YGD FZK-FR-010…040)
        public const float ProjectileSpeed = 20f;
        public const float ProjectileLift = 0.08f; // açı verilmemiş atışa eklenen hafif yukarı açı
        public const float MaxAimPitch = 45f;      // oyuncunun verebileceği en büyük yükselme açısı (derece)
        public const float ProjectileLifetime = 4f;
        public const int MaxBounces = 3; // kafa/engel/duvar/mermi çarpması; zemin teması sayılmaz
        public const int BaseDamage = 20;

        // Ağır mühimmat (YGD MHM-FR-020…040)
        public const int HeavyPerMatch = 5;

        public static readonly UnityEngine.Color[] TeamColors =
            { new(0.9f, 0.25f, 0.2f), new(0.2f, 0.45f, 0.95f) };
        public static readonly string[] TeamNames = { "Kırmızı", "Mavi" };
        public const float HeavyMassMultiplier = 3f;
        public const float HeavySpeedMultiplier = 0.7f;
        public const int HeavyDamage = 35;

        // Takımlar (YGD TKM-FR-010)
        public const int Teams = 2;
        /// <summary>Takım başına kafa (YGD: 10). Sunucuda -teamSize ile değişir (1…16; tick paketinde slot 5 bit).</summary>
        public static int PlayersPerTeam = 10;
    }
}
