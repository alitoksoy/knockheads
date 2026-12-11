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
        GUIStyle _big, _small, _center, _smallCenter, _midCenter;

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
            DrawMagazines(own, pred, w, scale);
            if (CameraFollow.Current == CameraFollow.Mode.Chase)
            {
                // nişangah: koyu gölgeli, açık zeminde de görünsün
                GUI.color = Color.black;
                GUI.Label(new Rect(w / 2f - 19, 360 - 23, 40, 40), "+", _center);
                GUI.color = Color.white;
                GUI.Label(new Rect(w / 2f - 20, 360 - 24, 40, 40), "+", _center);
                var sel = OwnerPrediction.SelectedWeapon;
                var m = own.Magazine.Value;
                var info = m.ReloadEnd(sel) > 0f ? "dolduruluyor" : $"{m.Rounds(sel)}/{m.Capacity(sel)}";
                GUI.color = new Color(1f, 1f, 1f, 0.85f);
                GUI.Label(new Rect(w / 2f - 100, 384, 200, 20), $"{AmmoConfig.Types[sel].Name}  {info}", _smallCenter);
                GUI.color = Color.white;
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
                    ? "Takip kamerası — WASD: hareket   Fare: dön / açı   Sol tık: ateş   Sağ tık / Q / tekerlek / 1-2: silah   V: yukarıdan   Esc: çık"
                    : "Yukarıdan — WASD: hareket   Fare: nişan   Tekerlek: açı   Sol tık: ateş   Sağ tık / Q / 1-2 / halkaya tık: silah   V: takip   Esc: çık", _small);
        }

        /// <summary>Fare göstergenin tıklanabilir bir öğesinin üzerinde mi (oradaki tık ateş sayılmaz).</summary>
        public static bool PointerOverHud { get; private set; }

        readonly System.Collections.Generic.List<Rect> _hotRects = new();

        /// <summary>Şarjör göstergesi (MHM-FR-060): seçili mühimmat büyük halka, diğerleri yanında küçük halka.
        /// Dolu dilimler kalan atışları, ortadaki sayı kalan atışı (doldururken kalan saniyeyi) gösterir.
        /// Küçük halkaya tıklamak o türü seçer; tuşlar OwnerPrediction'da.</summary>
        void DrawMagazines(Head own, OwnerPrediction pred, float w, float scale)
        {
            var mag = own.Magazine.Value;
            var selected = OwnerPrediction.SelectedWeapon;
            const float bigR = 40f, smallR = 24f, gap = 18f, baseY = 660f;
            var right = w - 22f;
            _hotRects.Clear();

            // önce seçili, sonra diğerleri sağdan sola
            var order = new System.Collections.Generic.List<int> { selected };
            for (var t = 0; t < AmmoConfig.Count; t++) if (t != selected) order.Add(t);

            foreach (var t in order)
            {
                var cap = mag.Capacity(t);
                if (cap == 0) continue;
                var isSel = t == selected;
                var radius = isSel ? bigR : smallR;
                var center = new Vector2(right - radius, baseY - 30f - radius);
                var usable = pred == null || pred.CanUse(t);
                var alpha = usable ? (isSel ? 1f : 0.8f) : 0.3f;

                Disc(center, radius + 6f, new Color(0f, 0f, 0f, 0.6f));
                if (isSel) Ring(center, radius + 11f, 3f, 1, 1, new Color(1f, 0.8f, 0.2f, 1f), 0f); // seçili: ince sarı çerçeve
                var reloadEnd = mag.ReloadEnd(t);
                string middle;
                if (reloadEnd > 0f && usable)
                {
                    var duration = Mathf.Max(0.01f, mag.ReloadDuration(t));
                    var left = Mathf.Max(0f, reloadEnd - (float)NetClock.Now);
                    var progress = 1f - Mathf.Clamp01(left / duration);
                    Ring(center, radius, isSel ? 7f : 5f, 1, 1, new Color(0.52f, 0.52f, 0.55f, 1f), 0f); // opak: üst üste binen parçalar çizgi yapmasın
                    Ring(center, radius, isSel ? 7f : 5f, 90, Mathf.FloorToInt(progress * 90), new Color(1f, 0.8f, 0.2f, 0.95f), 0f);
                    middle = $"{left:0.0}";
                }
                else
                {
                    var rounds = mag.Rounds(t);
                    var segGap = cap > 1 ? Mathf.Min(10f, 120f / cap) : 0f;
                    Ring(center, radius, isSel ? 7f : 5f, cap, cap, new Color(0.52f, 0.52f, 0.55f, alpha), segGap);
                    Ring(center, radius, isSel ? 7f : 5f, cap, rounds, new Color(1f, 1f, 1f, 0.95f * alpha), segGap);
                    middle = rounds.ToString();
                }

                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(new Rect(center.x - radius, center.y - 16, radius * 2, 32), middle, isSel ? _center : _midCenter);
                var label = $"{t + 1}  {AmmoConfig.Types[t].Name}" + (t == AmmoConfig.Heavy ? $" · {own.HeavyLeft} hak" : "");
                GUI.Label(new Rect(center.x - 70, baseY - 18f, 140, 20), label, _smallCenter);
                GUI.color = Color.white;

                var hit = new Rect(center.x - radius - 8, center.y - radius - 8, radius * 2 + 16, baseY + 4f - (center.y - radius - 8));
                _hotRects.Add(new Rect(hit.x * scale, hit.y * scale, hit.width * scale, hit.height * scale));
                if (!isSel && pred != null && GUI.Button(hit, GUIContent.none, GUIStyle.none)) pred.SelectWeapon(t);

                right = center.x - radius - gap - 16f;
            }

            var mouse = Input.mousePosition;
            var guiMouse = new Vector2(mouse.x, Screen.height - mouse.y);
            var over = false;
            if (Cursor.lockState != CursorLockMode.Locked)
                foreach (var r in _hotRects) if (r.Contains(guiMouse)) { over = true; break; }
            PointerOverHud = over;
        }

        /// <summary>Halkayı n dilime böler, saat 12'den saat yönünde ilk "lit" dilimi çizer.
        /// Her dilim yaklaşık 4°'lik küçük parçalarla çizilir; dilimler arasında gapDeg derece boşluk kalır.</summary>
        static void Ring(Vector2 c, float radius, float thickness, int n, int lit, Color color, float gapDeg)
        {
            const float stepDeg = 4f;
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
            _midCenter = new GUIStyle(_center) { fontSize = 16 };
            _big.normal.textColor = _small.normal.textColor = _center.normal.textColor = _smallCenter.normal.textColor = Color.white;
            _midCenter.normal.textColor = Color.white;
        }
    }
}
