using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Bir fizik adımlık oyuncu girdisi, ağ için sıkıştırılmış (7 bayt): hareket 2 × sbyte, nişan açısı ushort,
    /// atış yükselme açısı (derece, 0–<see cref="GameConfig.MaxAimPitch"/>), bayraklar.
    /// </summary>
    public struct InputFrame : INetworkSerializable
    {
        public sbyte MoveX, MoveY;
        public ushort AimAngle; // 0..65535 → 0..360°
        public byte AimPitch;   // derece
        public byte Flags;      // bit0 ateş, bit1-3 seçili mühimmat (AmmoConfig indeksi; 1 = ağır, eski bayrakla uyumlu), bit4 zıpla

        public Vector2 Move => new Vector2(MoveX, MoveY) / 127f;
        public bool Fire => (Flags & 1) != 0;
        public int Weapon => (Flags >> 1) & 7;
        public bool Jump => (Flags & 16) != 0; // KRK-FR-090

        public Vector3 Aim
        {
            get
            {
                var rad = AimAngle / 65536f * Mathf.PI * 2f;
                return new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
            }
        }

        public static InputFrame Create(Vector2 move, Vector3 aim, bool fire, int weapon, float pitchDeg = 0f, bool jump = false)
        {
            move = Vector2.ClampMagnitude(move, 1f);
            var angle = Mathf.Atan2(aim.z, aim.x);
            if (angle < 0) angle += Mathf.PI * 2f;
            return new InputFrame
            {
                MoveX = (sbyte)Mathf.RoundToInt(move.x * 127f),
                MoveY = (sbyte)Mathf.RoundToInt(move.y * 127f),
                AimAngle = (ushort)(Mathf.RoundToInt(angle / (Mathf.PI * 2f) * 65536f) & 0xFFFF),
                AimPitch = (byte)Mathf.RoundToInt(Mathf.Clamp(pitchDeg, 0f, GameConfig.MaxAimPitch)),
                Flags = (byte)((fire ? 1 : 0) | ((Mathf.Clamp(weapon, 0, 7) & 7) << 1) | (jump ? 16 : 0)),
            };
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref MoveX);
            serializer.SerializeValue(ref MoveY);
            serializer.SerializeValue(ref AimAngle);
            serializer.SerializeValue(ref AimPitch);
            serializer.SerializeValue(ref Flags);
        }
    }

    /// <summary>
    /// Kafa hareketi: sunucu ve istemci tahmini aynı formülü kullanır (ADR-008).
    /// Kafalarda fiziksel dönme kapalı ve sürtünme sıfırdır; yatay hız yalnız bu ivme ve sönümle değişir,
    /// böylece istemci kendi hareketini sunucuyla tutarlı hesaplayabilir.
    /// </summary>
    public static class Movement
    {
        /// <summary>
        /// Bir fizik adımlık hız değişimi (sunucu ve istemci tahmini aynı formül). KRK-FR-060: yön tam basılıyken ve
        /// kafa seyir hızına ulaşmışken o yönde hız <see cref="GameConfig.BoostAcceleration"/> ile
        /// <see cref="GameConfig.BoostMaxSpeed"/>'e kadar artmaya devam eder. Yan hız çabuk düzeltilir; yön
        /// değişince ileri hız seyir hızına iner (dönüşte hız kaybı). Bırakılınca fizik sönümüyle yavaşlar.
        /// Durum yalnız hızdan okunur, ayrı bir sayaç yoktur (tahmin tutarlı kalır).
        /// </summary>
        public static Vector3 VelocityChange(Vector3 velocity, Vector2 move, float groundFactor, float dt)
        {
            if (move.sqrMagnitude <= 0.01f) return Vector3.zero;
            var amount = Mathf.Clamp01(move.magnitude);
            var dir = new Vector3(move.x, 0f, move.y).normalized;
            var horizontal = new Vector3(velocity.x, 0f, velocity.z);
            var along = Vector3.Dot(horizontal, dir);
            var lateral = horizontal - dir * along;

            var cruise = GameConfig.MaxSpeed * groundFactor * amount;
            var target = cruise;
            if (amount > 0.9f && along >= cruise * 0.95f)
                // fizik sönümü (v · HeadDamping) her adımda hızı düşürür; hızlanmaya eklenerek telafi edilir
                target = Mathf.Min(Mathf.Max(along, cruise) + (GameConfig.BoostAcceleration + along * GameConfig.HeadDamping) * dt,
                    GameConfig.BoostMaxSpeed * groundFactor);

            var step = GameConfig.Acceleration * dt;
            var dAlong = Mathf.Clamp(target - along, -step, step);
            var dLateral = Vector3.ClampMagnitude(-lateral, step);
            return dir * dAlong + dLateral;
        }

        /// <summary>KRK-FR-090: zıplamanın kalkış hızı (yükseklikten).</summary>
        public static float JumpSpeed => Mathf.Sqrt(2f * -Physics.gravity.y * GameConfig.JumpHeight);

        /// <summary>İki zıplama arası en az fizik adımı.</summary>
        public static int JumpCooldownSteps => Mathf.Max(1, Mathf.RoundToInt(GameConfig.JumpCooldown / Time.fixedDeltaTime));

        /// <summary>Basılı tutmanın etkili olduğu en çok fizik adımı.</summary>
        public static int JumpHoldSteps => Mathf.Max(1, Mathf.RoundToInt(GameConfig.JumpHoldTime / Time.fixedDeltaTime));

        /// <summary>Zıplama durumu: bekleme sayacı ve kalan basılı tutma adımı.</summary>
        public struct JumpState
        {
            public int Cooldown, Hold;
        }

        /// <summary>
        /// KRK-FR-090 zıplama adımı (sunucu ve istemci tahmini aynısını kullanır). Yerdeyken basılırsa kalkış hızı
        /// verilir; tuş basılı kaldıkça ve kafa yükseldikçe en çok JumpHoldSteps adım yukarı ek ivme uygulanır.
        /// Bırakınca ek ivme biter, yeniden basmak havada etkisizdir. Zıpladıysa true.
        /// </summary>
        public static bool JumpStep(ref JumpState s, ref Vector3 v, bool held, Vector3 position, Collider self)
        {
            if (s.Hold > 0)
            {
                if (held && v.y > 0f)
                {
                    v.y += GameConfig.JumpHoldLift * Time.fixedDeltaTime;
                    s.Hold--;
                }
                else s.Hold = 0;
            }
            if (s.Cooldown > 0)
            {
                s.Cooldown--;
                return false;
            }
            if (!held || v.y >= 1f || !Grounded(position, self)) return false;
            v.y = JumpSpeed;
            s.Cooldown = JumpCooldownSteps;
            s.Hold = JumpHoldSteps;
            return true;
        }

        static readonly RaycastHit[] Hits = new RaycastHit[8];

        /// <summary>
        /// Kafa bir şeyin üstünde mi (zemin, rampa, engel, başka kafa)? Kafadan biraz küçük bir küre merkezden kısa
        /// mesafe aşağı süpürülür; kendi çarpıştırıcısı ve mermiler sayılmaz. Sunucu ve istemci tahmini aynı denetimi kullanır.
        /// </summary>
        public static bool Grounded(Vector3 position, Collider self)
        {
            const float probe = 0.45f; // kafa yarıçapı 0,5: yan duvara değen kafa duvarı "zemin" saymasın
            var n = Physics.SphereCastNonAlloc(position + Vector3.up * 0.1f, probe, Vector3.down, Hits, 0.25f, ~0,
                QueryTriggerInteraction.Ignore);
            for (var i = 0; i < n; i++)
            {
                var h = Hits[i];
                if (h.collider == self || h.normal.y < 0.5f) continue;
                if (h.collider.TryGetComponent<Projectile>(out _)) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) continue; // başta iç içe olanlar
                return true;
            }
            return false;
        }

        public static float GroundFactor(Vector3 position)
        {
            if (Physics.Raycast(position, Vector3.down, out var hit, 1.2f) &&
                hit.collider.TryGetComponent<GroundZone>(out var zone))
                return zone.SpeedFactor;
            return 1f;
        }
    }
}
