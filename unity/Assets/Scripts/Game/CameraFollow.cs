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
            RefreshCursor();
        }

        /// <summary>
        /// Takip modunda ve dürbünde fare imleci kilitlenir: fare hareketi kafayı döndürür.
        /// Dokunmatikte imleç yok; masaüstü -touch denemesinde fare parmak yerine geçtiği için kilitlenmez.
        /// </summary>
        public static void RefreshCursor()
        {
            var lockCursor = (Current == Mode.Chase || Scope.Active) && !TouchControls.Enabled;
            Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockCursor;
        }

        const float EyeHeight = 0.35f;
        float _baseFov = -1f;
        Camera _cam;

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
                // haritanın tamamı görünsün (OYN-FR-080: harita boyu değişir)
                var k = ArenaBuilder.Current != null ? ArenaBuilder.Current.Size / 60f : 1f;
                transform.position = Vector3.SmoothDamp(transform.position, Overview * k, ref _velocity, SmoothTime);
                transform.rotation = Quaternion.LookRotation(-Overview, Vector3.up);
                return;
            }

            // Elenince son yerde bekle; yeniden doğunca yeni konuma kay
            if (own.Alive.Value) _focus = own.transform.position;

            // Dürbün: kafanın gözünden bakılan yöne ve atış açısına, yakınlaşarak (KNT-FR-040)
            _cam ??= GetComponent<Camera>();
            if (_baseFov < 0f) _baseFov = _cam.fieldOfView;
            var targetFov = Scope.Active ? FovFor(_baseFov, Scope.Zoom) : _baseFov;
            _cam.fieldOfView = Mathf.MoveTowards(_cam.fieldOfView, targetFov, 200f * Time.deltaTime);
            _cam.nearClipPlane = Scope.Active ? 0.6f : 0.3f; // kendi kafasının içi görünmesin
            if (Scope.Active && own.TryGetComponent<OwnerPrediction>(out var sp))
            {
                transform.position = _focus + Vector3.up * EyeHeight;
                // görüş düz kalır: atış açısı görüşü kaldırmaz, merminin düşeceği yer nişangâhta işaretlenir
                transform.rotation = Quaternion.Euler(Scope.ViewDown, sp.Yaw, 0f);
                _velocity = Vector3.zero;
                return;
            }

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

        /// <summary>Yakınlaşma oranı için görüş açısı (dikey FOV, açı değil tanjant ölçeklenir).</summary>
        public static float FovFor(float baseFov, float zoom) =>
            2f * Mathf.Atan(Mathf.Tan(baseFov * 0.5f * Mathf.Deg2Rad) / zoom) * Mathf.Rad2Deg;
    }
}
