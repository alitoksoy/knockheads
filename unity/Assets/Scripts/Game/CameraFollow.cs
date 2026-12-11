using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>İstemci: kamera kendi kafasını yukarıdan, sabit açıyla izler; kafa yoksa arenayı gösterir.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFollow : MonoBehaviour
    {
        static readonly Vector3 Offset = new(0f, 14f, -10f);
        static readonly Vector3 Overview = new(0f, 45f, -40f);
        const float SmoothTime = 0.12f;

        Vector3 _velocity;
        Vector3 _focus;

        void LateUpdate()
        {
            Head own = null;
            foreach (var h in Head.All) if (h.IsOwner && h.IsSpawned) { own = h; break; }

            Vector3 desired;
            if (own != null)
            {
                // Elenince son yerde bekle; yeniden doğunca yeni konuma kay
                if (own.Alive.Value) _focus = own.transform.position;
                desired = _focus + Offset;
            }
            else desired = Overview;

            transform.position = Vector3.SmoothDamp(transform.position, desired, ref _velocity, SmoothTime);
            // Sabit açı: ekranın yukarısı her zaman +z, böylece WASD dünya eksenleriyle aynı kalır
            var offset = own != null ? Offset : Overview;
            transform.rotation = Quaternion.LookRotation(-offset, Vector3.up);
        }
    }
}
