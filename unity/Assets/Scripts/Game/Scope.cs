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

        static Head OwnHead()
        {
            foreach (var h in Head.All) if (h.IsOwner && h.IsSpawned) return h;
            return null;
        }
    }
}
