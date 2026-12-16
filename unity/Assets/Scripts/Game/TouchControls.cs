using System.Collections.Generic;
using UnityEngine;

namespace Knockheads.Game
{
    /// <summary>
    /// Dokunmatik kontroller (telefon; masaüstünde <c>-touch</c> ile fare tek parmak gibi davranır).
    /// Her parmağa dokunduğu yere göre bir görev verilir ve parmak kalkana kadar değişmez:
    /// <list type="bullet">
    /// <item>Ekranın sol kısmı: yüzen sanal çubuk (dokunulan yer merkez olur) → hareket.</item>
    /// <item>Ateş düğmesi: basılı tutunca ateş; parmak düğmeden kaydırılırsa nişan da döner.</item>
    /// <item>Mühimmat seçici: sağa sola kaydırınca sıradaki tür; yandaki halkaya dokununca o tür.</item>
    /// <item>Kamera düğmesi: takip / yukarıdan görünüm.</item>
    /// <item>Dürbün düğmesi: dokununca odaklı nişan açılır / kapanır (KNT-FR-040).</item>
    /// <item>Zıplama düğmesi: dokununca zıplar, basılı tutulursa her yere değişte yeniden (KNT-FR-050).</item>
    /// <item>Sağ kısmın geri kalanı: sürükleyerek bakış yönü (yatay) ve atış açısı (dikey).</item>
    /// </list>
    /// Konumlar gösterge koordinatlarındadır (ekran yüksekliği 720 kabul edilir, sol üst köşe 0,0).
    /// Düğme yerlerini <c>ClientHud</c> her karede çizip buraya bildirir.
    /// </summary>
    [DefaultExecutionOrder(-50)] // OwnerPrediction.Update'ten önce
    public sealed class TouchControls : MonoBehaviour
    {
        public static bool Enabled;

        public const float JoystickRadius = 70f;
        public static float YawPerPixel = 0.35f;   // derece / gösterge pikseli
        public static float PitchPerPixel = 0.2f;
        const float SwipeFirst = 30f;  // ilk geçiş için kaydırma
        const float SwipeNext = 90f;   // aynı hareketle bir sonrakine geçmek için ek kaydırma (telefonda kazara atlamasın)

        // çıktılar
        public static Vector2 Move { get; private set; }
        public static bool FireHeld { get; private set; }
        public static bool JumpHeld { get; private set; }
        public static bool JoystickActive { get; private set; }
        public static Vector2 JoystickOrigin { get; private set; }
        public static Vector2 JoystickKnob { get; private set; }
        static float _yaw, _pitch;
        static int _cycle, _select = -1;
        static bool _toggleCamera, _toggleScope, _jumpPressed;

        // ClientHud'un bildirdiği yerler (gösterge koordinatı)
        public static Vector2 FireCenter;
        public static float FireRadius;
        public static Rect CameraButton, ScopeButton, SelectorArea;
        public static Vector2 JumpCenter;
        public static float JumpRadius;
        public static readonly List<(Rect rect, int weapon)> SelectorTargets = new();
        public static float GuiWidth = 1280f;

        enum Role { None, Joystick, Fire, Look, Selector, Camera, Scope, Jump }

        struct Finger
        {
            public Role Role;
            public Vector2 Start, Last;
            public bool Swiped;
        }

        readonly Dictionary<int, Finger> _fingers = new();
        bool _mouseDown;

        public static float ConsumeYaw() { var v = _yaw; _yaw = 0f; return v; }
        public static float ConsumePitch() { var v = _pitch; _pitch = 0f; return v; }
        public static int ConsumeCycle() { var v = _cycle; _cycle = 0; return v; }
        public static int ConsumeSelect() { var v = _select; _select = -1; return v; }
        public static bool ConsumeCameraToggle() { var v = _toggleCamera; _toggleCamera = false; return v; }
        public static bool ConsumeScopeToggle() { var v = _toggleScope; _toggleScope = false; return v; }
        public static bool ConsumeJump() { var v = _jumpPressed; _jumpPressed = false; return v; }

        void Awake() => Input.simulateMouseWithTouches = false; // dokunuş fare tıkı sayılmasın (ateş yalnız düğmeden)

        void Update()
        {
            if (!Enabled) return;
            var scale = Screen.height / 720f;

            if (Input.touchCount > 0)
                foreach (var t in Input.touches) Handle(t.fingerId, t.phase, ToGui(t.position, scale));
            else if (!Application.isMobilePlatform) // masaüstü denemesi: fare tek parmak
            {
                var p = ToGui(Input.mousePosition, scale);
                if (Input.GetMouseButtonDown(0)) { _mouseDown = true; Handle(-1, TouchPhase.Began, p); }
                else if (_mouseDown && Input.GetMouseButton(0)) Handle(-1, TouchPhase.Moved, p);
                else if (_mouseDown) { _mouseDown = false; Handle(-1, TouchPhase.Ended, p); }
            }

            // çıktılar parmaklardan yeniden hesaplanır
            var move = Vector2.zero;
            var fire = false;
            var joy = false;
            var jump = false;
            foreach (var f in _fingers.Values)
            {
                if (f.Role == Role.Joystick)
                {
                    joy = true;
                    var d = f.Last - f.Start;
                    d = Vector2.ClampMagnitude(d, JoystickRadius);
                    move = new Vector2(d.x, -d.y) / JoystickRadius; // gösterge y'si aşağı doğru
                    JoystickOrigin = f.Start;
                    JoystickKnob = f.Start + d;
                }
                else if (f.Role == Role.Fire) fire = true;
                else if (f.Role == Role.Jump) jump = true;
            }
            Move = move;
            FireHeld = fire;
            JumpHeld = jump;
            JoystickActive = joy;
        }

        static Vector2 ToGui(Vector2 screen, float scale) => new(screen.x / scale, (Screen.height - screen.y) / scale);

        void Handle(int id, TouchPhase phase, Vector2 p)
        {
            switch (phase)
            {
                case TouchPhase.Began:
                    _fingers[id] = new Finger { Role = RoleAt(p), Start = p, Last = p };
                    if (_fingers[id].Role == Role.Camera) _toggleCamera = true;
                    if (_fingers[id].Role == Role.Scope) _toggleScope = true;
                    if (_fingers[id].Role == Role.Jump) _jumpPressed = true;
                    break;

                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (!_fingers.TryGetValue(id, out var f)) break;
                    var delta = p - f.Last;
                    switch (f.Role)
                    {
                        case Role.Look:
                        case Role.Fire: // ateş ederken nişan da alınabilir
                            // dürbünde hassasiyet yakınlaşmayla azalır (KNT-FR-040)
                            _yaw += delta.x * YawPerPixel / Scope.Zoom;
                            _pitch -= delta.y * PitchPerPixel / Scope.Zoom;
                            break;
                        case Role.Selector:
                            var dx = p.x - f.Start.x;
                            if (Mathf.Abs(dx) > (f.Swiped ? SwipeNext : SwipeFirst))
                            {
                                _cycle += dx < 0 ? 1 : -1; // sola kaydır → sonraki gelir
                                f.Start = p;
                                f.Swiped = true;
                            }
                            break;
                    }
                    f.Last = p;
                    _fingers[id] = f;
                    break;

                case TouchPhase.Ended:
                case TouchPhase.Canceled:
                    if (_fingers.TryGetValue(id, out var e) && e.Role == Role.Selector && !e.Swiped)
                        foreach (var (rect, weapon) in SelectorTargets)
                            if (rect.Contains(p)) { _select = weapon; break; }
                    _fingers.Remove(id);
                    break;
            }
        }

        static Role RoleAt(Vector2 p)
        {
            if (CameraButton.Contains(p)) return Role.Camera;
            if (ScopeButton.Contains(p)) return Role.Scope;
            if (SelectorArea.Contains(p)) return Role.Selector;
            if (JumpRadius > 0f && (p - JumpCenter).sqrMagnitude <= JumpRadius * JumpRadius) return Role.Jump;
            if (FireRadius > 0f && (p - FireCenter).sqrMagnitude <= FireRadius * FireRadius) return Role.Fire;
            if (p.x < GuiWidth * 0.45f) return Role.Joystick;
            return Role.Look;
        }
    }
}
