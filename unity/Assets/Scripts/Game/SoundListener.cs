using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Ses dinleyicisi (GNL-FR-050): kendi kafanın yerinde, kameranın yönünde; kameradaki dinleyiciyi kapatır.
    /// <see cref="SoundFx"/> oluşturur.
    /// </summary>
    public sealed class SoundListener : MonoBehaviour
    {
        void Awake()
        {
            var cam = Camera.main;
            if (cam != null && cam.TryGetComponent<AudioListener>(out var other)) other.enabled = false;
            gameObject.AddComponent<AudioListener>();
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null && cam.TryGetComponent<AudioListener>(out var other) && other.enabled) other.enabled = false;
            OwnerPrediction own = null;
            foreach (var h in Head.All)
                if (h != null && h.IsOwner && h.TryGetComponent(out own)) break;
            var pos = own != null ? own.transform.position : cam != null ? cam.transform.position : Vector3.zero;
            transform.SetPositionAndRotation(pos, cam != null ? cam.transform.rotation : Quaternion.identity);
        }
    }
}
