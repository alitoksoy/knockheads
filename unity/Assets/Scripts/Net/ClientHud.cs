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
        GUIStyle _big, _small, _center, _smallCenter;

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
            DrawMagazines(own, w);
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

        /// <summary>Şarjör göstergesi (MHM-FR-060): her mühimmat türü için halka. Dolu dilimler kalan atışları,
        /// doldurulurken dolan yay ilerlemeyi gösterir; ortada kalan atış ya da kalan doldurma süresi yazar.</summary>
        void DrawMagazines(Head own, float w)
        {
            var mag = own.Magazine.Value;
            const float radius = 38f, gap = 22f;
            var cx = w - 16f - radius;
            for (var t = AmmoConfig.Count - 1; t >= 0; t--)
            {
                var cap = mag.Capacity(t);
                if (cap == 0) continue;
                var center = new Vector2(cx, 618f);
                var usable = t != AmmoConfig.Heavy || own.HeavyLeft > 0;
                var alpha = usable ? 1f : 0.35f;

                Disc(center, radius + 6f, new Color(0f, 0f, 0f, 0.55f)); // okunurluk için koyu zemin
                var reloadEnd = mag.ReloadEnd(t);
                string middle;
                if (reloadEnd > 0f && usable)
                {
                    var duration = Mathf.Max(0.01f, mag.ReloadDuration(t));
                    var left = Mathf.Max(0f, reloadEnd - (float)NetClock.Now);
                    var progress = 1f - Mathf.Clamp01(left / duration);
                    Ring(center, radius, 1, 1, new Color(0.52f, 0.52f, 0.55f, 1f), 0f); // opak: üst üste binen parçalar çizgi yapmasın
                    Ring(center, radius, 90, Mathf.FloorToInt(progress * 90), new Color(1f, 0.8f, 0.2f, 0.95f), 0f);
                    middle = $"{left:0.0}";
                }
                else
                {
                    var rounds = mag.Rounds(t);
                    var segGap = cap > 1 ? Mathf.Min(10f, 120f / cap) : 0f;
                    Ring(center, radius, cap, cap, new Color(0.52f, 0.52f, 0.55f, alpha), segGap);
                    Ring(center, radius, cap, rounds, new Color(1f, 1f, 1f, 0.95f * alpha), segGap);
                    middle = rounds.ToString();
                }

                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(new Rect(center.x - radius, center.y - 16, radius * 2, 32), middle, _center);
                var label = AmmoConfig.Types[t].Name + (t == AmmoConfig.Heavy ? $" · {own.HeavyLeft} hak" : "");
                GUI.Label(new Rect(center.x - 60, center.y + radius + 6, 120, 20), label, _smallCenter);
                GUI.color = Color.white;
                cx -= radius * 2 + gap;
            }
        }

        /// <summary>Halkayı n dilime böler, saat 12'den saat yönünde ilk "lit" dilimi çizer.
        /// Her dilim yaklaşık 4°'lik küçük parçalarla çizilir; dilimler arasında gapDeg derece boşluk kalır.</summary>
        static void Ring(Vector2 c, float radius, int n, int lit, Color color, float gapDeg)
        {
            const float thickness = 7f, stepDeg = 4f;
            var old = GUI.matrix;
            var slice = 360f / n;
            for (var i = 0; i < lit; i++)
            {
                var start = i * slice + gapDeg / 2f;
                var span = slice - gapDeg;
                var steps = Mathf.Max(1, Mathf.CeilToInt(span / stepDeg));
                var stepSpan = span / steps;
                var segW = 2f * Mathf.PI * radius * stepSpan / 360f + 1f; // komşu parçalar hafif üst üste
                for (var k = 0; k < steps; k++)
                {
                    GUI.matrix = old;
                    GUIUtility.RotateAroundPivot(start + (k + 0.5f) * stepSpan, c);
                    Fill(new Rect(c.x - segW / 2f, c.y - radius, segW, thickness), color);
                }
            }
            GUI.matrix = old;
        }

        static Texture2D _disc;

        static void Disc(Vector2 c, float radius, Color color)
        {
            if (_disc == null)
            {
                const int size = 128;
                _disc = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                var px = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(size / 2f - d) * 255));
                }
                _disc.SetPixels32(px);
                _disc.Apply();
            }
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(c.x - radius, c.y - radius, radius * 2, radius * 2), _disc);
            GUI.color = old;
        }

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        void Styles()
        {
            if (_big != null) return;
            _big = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 14 };
            _center = new GUIStyle(_big) { alignment = TextAnchor.MiddleCenter, fontSize = 24 };
            _smallCenter = new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter };
            _big.normal.textColor = _small.normal.textColor = _center.normal.textColor = _smallCenter.normal.textColor = Color.white;
        }
    }
}
