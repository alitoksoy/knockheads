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
        GUIStyle _big, _small, _center, _smallCenter, _smallCenterDark;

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
            // çentikli telefonlarda güvenli alan: gösterge yanlardan içeri alınır
            var safe = Screen.safeArea;
            _insetLeft = safe.xMin / scale;
            var insetRight = (Screen.width - safe.xMax) / scale;
            var w = Screen.width / scale - _insetLeft - insetRight;
            TouchControls.GuiWidth = Screen.width / scale;
            _groupOffsetX = _insetLeft;
            if (Scope.Active) DrawScope(Screen.width / scale); // tüm ekran, göstergenin altında
            GUI.BeginGroup(new Rect(_insetLeft, 0f, w, 720f));
            DrawHud(w, scale);
            GUI.EndGroup();
        }

        float _insetLeft;
        static float _groupOffsetX; // Ring: GUI grubunun kaydırması (döndürme merkezi için)

        /// <summary>Gösterge koordinatındaki dikdörtgeni ekran (grup dışı) gösterge koordinatına çevirir.</summary>
        Rect Outer(Rect r) => new(r.x + _insetLeft, r.y, r.width, r.height);

        void DrawHud(float w, float scale)
        {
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
            if (CameraFollow.Current == CameraFollow.Mode.Chase && !Scope.Active)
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

            if (TouchControls.Enabled) DrawTouchControls(w);

            // Gecikme: girdinin sunucuda uygulandığının bildirilmesine kadar geçen süre (RTT + kuyruk + 1 fizik adımı).
            // Transport'un istemci RTT değeri prototipte tutarsız çıktığı için gösterilmiyor.
            GUI.Label(new Rect(16, 680, w - 32, 24),
                $"Gecikme {OwnerPrediction.LastAckMs:0} ms   Düzeltme %{OwnerPrediction.CorrectionPercent:0.0}   FPS {_fps:0}", _small);
            if (!TouchControls.Enabled)
            GUI.Label(new Rect(16, 656, w - 32, 24),
                CameraFollow.Current == CameraFollow.Mode.Chase
                    ? "Takip kamerası — WASD: hareket   Fare: dön / açı   Sol tık: ateş   Sağ tık: dürbün   Tekerlek / Q-E / 1-4: mühimmat   V: yukarıdan   Esc: çık"
                    : "Yukarıdan — WASD: hareket   Fare: nişan   Tekerlek: açı   Sol tık: ateş   Sağ tık: dürbün   Q-E / 1-4 / seçiciyi sürükle: mühimmat   V: takip   Esc: çık", _small);
        }

        /// <summary>Fare göstergenin tıklanabilir bir öğesinin üzerinde mi (oradaki tık ateş sayılmaz).</summary>
        public static bool PointerOverHud { get; private set; }

        readonly System.Collections.Generic.List<Rect> _hotRects = new();

        // kaydırmalı seçici durumu
        float _slide;            // kayma animasyonu: -1…1 arası, 0'a söner (dilim aralığı cinsinden)
        int _lastSelected = -1;
        bool _dragging;
        float _dragStartX;
        bool _dragMoved;

        /// <summary>
        /// Şarjör göstergesi ve mühimmat seçici (MHM-FR-060): ortada seçili mühimmatın şarjörü büyük halka (dolu dilimler
        /// kalan atış, ortada kalan sayı; doldururken sarı yay ve kalan saniye), iki yanında önceki/sonraki mühimmat küçük
        /// ve soluk. Seçici fareyle sağa sola sürüklenerek kaydırılır (mobilde parmakla kaydırma), yandaki halkaya tıklamak
        /// o türü seçer; altındaki noktalar sırayı gösterir. Tuşlar OwnerPrediction'da.
        /// </summary>
        void DrawMagazines(Head own, OwnerPrediction pred, float w, float scale)
        {
            var mag = own.Magazine.Value;
            var sel = OwnerPrediction.SelectedWeapon;
            var n = AmmoConfig.Count;
            const float bigR = 40f, smallR = 22f, spacing = 82f, baseY = 664f;
            var cy = baseY - 44f - bigR;
            var cx = w - 22f - smallR - spacing;
            _hotRects.Clear();

            // seçim değişince kısa kayma animasyonu (en kısa yön, sarmal)
            if (_lastSelected >= 0 && _lastSelected != sel)
            {
                var d = ((sel - _lastSelected) % n + n) % n;
                _slide = d <= n / 2 ? 1f : -1f;
            }
            _lastSelected = sel;
            _slide = Mathf.MoveTowards(_slide, 0f, Time.unscaledDeltaTime * 6f);
            var shift = _slide * spacing;

            var area = new Rect(cx - spacing - smallR - 10f, cy - bigR - 14f, spacing * 2 + smallR * 2 + 20f, baseY - (cy - bigR - 14f));
            TouchControls.SelectorArea = Outer(area);
            TouchControls.SelectorTargets.Clear();
            Fill(area, new Color(0f, 0f, 0f, 0.35f));
            _hotRects.Add(new Rect(Outer(area).x * scale, area.y * scale, area.width * scale, area.height * scale));

            // yanlar: önceki ve sonraki tür (n > 2 ise ikisi de farklı)
            for (var side = -1; side <= 1; side += 2)
            {
                var t = ((sel + side) % n + n) % n;
                if (n == 2 && side == -1) continue;
                var c = new Vector2(cx + side * spacing + shift, cy + 10f);
                var usable = pred == null || pred.CanUse(t);
                DrawMagazineRing(mag, t, c, smallR, 4f, usable ? 0.55f : 0.2f, _smallCenter);
                GUI.color = new Color(1f, 1f, 1f, usable ? 0.7f : 0.3f);
                GUI.Label(new Rect(c.x - 45f, c.y + smallR + 4f, 90f, 18f), AmmoConfig.Types[t].Name, _smallCenter);
                GUI.color = Color.white;
                var hit = new Rect(c.x - smallR - 6f, c.y - smallR - 6f, smallR * 2 + 12f, smallR * 2 + 30f);
                if (usable) TouchControls.SelectorTargets.Add((Outer(hit), t));
                if (!TouchControls.Enabled && usable && pred != null && !_dragMoved && GUI.Button(hit, GUIContent.none, GUIStyle.none)) pred.SelectWeapon(t);
            }

            // orta: seçili tür
            var center = new Vector2(cx + shift, cy);
            Disc(center, bigR + 6f, new Color(0f, 0f, 0f, 0.6f));
            Ring(center, bigR + 11f, 3f, 1, 1, new Color(1f, 0.8f, 0.2f, 1f), 0f);
            DrawMagazineRing(mag, sel, center, bigR, 7f, 1f, _center);
            var name = AmmoConfig.Types[sel].Name + (sel == AmmoConfig.Heavy ? $" · {own.HeavyLeft} hak" : "");
            GUI.Label(new Rect(cx - 80f, cy + bigR + 12f, 160f, 20f), name, _smallCenterDark);

            // sıra noktaları
            var dotsX = cx - (n - 1) * 7f;
            for (var t = 0; t < n; t++)
                Disc(new Vector2(dotsX + t * 14f, baseY - 8f), 3.5f,
                    t == sel ? new Color(1f, 0.8f, 0.2f, 1f) : new Color(1f, 1f, 1f, pred == null || pred.CanUse(t) ? 0.5f : 0.2f));

            // sürükleyerek kaydırma (imleç serbestken; takip kamerasında imleç kilitli, tekerlek/tuş kullanılır)
            var e = Event.current;
            if (!TouchControls.Enabled && Cursor.lockState != CursorLockMode.Locked && pred != null)
            {
                if (e.type == EventType.MouseDown && e.button == 0 && area.Contains(e.mousePosition))
                { _dragging = true; _dragMoved = false; _dragStartX = e.mousePosition.x; }
                else if (e.type == EventType.MouseDrag && _dragging)
                {
                    var dx = e.mousePosition.x - _dragStartX;
                    if (Mathf.Abs(dx) > 36f)
                    {
                        pred.CycleWeapon(dx < 0 ? 1 : -1); // sola kaydır → sonraki gelir
                        _dragStartX = e.mousePosition.x;
                        _dragMoved = true;
                    }
                    e.Use();
                }
                else if (e.type == EventType.MouseUp && _dragging) { _dragging = false; if (_dragMoved) e.Use(); _dragMoved = false; }
            }

            var mouse = Input.mousePosition;
            var guiMouse = new Vector2(mouse.x, Screen.height - mouse.y);
            var over = false;
            if (Cursor.lockState != CursorLockMode.Locked)
                foreach (var r in _hotRects) if (r.Contains(guiMouse)) { over = true; break; }
            PointerOverHud = over;
        }

        /// <summary>Dokunmatik kontrollerin görünümü; yerleri TouchControls'a bildirilir.</summary>
        void DrawTouchControls(float w)
        {
            // ateş düğmesi: mühimmat seçicinin üstünde, sağ başparmağın altında
            var fire = new Vector2(w - 130f, 430f);
            const float fireR = 58f;
            TouchControls.FireCenter = new Vector2(fire.x + _insetLeft, fire.y);
            TouchControls.FireRadius = fireR + 10f; // parmak için biraz geniş
            var held = TouchControls.FireHeld;
            Disc(fire, fireR, held ? new Color(1f, 0.45f, 0.3f, 0.85f) : new Color(0f, 0f, 0f, 0.45f));
            Ring(fire, fireR - 4f, 4f, 1, 1, new Color(1f, 1f, 1f, held ? 1f : 0.7f), 0f);
            GUI.Label(new Rect(fire.x - fireR, fire.y - 16f, fireR * 2, 32f), "ATEŞ", _smallCenterDark);

            // dürbün düğmesi: ateş düğmesinin sol üstünde (KNT-FR-040)
            var scope = new Vector2(fire.x - 112f, fire.y - 52f);
            const float scopeR = 34f;
            TouchControls.ScopeButton = Outer(new Rect(scope.x - scopeR - 6f, scope.y - scopeR - 6f, scopeR * 2 + 12f, scopeR * 2 + 12f));
            Disc(scope, scopeR, Scope.Active ? new Color(0.2f, 0.6f, 0.3f, 0.85f) : new Color(0f, 0f, 0f, 0.45f));
            Ring(scope, scopeR - 3f, 3f, 1, 1, new Color(1f, 1f, 1f, 0.7f), 0f);
            Fill(new Rect(scope.x - 14f, scope.y - 1f, 28f, 2f), new Color(1f, 1f, 1f, 0.8f));
            Fill(new Rect(scope.x - 1f, scope.y - 14f, 2f, 28f), new Color(1f, 1f, 1f, 0.8f));
            GUI.Label(new Rect(scope.x - scopeR, scope.y + scopeR - 2f, scopeR * 2, 20f), Scope.Active ? $"{Scope.Zoom:0}×" : "dürbün", _smallCenter);

            // zıplama düğmesi: mühimmat seçicinin solunda, sağ başparmağın erişiminde (KNT-FR-050)
            var jump = new Vector2(w - 300f, 600f);
            const float jumpR = 40f;
            TouchControls.JumpCenter = new Vector2(jump.x + _insetLeft, jump.y);
            TouchControls.JumpRadius = jumpR + 10f;
            var jumping = TouchControls.JumpHeld;
            Disc(jump, jumpR, jumping ? new Color(0.3f, 0.75f, 1f, 0.85f) : new Color(0f, 0f, 0f, 0.45f));
            Ring(jump, jumpR - 3f, 3f, 1, 1, new Color(1f, 1f, 1f, 0.7f), 0f);
            GUI.Label(new Rect(jump.x - jumpR, jump.y - 22f, jumpR * 2, 24f), "▲", _smallCenterDark);
            GUI.Label(new Rect(jump.x - jumpR, jump.y - 2f, jumpR * 2, 24f), "ZIPLA", _smallCenterDark);

            // kamera düğmesi: sağ üst
            var cam = new Rect(w - 130f, 16f, 114f, 36f);
            TouchControls.CameraButton = Outer(cam);
            Fill(cam, new Color(0f, 0f, 0f, 0.45f));
            GUI.Label(cam, CameraFollow.Current == CameraFollow.Mode.Chase ? "Yukarıdan" : "Takip", _smallCenterDark);

            // sanal çubuk: dokunulunca dokunulan yerde, değilse sol altta soluk ipucu
            const float r = TouchControls.JoystickRadius;
            if (TouchControls.JoystickActive)
            {
                var o = TouchControls.JoystickOrigin - new Vector2(_insetLeft, 0f);
                var k = TouchControls.JoystickKnob - new Vector2(_insetLeft, 0f);
                Disc(o, r, new Color(0f, 0f, 0f, 0.3f));
                Ring(o, r, 3f, 1, 1, new Color(1f, 1f, 1f, 0.5f), 0f);
                Disc(k, 30f, new Color(1f, 1f, 1f, 0.75f));
            }
            else
            {
                var hint = new Vector2(150f, 540f);
                Ring(hint, r, 3f, 1, 1, new Color(1f, 1f, 1f, 0.25f), 0f);
                Disc(hint, 26f, new Color(1f, 1f, 1f, 0.2f));
                GUI.color = new Color(1f, 1f, 1f, 0.5f);
                GUI.Label(new Rect(hint.x - 100f, hint.y + r + 6f, 200f, 20f), "hareket", _smallCenter);
                GUI.Label(new Rect(w * 0.6f - 150f, 640f, 300f, 20f), "sürükle: bakış ve açı", _smallCenter);
                GUI.color = Color.white;
            }
        }

        /// <summary>Bir mühimmatın şarjör halkası: dolu dilimler ve ortada kalan atış; doldururken sarı yay ve kalan saniye.</summary>
        void DrawMagazineRing(MagazineState mag, int t, Vector2 c, float radius, float thickness, float alpha, GUIStyle textStyle)
        {
            var cap = mag.Capacity(t);
            if (cap == 0) return;
            if (radius < 30f) Disc(c, radius + 5f, new Color(0f, 0f, 0f, 0.5f * alpha + 0.2f));
            string middle;
            var reloadEnd = mag.ReloadEnd(t);
            if (reloadEnd > 0f)
            {
                var duration = Mathf.Max(0.01f, mag.ReloadDuration(t));
                var left = Mathf.Max(0f, reloadEnd - (float)NetClock.Now);
                var progress = 1f - Mathf.Clamp01(left / duration);
                Ring(c, radius, thickness, 1, 1, new Color(0.52f, 0.52f, 0.55f, alpha), 0f); // opak iz: üst üste binen parçalar çizgi yapmasın
                Ring(c, radius, thickness, 90, Mathf.FloorToInt(progress * 90), new Color(1f, 0.8f, 0.2f, 0.95f * alpha), 0f);
                middle = $"{left:0.0}";
            }
            else
            {
                var rounds = mag.Rounds(t);
                var segGap = cap > 1 ? Mathf.Min(10f, 120f / cap) : 0f;
                Ring(c, radius, thickness, cap, cap, new Color(0.52f, 0.52f, 0.55f, alpha), segGap);
                Ring(c, radius, thickness, cap, rounds, new Color(1f, 1f, 1f, 0.95f * alpha), segGap);
                middle = rounds.ToString();
            }
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(new Rect(c.x - radius, c.y - 16f, radius * 2, 32f), middle, textStyle);
            GUI.color = Color.white;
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
                    // GUIUtility.RotateAroundPivot ölçekli matriste merkezi ölçeksiz alır (ekran 720 değilse halka dağılır);
                    // döndürme ölçekten önce, grup kaydırması eklenmiş merkez çevresinde yapılır.
                    var p = new Vector3(c.x + _groupOffsetX, c.y, 0f);
                    GUI.matrix = old * Matrix4x4.Translate(p) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, start + (k + 0.5f) * stepSpan)) * Matrix4x4.Translate(-p);
                    Fill(new Rect(c.x - segW / 2f, c.y - radius, segW, thickness), color);
                }
            }
            GUI.matrix = old;
        }

        static Texture2D _disc, _scopeMask;

        /// <summary>
        /// Dürbün görünümü (KNT-FR-040): dairesel görüş, dışı karanlık; ince artı çizgileri ve kalın kenar direkleri,
        /// her 30 pikselde bir mil noktası, ortada kırmızı nokta. Altta mesafe (bakılan yöndeki ilk engel ya da kafa),
        /// yakınlaşma ve mühimmat. Nişan rakip kafadaysa nişangâh kırmızılaşır.
        /// </summary>
        void DrawScope(float fullW)
        {
            const float R = 330f;           // görüş dairesi yarıçapı (gösterge pikseli)
            var c = new Vector2(fullW / 2f, 360f);
            if (_scopeMask == null)
            {
                const int size = 256;
                _scopeMask = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                    // içi saydam, kenarda koyu halka, dışı siyah
                    var a = Mathf.Clamp01((d - 0.93f) / 0.05f);
                    px[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
                _scopeMask.SetPixels32(px);
                _scopeMask.Apply();
            }
            GUI.DrawTexture(new Rect(c.x - R, c.y - R, R * 2f, R * 2f), _scopeMask);
            Fill(new Rect(0f, 0f, c.x - R + 1f, 720f), Color.black);
            Fill(new Rect(c.x + R - 1f, 0f, fullW - (c.x + R) + 1f, 720f), Color.black);
            Fill(new Rect(c.x - R, 0f, R * 2f, c.y - R + 1f), Color.black);
            Fill(new Rect(c.x - R, c.y + R - 1f, R * 2f, 720f - (c.y + R) + 1f), Color.black);

            // bakılan yöndeki ilk şey: mesafe ve rakip kafa mı
            var distance = -1f;
            var onEnemy = false;
            var cam = Camera.main;
            Head own = null;
            foreach (var h in Head.All) if (h.IsOwner) { own = h; break; }
            if (cam != null && Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, 300f, Projectile.Layers.NoBarrier, QueryTriggerInteraction.Ignore))
            {
                distance = hit.distance;
                var head = hit.collider.GetComponentInParent<Head>();
                onEnemy = head != null && own != null && head.Team.Value != own.Team.Value && head.Alive.Value;
            }

            var line = onEnemy ? new Color(1f, 0.25f, 0.2f, 0.95f) : new Color(0.05f, 0.05f, 0.05f, 0.9f);
            const float gap = 16f, thin = 1.5f, thick = 5f;
            var post = R * 0.55f;
            // ince çizgiler
            Fill(new Rect(c.x - post, c.y - thin / 2f, post - gap, thin), line);
            Fill(new Rect(c.x + gap, c.y - thin / 2f, post - gap, thin), line);
            Fill(new Rect(c.x - thin / 2f, c.y - post, thin, post - gap), line);
            Fill(new Rect(c.x - thin / 2f, c.y + gap, thin, post - gap), line);
            // kalın kenar direkleri (üst hariç)
            Fill(new Rect(c.x - R, c.y - thick / 2f, R - post, thick), line);
            Fill(new Rect(c.x + post, c.y - thick / 2f, R - post, thick), line);
            Fill(new Rect(c.x - thick / 2f, c.y + post, thick, R - post), line);
            // mil noktaları
            for (var i = 1; i * 30f < post; i++)
            {
                var o = i * 30f;
                var r = i % 5 == 0 ? 3.5f : 2.2f;
                Disc(new Vector2(c.x - o, c.y), r, line);
                Disc(new Vector2(c.x + o, c.y), r, line);
                Disc(new Vector2(c.x, c.y + o), r, line);
                Disc(new Vector2(c.x, c.y - o), r, line);
            }
            // merkez
            Disc(c, 2.5f, new Color(1f, 0.15f, 0.1f, 1f));

            // atış açısıyla düşüş noktası: görüş düz kalır, mermi nereye inecekse orada işaret (yükseltme / tutma)
            var pitchDeg = 0f;
            if (own != null && own.TryGetComponent<OwnerPrediction>(out var pred))
            {
                pitchDeg = pred.Pitch;
                if (cam != null && Scope.PredictImpact(own, pred, out var impact, out var impactCol))
                {
                    var sp = cam.WorldToScreenPoint(impact);
                    if (sp.z > 0f)
                    {
                        var k = Screen.height / 720f;
                        var ip = new Vector2(sp.x / k, (Screen.height - sp.y) / k);
                        ip = c + Vector2.ClampMagnitude(ip - c, R - 14f); // dairenin dışına taşmasın
                        var ih = impactCol != null ? impactCol.GetComponentInParent<Head>() : null;
                        var hitsEnemy = ih != null && ih.Team.Value != own.Team.Value && ih.Alive.Value;
                        var col = hitsEnemy ? new Color(1f, 0.2f, 0.15f, 1f) : new Color(1f, 0.6f, 0.1f, 1f);
                        var go = _groupOffsetX; _groupOffsetX = 0f; // grup dışında çiziliyor
                        Ring(ip, 10f, 2.5f, 1, 1, col, 0f);
                        _groupOffsetX = go;
                        Disc(ip, 2.5f, col);
                        Fill(new Rect(c.x - 22f, ip.y - 1f, 44f, 2f), col); // dikey çizgide tutma işareti
                        var d = Vector3.Distance(cam.transform.position, impact);
                        GUI.color = col;
                        GUI.Label(new Rect(ip.x + 16f, ip.y - 12f, 160f, 24f), $"{d:0} m", _small);
                        GUI.color = Color.white;
                    }
                }
            }

            var sel = OwnerPrediction.SelectedWeapon;
            var info = $"{Scope.Zoom:0}×   açı {pitchDeg:0}°   hedef {(distance >= 0f ? $"{distance:0} m" : "— m")}   {AmmoConfig.Types[sel].Name}";
            if (own != null)
            {
                var m = own.Magazine.Value;
                info += m.ReloadEnd(sel) > 0f ? "  dolduruluyor" : $"  {m.Rounds(sel)}/{m.Capacity(sel)}";
            }
            GUI.color = onEnemy ? new Color(1f, 0.4f, 0.35f) : new Color(0.85f, 1f, 0.85f);
            // alt direğin sağında (direğe binmesin)
            GUI.Label(new Rect(c.x + 14f, c.y + R * 0.62f, 300f, 24f), info, _small);
            GUI.color = Color.white;
        }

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
            _smallCenterDark = new GUIStyle(_smallCenter) { fontStyle = FontStyle.Bold };
            _smallCenterDark.normal.textColor = Color.white; // renk GUI.color ile verilir
        }
    }
}
