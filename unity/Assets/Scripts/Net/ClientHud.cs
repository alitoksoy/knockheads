using Knockheads.Game;
using Unity.Netcode;
using UnityEngine;

namespace Knockheads.Net
{
    /// <summary>Grafik istemcinin göstergesi: can, ağır mermi, skor, ağ ve tahmin bilgisi, kontroller.</summary>
    public sealed class ClientHud : MonoBehaviour
    {
        public NetworkManager Nm { get; set; }

        float _fps, _deadSince = -1;
        GUIStyle _big, _small, _center;

        void Update()
        {
            _fps = Mathf.Lerp(_fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f), 0.05f);
            if (Input.GetKeyDown(KeyCode.Escape)) Application.Quit();
        }

        void OnGUI()
        {
            if (Nm == null || !Nm.IsConnectedClient) return;
            Styles();
            var scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var w = Screen.width / scale;

            Head own = null;
            int score0 = 0, score1 = 0;
            foreach (var h in Head.All)
            {
                if (h.IsOwner) own = h;
                if (h.Team.Value == 0) score0 += h.Kills.Value; else score1 += h.Kills.Value;
            }

            GUI.Label(new Rect(0, 8, w, 34), $"{GameConfig.TeamNames[0]} {score0}  –  {score1} {GameConfig.TeamNames[1]}", _center);

            if (own == null)
            {
                GUI.Label(new Rect(0, 300, w, 40), "Kafa bekleniyor…", _center);
                return;
            }

            var team = own.Team.Value;
            GUI.color = GameConfig.TeamColors[team];
            GUI.Label(new Rect(16, 12, 400, 30), $"Takım {GameConfig.TeamNames[team]}", _big);
            GUI.color = Color.white;
            GUI.Label(new Rect(16, 42, 600, 30), $"Can {own.Hp.Value}/{GameConfig.MaxHp}   Ağır mermi {own.HeavyLeft}   Vuruş {own.Kills.Value}", _big);
            var pitch = own.TryGetComponent<OwnerPrediction>(out var pred) ? pred.Pitch : 0f;
            GUI.Label(new Rect(16, 72, 400, 30), $"Atış açısı {pitch:0}°", _small);
            if (CameraFollow.Current == CameraFollow.Mode.Chase)
            {
                // nişangah: koyu gölgeli, açık zeminde de görünsün
                GUI.color = Color.black;
                GUI.Label(new Rect(w / 2f - 19, 360 - 23, 40, 40), "+", _center);
                GUI.color = Color.white;
                GUI.Label(new Rect(w / 2f - 20, 360 - 24, 40, 40), "+", _center);
            }

            if (!own.Alive.Value)
            {
                if (_deadSince < 0) _deadSince = Time.time;
                var left = Mathf.Max(0f, GameConfig.RespawnDelay - (Time.time - _deadSince));
                GUI.Label(new Rect(0, 300, w, 40), $"Elendin — {left:0} sn sonra yeniden doğuyorsun", _center);
            }
            else _deadSince = -1;

            // Gecikme: girdinin sunucuda uygulandığının bildirilmesine kadar geçen süre (RTT + kuyruk + 1 fizik adımı).
            // Transport'un istemci RTT değeri prototipte tutarsız çıktığı için gösterilmiyor.
            GUI.Label(new Rect(16, 680, w - 32, 24),
                $"Gecikme {OwnerPrediction.LastAckMs:0} ms   Düzeltme %{OwnerPrediction.CorrectionPercent:0.0}   FPS {_fps:0}", _small);
            GUI.Label(new Rect(16, 656, w - 32, 24),
                CameraFollow.Current == CameraFollow.Mode.Chase
                    ? "Takip kamerası — WASD: hareket   Fare: dön / açı   Sol tık: ateş   Sağ tık: ağır mermi   V: yukarıdan görünüm   Esc: çık"
                    : "Yukarıdan — WASD: hareket   Fare: nişan   Tekerlek: açı   Sol tık: ateş   Sağ tık: ağır mermi   V: takip kamerası   Esc: çık", _small);
        }

        void Styles()
        {
            if (_big != null) return;
            _big = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 14 };
            _center = new GUIStyle(_big) { alignment = TextAnchor.MiddleCenter, fontSize = 24 };
            _big.normal.textColor = _small.normal.textColor = _center.normal.textColor = Color.white;
        }
    }
}
