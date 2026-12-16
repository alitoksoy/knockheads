using System.Collections.Generic;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// İstemci: kendi kafasının tahmini ve uzlaştırması (YTD ADR-008, YGD GNL-NFR-030).
    /// Her fizik adımında girdi üretir (prototipte otopilot), sunucuya sıra numarasıyla gönderir ve aynı hareket
    /// formülüyle (<see cref="Movement"/>) kafayı hemen yürütür. Sunucu "şu girdiyi uyguladım, durum bu" dediğinde o
    /// sıradaki tahminle karşılaştırır; fark eşiği aşarsa sunucu durumundan sonraki girdileri yeniden oynatır.
    /// Ekrandaki sıçrama <see cref="SmoothTime"/> içinde yumuşatılır.
    /// Tahmin yalnız sabit engelleri bilir; diğer kafalarla ve mermilerle itişme sunucudan düzeltme olarak gelir.
    /// </summary>
    [RequireComponent(typeof(Head))]
    public sealed class OwnerPrediction : MonoBehaviour
    {
        const int History = 256;
        const float CorrectThreshold = 0.1f;   // m; altı yuvarlama ve küçük sapma sayılır
        const float TeleportDistance = 5f;     // ölüm/doğma: ölçüme katılmaz, doğrudan atlanır
        const float SmoothTime = 0.1f;
        const float BounceThreshold = 2f;      // Unity varsayılanı: bunun altındaki çarpmada sekme yok
        const float Bounciness = 0.6f;

        Head _head;
        SphereCollider _collider;
        float _damping;

        bool _active;
        uint _seq, _resyncSeq;
        Vector3 _pos, _vel, _visualOffset;
        readonly InputFrame[] _inputs = new InputFrame[History];
        readonly Vector3[] _predicted = new Vector3[History];
        readonly int[] _cooldownAt = new int[History]; // zıplama bekleme sayacı, adımdan sonra (yeniden oynatma için)
        int _jumpCooldown;
        int _jumpLatch; // kısa dokunuş/tuş: zıplama birkaç adım istenir, sunucu yerde gördüğü ilk adımda uygular
        readonly float[] _sentAt = new float[History];
        readonly Collider[] _overlaps = new Collider[16];

        /// <summary>Grafik istemcide true: girdi klavye ve fareden okunur; false ise otopilot (ölçüm koşuları).</summary>
        public static bool Human;

        /// <summary>Kafanın baktığı yön (görsel için).</summary>
        public Vector3 AimDirection { get; private set; } = Vector3.forward;

        /// <summary>Takip kamerasında bakış açısı (derece, y ekseni çevresinde); fare yatay hareketiyle değişir.</summary>
        public float Yaw { get; private set; }

        public static float MouseSensitivity = 2.5f;

        /// <summary>Son gönderilen girdinin sıra numarası (tick paketindeki 16 bitlik sırayı açmak için).</summary>
        public uint CurrentSeq => _seq;

        /// <summary>Atış yükselme açısı (derece): takip kamerasında fare dikey, yukarıdan görünümde fare tekerleği.</summary>
        public float Pitch { get; private set; }

        /// <summary>Kendi kafanın tahmin edilen hızı (dürbün düşüş tahmini için).</summary>
        public Vector3 PredictedVelocity => _vel;

        public static float LastAckMs { get; private set; }
        public static float CorrectionPercent => _states > 0 ? 100f * _corrections / _states : 0f;

        // otopilot
        Head _target;
        float _nextRetarget, _strafeSign = 1f;

        // ölçümler
        static int _inputsSent, _states, _corrections, _bigErrors, _bigCorrLogged, _heightCorrections;
        public static int LocalJumps { get; private set; }
        const float HeightThreshold = 0.3f; // m; yükseklik tahmini bunun üstünde saparsa da uzlaştırılır
        static double _errSum, _ackSum, _corrSum;
        static float _errMax, _ackMax;
        static readonly List<float> Errors = new();

        public static string Summary()
        {
            if (_states == 0) return "[PredictionSummary] durum yok";
            Errors.Sort();
            var p95 = Errors.Count > 0 ? Errors[(int)(Errors.Count * 0.95f)] : 0;
            return "[PredictionSummary] " +
                   $"inputs={_inputsSent} states={_states} ack_ms_avg={_ackSum / _states * 1000:0} ack_ms_max={_ackMax * 1000:0} " +
                   $"err_m_avg={_errSum / _states:0.000} err_m_p95={p95:0.000} err_m_max={_errMax:0.00} " +
                   $"corrections={_corrections} ({100.0 * _corrections / _states:0.0}%) corr_m_avg={(_corrections > 0 ? _corrSum / _corrections : 0):0.00} " +
                   $"over_1m={_bigErrors} height_corrections={_heightCorrections} jumps={LocalJumps}";
        }

        void Awake()
        {
            _head = GetComponent<Head>();
            _collider = GetComponent<SphereCollider>();
            _damping = GetComponent<Rigidbody>().linearDamping;
        }

        void FixedUpdate()
        {
            if (!_head.IsSpawned || !_head.Alive.Value) { _active = false; return; }
            if (!_active) return; // ilk sunucu durumunu bekle

            if (!Human && Random.value < 0.01f) _jumpLatch = JumpLatchSteps; // otopilot ara sıra zıplar
            var input = Human ? ReadHuman() : AutoPilot();
            _seq++;
            var i = (int)(_seq % History);
            _inputs[i] = input;
            _sentAt[i] = Time.realtimeSinceStartup;
            _head.SubmitInputsRpc(_seq, input, _inputs[(int)((_seq - 1) % History)], _inputs[(int)((_seq - 2) % History)]);
            _inputsSent++;

            if (Step(ref _pos, ref _vel, ref _jumpCooldown, input))
            {
                _jumpLatch = 0;
                LocalJumps++;
                SoundFx.Play(SoundFx.Kind.Jump, _pos, 0.8f);
                GetComponentInChildren<FaceAnimator>()?.Flap();
            }
            else if (_jumpLatch > 0) _jumpLatch--;
            _predicted[i] = _pos;
            _cooldownAt[i] = _jumpCooldown;
        }

        const int JumpLatchSteps = 6;

        /// <summary>Zıplama isteği: boşluk tuşu ya da dokunmatik zıplama düğmesi (KNT-FR-050).</summary>
        bool JumpWanted => _jumpLatch > 0 || Input.GetKey(KeyCode.Space) || TouchControls.JumpHeld;

        void Update()
        {
            if (Human && TouchControls.Enabled)
            {
                // dokunmatik: sağ taraf sürüklemesi bakış yönünü ve açıyı iki kamera modunda da değiştirir
                Yaw += TouchControls.ConsumeYaw();
                Pitch = Mathf.Clamp(Pitch + TouchControls.ConsumePitch(), 0f, GameConfig.MaxAimPitch);
            }
            else if (CameraFollow.Current == CameraFollow.Mode.Chase || Human && Scope.Active)
            {
                // Fare her karede okunur (fizik adımında okunursa hareket kaybolur); dürbünde hassasiyet yakınlaşmayla azalır
                if (Human)
                {
                    var sens = MouseSensitivity / Scope.Zoom;
                    Yaw += Input.GetAxis("Mouse X") * sens;
                    Pitch = Mathf.Clamp(Pitch + Input.GetAxis("Mouse Y") * sens, 0f, GameConfig.MaxAimPitch);
                }
                else Yaw = Mathf.MoveTowardsAngle(Yaw, Quaternion.LookRotation(AimDirection).eulerAngles.y, 180f * Time.deltaTime);
            }
            else Yaw = Quaternion.LookRotation(AimDirection).eulerAngles.y; // moda geçince bakılan yönden başla
            if (Human && !TouchControls.Enabled && CameraFollow.Current == CameraFollow.Mode.TopDown)
                Pitch = Mathf.Clamp(Pitch + Input.mouseScrollDelta.y * 5f, 0f, GameConfig.MaxAimPitch);

            if (Human)
            {
                UpdateWeaponSelection();
                Scope.UpdateInput();
                if (Input.GetKeyDown(KeyCode.Space) || TouchControls.ConsumeJump()) _jumpLatch = JumpLatchSteps;
                if (Input.GetKeyDown(KeyCode.M)) SoundFx.Muted = !SoundFx.Muted;
            }

            if (!_active) return;
            _visualOffset *= Mathf.Exp(-Time.deltaTime / SmoothTime);
            transform.position = _pos + _visualOffset;
        }

        public void OnServerState(uint seq, Vector3 position, Vector3 velocity, bool alive)
        {
            if (!alive) { _active = false; return; }
            if (!_active)
            {
                // ilk durum ya da yeniden doğma: buradan başla, eski sıra numaralarını yok say
                _pos = position;
                _vel = velocity;
                _visualOffset = Vector3.zero;
                _resyncSeq = _seq;
                _jumpCooldown = 0;
                _active = true;
                return;
            }
            if (seq <= _resyncSeq || seq > _seq || _seq - seq >= History) return;

            var i = (int)(seq % History);
            var predicted = _predicted[i];
            var error = Vector2.Distance(new Vector2(predicted.x, predicted.z), new Vector2(position.x, position.z));
            if (error > TeleportDistance)
            {
                _pos = position;
                _vel = velocity;
                _visualOffset = Vector3.zero;
                _resyncSeq = _seq;
                return;
            }

            _states++;
            var ack = Time.realtimeSinceStartup - _sentAt[i];
            LastAckMs = ack * 1000f;
            _ackSum += ack;
            if (ack > _ackMax) _ackMax = ack;
            _errSum += error;
            if (error > _errMax) _errMax = error;
            if (error > 1f) _bigErrors++;
            Errors.Add(error);

            // Yükseklik de tahmin edilir (zıplama, KRK-FR-090); sapması ayrı sayılır, yatay ölçümü etkilemez
            var heightError = Mathf.Abs(predicted.y - position.y);
            if (error <= CorrectThreshold && heightError <= HeightThreshold) return;

            // Uzlaştırma: sunucu durumundan sonraki girdileri yeniden oynat
            var before = _pos;
            var p = position;
            var v = velocity;
            var cd = _cooldownAt[i];
            for (var s = seq + 1; s <= _seq; s++)
            {
                var k = (int)(s % History);
                Step(ref p, ref v, ref cd, _inputs[k]);
                _predicted[k] = p;
                _cooldownAt[k] = cd;
            }
            _jumpCooldown = cd;
            if (error <= CorrectThreshold) _heightCorrections++;
            else _corrections++;
            var jump = Vector2.Distance(new Vector2(before.x, before.z), new Vector2(p.x, p.z));
            _corrSum += jump;
            if (jump > 2f && _bigCorrLogged++ < 8)
                Debug.Log($"[PredDiag] düzeltme {jump:0.0} m: hata {error:0.00}, yeniden oynanan {_seq - seq} adım, " +
                          $"sunucu {position:F1} v{velocity:F1}, önce {before:F1}, sonra {p:F1}, tahmin(seq) {predicted:F1}");
            _visualOffset += before - p;
            _pos = p;
            _vel = v;
        }

        /// <summary>Sunucudaki adımın karşılığı: zıplama, ivme, yerçekimi, sönüm, konum, sabit engellerle ve zeminle
        /// çarpışma. Zıpladıysa true.</summary>
        bool Step(ref Vector3 p, ref Vector3 v, ref int jumpCooldown, InputFrame input)
        {
            var dt = Time.fixedDeltaTime;
            var jumped = false;
            if (jumpCooldown > 0) jumpCooldown--;
            else if (input.Jump && v.y < 1f && Movement.Grounded(p, _collider))
            {
                v.y = Movement.JumpSpeed;
                jumpCooldown = Movement.JumpCooldownSteps;
                jumped = true;
            }
            v += Movement.VelocityChange(v, input.Move, Movement.GroundFactor(p), dt);
            v.y += Physics.gravity.y * dt;
            v *= Mathf.Max(0f, 1f - _damping * dt);
            p += v * dt;
            ResolveStatic(ref p, ref v);
            // zemin (bölgeler ResolveStatic'te sayılmaz): üst yüzey y = 0
            var r = _collider.radius;
            if (p.y < r)
            {
                p.y = r;
                if (v.y < 0f) v.y = -v.y > BounceThreshold ? -v.y * Bounciness : 0f;
            }
            return jumped;
        }

        void ResolveStatic(ref Vector3 p, ref Vector3 v)
        {
            var n = Physics.OverlapSphereNonAlloc(p, _collider.radius, _overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (var k = 0; k < n; k++)
            {
                var c = _overlaps[k];
                if (c.TryGetComponent<Head>(out _) || c.TryGetComponent<Projectile>(out _) || c.TryGetComponent<GroundZone>(out _)) continue;
                if (!Physics.ComputePenetration(_collider, p, Quaternion.identity, c, c.transform.position, c.transform.rotation,
                        out var dir, out var dist)) continue;
                p += dir * dist;
                var vn = Vector3.Dot(v, dir);
                if (vn < 0f) v -= (1f + (-vn > BounceThreshold ? Bounciness : 0f)) * vn * dir;
            }
        }

        /// <summary>Seçili mühimmat (AmmoConfig indeksi). Sol tık seçili türle ateş eder.</summary>
        public static int SelectedWeapon = AmmoConfig.Basic;

        /// <summary>Kullanılabilir mi: ağır mühimmatın maç hakkı bitmiş olabilir.</summary>
        public bool CanUse(int weapon) => weapon != AmmoConfig.Heavy || _head.HeavyLeft > 0;

        public void SelectWeapon(int weapon)
        {
            if (weapon < 0 || weapon >= AmmoConfig.Count || !CanUse(weapon)) return;
            SelectedWeapon = weapon;
        }

        /// <summary>Sıradaki kullanılabilir türe geçer (dir: +1 ileri, -1 geri).</summary>
        public void CycleWeapon(int dir = 1)
        {
            for (var k = 1; k <= AmmoConfig.Count; k++)
            {
                var w = ((SelectedWeapon + dir * k) % AmmoConfig.Count + AmmoConfig.Count) % AmmoConfig.Count;
                if (CanUse(w)) { SelectedWeapon = w; return; }
            }
        }

        /// <summary>Mühimmat seçimi: 1–4 doğrudan, Q önceki, E ya da sağ tık sonraki, takip kamerasında tekerlek;
        /// göstergedeki seçici sürüklenerek ya da yandaki halkaya tıklanarak da kaydırılır (ClientHud).
        /// Hakkı biten tür atlanır.</summary>
        void UpdateWeaponSelection()
        {
            for (var i = 0; i < AmmoConfig.Count && i < 9; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SelectWeapon(i);
            if (TouchControls.Enabled)
            {
                var cycle = TouchControls.ConsumeCycle();
                if (cycle != 0) CycleWeapon(cycle > 0 ? 1 : -1);
                var pick = TouchControls.ConsumeSelect();
                if (pick >= 0) SelectWeapon(pick);
            }
            if (Input.GetKeyDown(KeyCode.Q)) CycleWeapon(-1);
            if (Input.GetKeyDown(KeyCode.E)) CycleWeapon(1); // sağ tık dürbün (KNT-FR-040)
            if (CameraFollow.Current == CameraFollow.Mode.Chase && Mathf.Abs(Input.mouseScrollDelta.y) > 0.1f)
                CycleWeapon(Input.mouseScrollDelta.y > 0 ? -1 : 1);
            if (!CanUse(SelectedWeapon)) SelectedWeapon = AmmoConfig.Basic;
        }

        static bool FirePressed => Input.GetMouseButton(0) && !Knockheads.Net.ClientHud.PointerOverHud && !TouchControls.Enabled;

        /// <summary>Klavye (WASD / ok tuşları) ve fare: sol tık seçili mühimmatla ateş. Kamera sabit yönde baktığı için eksenler dünya eksenidir.</summary>
        InputFrame ReadHuman()
        {
            var move = Vector2.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move.y -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move.x += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move.x -= 1f;

            if (TouchControls.Enabled)
            {
                // sanal çubuk: takip kamerasında kameraya göre, yukarıdan görünümde ekrana (dünya eksenlerine) göre
                move = Vector2.ClampMagnitude(move + TouchControls.Move, 1f);
                var yawQ = Quaternion.Euler(0f, Yaw, 0f);
                if (CameraFollow.Current == CameraFollow.Mode.Chase)
                {
                    var w = yawQ * new Vector3(move.x, 0f, move.y);
                    move = new Vector2(w.x, w.z);
                }
                AimDirection = yawQ * Vector3.forward;
                return InputFrame.Create(move * Scope.MoveFactor, AimDirection, TouchControls.FireHeld, SelectedWeapon, Pitch, JumpWanted);
            }

            if (CameraFollow.Current == CameraFollow.Mode.Chase || Scope.Active)
            {
                // Takip ve dürbün: hareket kameraya göre (W ileri), nişan bakılan yön; dürbünde yavaş
                var yaw = Quaternion.Euler(0f, Yaw, 0f);
                var world = yaw * new Vector3(move.x, 0f, move.y);
                move = new Vector2(world.x, world.z);
                AimDirection = yaw * Vector3.forward;
                return InputFrame.Create(move * Scope.MoveFactor, AimDirection, FirePressed, SelectedWeapon, Pitch, JumpWanted);
            }

            var cam = Camera.main;
            if (cam != null)
            {
                var ray = cam.ScreenPointToRay(Input.mousePosition);
                var plane = new Plane(Vector3.up, new Vector3(0f, _pos.y, 0f));
                if (plane.Raycast(ray, out var enter))
                {
                    var d = ray.GetPoint(enter) - _pos;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.01f) AimDirection = d.normalized;
                }
            }

            return InputFrame.Create(move, AimDirection, FirePressed, SelectedWeapon, Pitch, JumpWanted);
        }

        /// <summary>İnsan yerine: en yakın rakibe yaklaş, yakında yan yan dolaş, nişan al ve ateş et.</summary>
        InputFrame AutoPilot()
        {
            if (Time.time >= _nextRetarget || _target == null || !_target.Alive.Value)
            {
                _target = null;
                var best = float.MaxValue;
                foreach (var h in Head.All)
                {
                    if (h == _head || !h.Alive.Value || h.Team.Value == _head.Team.Value) continue;
                    var d = (h.transform.position - _pos).sqrMagnitude;
                    if (d < best) { best = d; _target = h; }
                }
                _nextRetarget = Time.time + 0.5f;
                if (Random.value < 0.15f) _strafeSign = -_strafeSign;
            }
            if (_target == null) return InputFrame.Create(Vector2.zero, Vector3.forward, false, AmmoConfig.Basic, 0f, _jumpLatch > 0);

            var to = _target.transform.position - _pos;
            to.y = 0f;
            var dist = to.magnitude;
            var dir = dist > 0.01f ? to / dist : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, dir) * _strafeSign;
            var moveWorld = dist > 9f ? dir + side * 0.3f : side - dir * 0.2f;
            AimDirection = dir;
            return InputFrame.Create(new Vector2(moveWorld.x, moveWorld.z), dir, dist < 18f, SelectedWeapon, 0f, _jumpLatch > 0);
        }
    }
}
