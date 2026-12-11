using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// İstemci: kafanın görünümü. Elenmiş kafayı gizler ve yüzünü döndürür: kendi kafası nişan yönüne,
    /// diğerleri hareket yönüne bakar. Sunucuda kafalarda fiziksel dönme kapalıdır (ADR-008), dönüş yalnız görseldir.
    /// </summary>
    [RequireComponent(typeof(Head))]
    public sealed class HeadVisual : MonoBehaviour
    {
        const float TurnSpeed = 12f;

        Head _head;
        Renderer[] _renderers;
        Vector3 _lastPos;
        bool _shown = true;

        void Awake()
        {
            _head = GetComponent<Head>();
            _renderers = GetComponentsInChildren<Renderer>();
            _lastPos = transform.position;
        }

        void LateUpdate()
        {
            var alive = _head.Alive.Value;
            if (alive != _shown)
            {
                foreach (var r in _renderers) r.enabled = alive;
                _shown = alive;
            }

            var pos = transform.position;
            Vector3 dir;
            if (TryGetComponent<OwnerPrediction>(out var own)) dir = own.AimDirection;
            else
            {
                dir = pos - _lastPos;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.0004f) dir = Vector3.zero; // durunca son yönde kal
            }
            _lastPos = pos;

            if (dir == Vector3.zero) return;
            var target = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, 1f - Mathf.Exp(-TurnSpeed * Time.deltaTime));
        }
    }
}
