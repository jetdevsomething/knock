using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Knock
{
    /// <summary>Keyboard and mouse that works whichever input setting the project ends up with.</summary>
    public static class KIn
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        static Key Map(KeyCode k) => k switch
        {
            KeyCode.W => Key.W, KeyCode.A => Key.A, KeyCode.S => Key.S, KeyCode.D => Key.D,
            KeyCode.E => Key.E, KeyCode.Q => Key.Q, KeyCode.R => Key.R, KeyCode.F => Key.F,
            KeyCode.G => Key.G, KeyCode.C => Key.C, KeyCode.X => Key.X,
            KeyCode.LeftShift => Key.LeftShift, KeyCode.Space => Key.Space,
            KeyCode.Escape => Key.Escape, KeyCode.F1 => Key.F1,
            KeyCode.Minus => Key.Minus, KeyCode.Equals => Key.Equals,
            KeyCode.KeypadMinus => Key.NumpadMinus, KeyCode.KeypadPlus => Key.NumpadPlus,
            _ => Key.None,
        };

        static UnityEngine.InputSystem.Controls.KeyControl Control(KeyCode k)
        {
            var kb = Keyboard.current;
            var key = Map(k);
            return kb == null || key == Key.None ? null : kb[key];
        }

        public static bool Held(KeyCode k) => Control(k)?.isPressed ?? false;
        public static bool Down(KeyCode k) => Control(k)?.wasPressedThisFrame ?? false;
        public static bool Up(KeyCode k) => Control(k)?.wasReleasedThisFrame ?? false;
        public static Vector2 MouseDelta => Mouse.current == null ? Vector2.zero : Mouse.current.delta.ReadValue() * 0.05f;
        public static bool MouseLeftDown => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        public static bool Held(KeyCode k) => Input.GetKey(k);
        public static bool Down(KeyCode k) => Input.GetKeyDown(k);
        public static bool Up(KeyCode k) => Input.GetKeyUp(k);
        public static Vector2 MouseDelta => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
        public static bool MouseLeftDown => Input.GetMouseButtonDown(0);
#endif

        public static float Axis(KeyCode negative, KeyCode positive) => (Held(positive) ? 1f : 0f) - (Held(negative) ? 1f : 0f);
    }
}
