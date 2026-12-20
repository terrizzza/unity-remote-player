#if RP_INPUTSYSTEM
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
using Gyroscope = UnityEngine.InputSystem.Gyroscope;

namespace Terrizzza.RemotePlayer
{
    // Feeds client input into virtual Input System devices. The legacy Input Manager (UnityEngine.Input) cannot be injected.
    static class RemoteInput
    {
        static KeyboardState keys;
        static MouseState mouse;
        static Vector2 lastMouse;

        static T Device<T>(string name) where T : InputDevice
        {
            var d = InputSystem.GetDevice(name) as T;
            return d != null ? d : InputSystem.AddDevice<T>(name);
        }

        // The client sends input while Unity is unfocused, so stop the Input System from dropping it (in-memory copy, never saved).
        static void LetInputThrough()
        {
            var s = InputSystem.settings;
            if (s.backgroundBehavior == InputSettings.BackgroundBehavior.IgnoreFocus &&
                s.editorInputBehaviorInPlayMode == InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView) return;
            s = UnityEngine.Object.Instantiate(s);
            s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = s;
        }

        public static void Handle(Msg m, int w, int h)
        {
            LetInputThrough();
            // Client coordinates are normalized with y down; Input System screen space is pixels with y up.
            var pos = new Vector2(m.x * w, (1 - m.y) * h);
            switch (m.t)
            {
                case "key":
                    if (!Enum.TryParse(m.k, out Key key) || key == Key.None) return;
                    keys.Set(key, m.d);
                    InputSystem.QueueStateEvent(Device<Keyboard>("RemoteKeyboard"), keys);
                    break;
                case "text":
                    foreach (var ch in m.s ?? "") InputSystem.QueueTextEvent(Device<Keyboard>("RemoteKeyboard"), ch);
                    break;
                case "mouse":
                    mouse.delta = pos - lastMouse;
                    mouse.position = lastMouse = pos;
                    QueueMouse();
                    break;
                case "btn":
                    mouse = mouse.WithButton((MouseButton)Mathf.Clamp(m.b, 0, 4), m.d);
                    QueueMouse();
                    break;
                case "scroll":
                    mouse.scroll = new Vector2(m.x, m.y);
                    QueueMouse();
                    mouse.scroll = Vector2.zero;
                    break;
                case "touch":
                    var phase = m.s == "began" ? TouchPhase.Began : m.s == "ended" ? TouchPhase.Ended : m.s == "canceled" ? TouchPhase.Canceled : TouchPhase.Moved;
                    InputSystem.QueueStateEvent(Device<Touchscreen>("RemoteTouchscreen"), new TouchState
                    {
                        touchId = m.b + 1, // 0 is reserved by the Input System
                        position = pos,
                        phase = phase,
                    });
                    break;
                case "pad":
                    InputSystem.QueueStateEvent(Device<Gamepad>("RemoteGamepad"), new GamepadState
                    {
                        buttons = (uint)m.b,
                        leftStick = new Vector2(m.lx, m.ly),
                        rightStick = new Vector2(m.rx, m.ry),
                        leftTrigger = m.lt,
                        rightTrigger = m.rt,
                    });
                    break;
                case "motion":
                    // shortcut: raw CoreMotion axes, not remapped to Unity's iOS sensor conventions; remap if a game depends on exact axes.
                    if (m.v == null || m.v.Length < 10) return;
                    InputSystem.QueueDeltaStateEvent(Device<Accelerometer>("RemoteAccelerometer").acceleration, new Vector3(m.v[0], m.v[1], m.v[2]));
                    InputSystem.QueueDeltaStateEvent(Device<Gyroscope>("RemoteGyroscope").angularVelocity, new Vector3(m.v[3], m.v[4], m.v[5]));
                    InputSystem.QueueDeltaStateEvent(Device<AttitudeSensor>("RemoteAttitude").attitude, new Quaternion(m.v[6], m.v[7], m.v[8], m.v[9]));
                    break;
            }
        }

        static void QueueMouse()
        {
            InputSystem.QueueStateEvent(Device<Mouse>("RemoteMouse"), mouse);
            mouse.delta = Vector2.zero;
        }

        // Called when the viewer disconnects so no key or button stays stuck down.
        public static void ReleaseAll()
        {
            if (!Application.isPlaying) { keys = default; mouse = default; return; }
            if (InputSystem.GetDevice("RemoteKeyboard") is Keyboard k) InputSystem.QueueStateEvent(k, keys = default);
            if (InputSystem.GetDevice("RemoteMouse") is Mouse mo) InputSystem.QueueStateEvent(mo, mouse = new MouseState { position = lastMouse });
            if (InputSystem.GetDevice("RemoteGamepad") is Gamepad g) InputSystem.QueueStateEvent(g, new GamepadState());
        }
    }
}
#else
namespace Terrizzza.RemotePlayer
{
    static class RemoteInput
    {
        public static void Handle(Msg m, int w, int h) { }
        public static void ReleaseAll() { }
    }
}
#endif
