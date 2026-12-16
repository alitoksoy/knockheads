using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Odaklı nişan / dürbün (YGD KNT-FR-040, değerler AK-018 önerisi): masaüstünde sağ tık basılıyken, dokunmatikte
    /// dürbün düğmesiyle aç / kapat. Görüş kafanın gözünden bakılan yöne yakınlaşır (Gelişmiş mühimmatta 4×, diğerlerinde
    /// 2×), bakış hassasiyeti yakınlaşma oranında azalır, hareket %60'a düşer. Nişangâhı ClientHud çizer.
    /// </summary>
    public static class Scope
    {
        public const float MoveFactorScoped = 0.6f;

        /// <summary>Dürbün görüşünün aşağı eğimi (derece): yakın zemin de görünsün.</summary>
        public const float ViewDown = 2f;

        public static bool Active { get; private set; }
        static bool _touchOn;

        /// <summary>Deneme: <c>-scope</c> istemci argümanıyla dürbün hep açık.</summary>
        public static bool ForceForTest;

        /// <summary>Hedef yakınlaşma (dürbün kapalıyken 1).</summary>
        public static float Zoom => Active ? TargetZoom : 1f;

        public static float TargetZoom => OwnerPrediction.SelectedWeapon == AmmoConfig.Advanced ? 4f : 2f;

        public static float MoveFactor => Active ? MoveFactorScoped : 1f;

        public static void UpdateInput()
        {
            if (TouchControls.ConsumeScopeToggle()) _touchOn = !_touchOn;
            var own = OwnHead();
            var want = (ForceForTest || (TouchControls.Enabled ? _touchOn : Input.GetMouseButton(1))) && own != null && own.Alive.Value;
            if (own != null && !own.Alive.Value) _touchOn = false; // elenince dürbün kapanır
            if (want != Active)
            {
                Active = want;
                Debug.Log($"[Client] dürbün {(want ? $"açık {TargetZoom:0}×" : "kapalı")}");
                CameraFollow.RefreshCursor();
            }
        }

        /// <summary>
        /// Seçili mühimmat ve atış açısıyla merminin ilk çarpacağı yer (zemin, engel ya da kafa). Sunucudaki atışla aynı
        /// yön ve hız (oyuncunun hızı eklenir); yerçekimi, sürtünmesiz. Bulunamazsa false.
        /// </summary>
        public static bool PredictImpact(Head own, OwnerPrediction pred, out Vector3 point, out Collider hitCollider)
        {
            point = default;
            hitCollider = null;
            var dir = Head.ShotDirection(pred.AimDirection, pred.Pitch);
            var p = own.transform.position + dir * 1.05f;
            var v = dir * GameConfig.ProjectileSpeed * AmmoConfig.Types[OwnerPrediction.SelectedWeapon].SpeedMultiplier
                    + pred.PredictedVelocity;
            const float dt = 0.03f;
            var g = Physics.gravity;
            for (var t = 0f; t < 4f; t += dt)
            {
                var step = v * dt + 0.5f * dt * dt * g;
                if (Physics.SphereCast(p, 0.45f, step.normalized, out var hit, step.magnitude, Projectile.Layers.NoBarrier, QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<Head>() != own)
                {
                    point = p + step.normalized * hit.distance;
                    hitCollider = hit.collider;
                    return true;
                }
                p += step;
                v += g * dt;
                if (p.y < 0.5f && v.y < 0f) { point = new Vector3(p.x, 0.5f, p.z); return true; } // zemin
            }
            return false;
        }

        static Head OwnHead()
        {
            foreach (var h in Head.All) if (h.IsOwner && h.IsSpawned) return h;
            return null;
        }
    }
}
