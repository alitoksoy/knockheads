using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// İstemci: kafanın görünümü. Yüzü (KRK-FR-070) ya da tavuğu (KRK-FR-080) kurar; seçim, takım ya da tema
    /// değişince yeniden kurar. Elenmiş kafayı gizler ve yüzünü döndürür: kendi kafası nişan yönüne, diğerleri
    /// hareket yönüne bakar. Sunucuda kafalarda fiziksel dönme kapalıdır (ADR-008), dönüş yalnız görseldir.
    /// </summary>
    [RequireComponent(typeof(Head))]
    public sealed class HeadVisual : MonoBehaviour
    {
        const float TurnSpeed = 12f;

        Head _head;
        Renderer[] _renderers;
        Renderer[] _faceRenderers = new Renderer[0];
        Vector3 _lastPos;
        bool _shown = true, _faceHidden;
        float _jumpSoundUntil; // başkasının zıplaması: yükselişten bir kez ses (GNL-FR-050)

        void Awake()
        {
            _head = GetComponent<Head>();
            _lastPos = transform.position;
        }

        void Start()
        {
            Rebuild();
            _head.Look.OnValueChanged += OnByteChanged;
            _head.Team.OnValueChanged += OnTeamChanged;
            Theme.Changed += Rebuild;
            _head.Hp.OnValueChanged += OnHpChanged;
        }

        /// <summary>Can kaybında tavuk sesi (GNL-FR-050): vuruluşta kısa gıdak, elenince feryat.</summary>
        void OnHpChanged(int previous, int current)
        {
            if (current >= previous) return;
            var own = _head.IsOwner;
            if (current == 0) SoundFx.Play(SoundFx.Kind.DeathScream, transform.position, own ? 1f : 0.7f);
            else SoundFx.Play(SoundFx.Kind.Squawk, transform.position, own ? 0.75f : 0.45f);
        }

        void OnDestroy()
        {
            _head.Look.OnValueChanged -= OnByteChanged;
            _head.Team.OnValueChanged -= OnTeamChanged;
            Theme.Changed -= Rebuild;
            _head.Hp.OnValueChanged -= OnHpChanged;
        }

        void OnByteChanged(ushort _, ushort __) => Rebuild();
        void OnTeamChanged(byte _, byte __) => Rebuild();

        void Rebuild()
        {
            var team = GameConfig.TeamColors[_head.Team.Value % GameConfig.TeamColors.Length];
            var face = FaceBuilder.Build(transform, _head.Look.Value, Theme.Current, team);
            _faceRenderers = face.GetComponentsInChildren<Renderer>();
            _renderers = GetComponentsInChildren<Renderer>();
            foreach (var r in _renderers) if (r != null) r.enabled = _shown;
            _faceHidden = false;
        }

        void LateUpdate()
        {
            var alive = _head.Alive.Value;
            if (alive != _shown)
            {
                _renderers = GetComponentsInChildren<Renderer>(true);
                foreach (var r in _renderers) if (r != null) r.enabled = alive;
                _shown = alive;
                _faceHidden = false;
            }

            // dürbünde kendi şapkası/gözü görüşü kapatmasın
            var own = TryGetComponent<OwnerPrediction>(out var prediction);
            var hideFace = own && Scope.Active && alive;
            if (hideFace != _faceHidden)
            {
                foreach (var r in _faceRenderers) if (r != null) r.enabled = !hideFace && _shown;
                _faceHidden = hideFace;
            }

            var pos = transform.position;
            Vector3 dir;
            if (own) dir = prediction.AimDirection;
            else
            {
                dir = pos - _lastPos;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.0004f) dir = Vector3.zero; // durunca son yönde kal
            }
            // başkasının zıplaması: hızlı yükseliş (rampa tırmanışı daha yavaş, yeniden doğma ışınlanması çok hızlı)
            if (!own && alive && Time.deltaTime > 0f && Time.time >= _jumpSoundUntil)
            {
                var vy = (pos.y - _lastPos.y) / Time.deltaTime;
                if (vy > 4f && vy < 15f)
                {
                    SoundFx.Play(SoundFx.Kind.Jump, pos, 0.4f);
                    GetComponentInChildren<FaceAnimator>()?.Flap();
                    _jumpSoundUntil = Time.time + 0.6f;
                }
            }
            _lastPos = pos;

            if (dir == Vector3.zero) return;
            var target = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, 1f - Mathf.Exp(-TurnSpeed * Time.deltaTime));
        }
    }
}
