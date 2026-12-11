using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// İstemci kamerası, iki mod (V ile geçiş):
    /// Yukarıdan: kendi kafayı sabit açıyla izler, ekranın yukarısı hep +z (WASD dünya eksenleri, fare nişan noktası).
    /// Takip: kafanın hemen arkasından ve üstünden, baktığı yöne bakar (fare yatayda döndürür, W ileri).
    /// Kafa yoksa arenayı gösterir.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFollow : MonoBehaviour
    {
        public enum Mode { TopDown, Chase }

        public static Mode Current = Mode.TopDown;

        static readonly Vector3 TopDownOffset = new(0f, 14f, -10f);
        static readonly Vector3 Overview = new(0f, 45f, -40f);
        static readonly Vector3 ChaseOffset = new(0f, 2.2f, -4.2f); // kafanın yerel ekseninde: üstte ve arkada
        const float ChasePitch = 14f;
        const float SmoothTime = 0.12f;

        Vector3 _velocity;
        Vector3 _focus;

        public static void SetMode(Mode mode)
        {
            if (mode != Current) Debug.Log($"[Client] kamera: {mode}");
            Current = mode;
            // Takip modunda fare imleci kilitlenir: fare yatay hareketi kafayı döndürür
            // dokunmatikte imleç yok; masaüstü -touch denemesinde fare parmak yerine geçtiği için kilitlenmez
            var lockCursor = mode == Mode.Chase && !TouchControls.Enabled;
            Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockCursor;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.V)) Debug.Log("[Client] V tuşu");
            if (TouchControls.ConsumeCameraToggle()) SetMode(Current == Mode.TopDown ? Mode.Chase : Mode.TopDown);
            if (Input.GetKeyDown(KeyCode.V)) SetMode(Current == Mode.TopDown ? Mode.Chase : Mode.TopDown);
        }

        void LateUpdate()
        {
            Head own = null;
            foreach (var h in Head.All) if (h.IsOwner && h.IsSpawned) { own = h; break; }

            if (own == null)
            {
                transform.position = Vector3.SmoothDamp(transform.position, Overview, ref _velocity, SmoothTime);
                transform.rotation = Quaternion.LookRotation(-Overview, Vector3.up);
                return;
            }

            // Elenince son yerde bekle; yeniden doğunca yeni konuma kay
            if (own.Alive.Value) _focus = own.transform.position;

            if (Current == Mode.Chase && own.TryGetComponent<OwnerPrediction>(out var pred))
            {
                // Dönüş fareye anında uymalı: yumuşatma yok (kafanın konumu zaten tahminle yumuşak)
                var yaw = Quaternion.Euler(0f, pred.Yaw, 0f);
                transform.position = _focus + yaw * ChaseOffset;
                // Atış açısı arttıkça kamera da biraz yukarı bakar
                transform.rotation = yaw * Quaternion.Euler(ChasePitch - pred.Pitch * 0.6f, 0f, 0f);
                _velocity = Vector3.zero;
                return;
            }

            transform.position = Vector3.SmoothDamp(transform.position, _focus + TopDownOffset, ref _velocity, SmoothTime);
            transform.rotation = Quaternion.LookRotation(-TopDownOffset, Vector3.up);
        }
    }
}
