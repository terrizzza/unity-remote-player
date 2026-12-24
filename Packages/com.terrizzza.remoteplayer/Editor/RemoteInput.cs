#if RP_INPUTSYSTEM
using System;
using System.Collections.Generic;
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

        // While Unity is unfocused its native queue silently drops queued input events, so state is written straight
        // to the devices, right after the game's own input update so that "pressed this frame" checks see it.
        static readonly Queue<(Msg m, int w, int h)> pending = new Queue<(Msg, int, int)>();
        static bool hooked;

        public static void Handle(Msg m, int w, int h)
        {
            LetInputThrough();
            if (!hooked) { hooked = true; InputSystem.onAfterUpdate += Deliver; }
            pending.Enqueue((m, w, h));
        }

        static void Deliver()
        {
            if (!Application.isPlaying) { pending.Clear(); return; }
            if (InputState.currentUpdateType == InputUpdateType.Editor) return;
            while (pending.Count > 0)
            {
                var (m, w, h) = pending.Dequeue();
                if (m == null) Release(); else Apply(m, w, h);
            }
        }

        static void Apply(Msg m, int w, int h)
        {
            // Client coordinates are normalized with y down; Input System screen space is pixels with y up.
            var pos = new Vector2(m.x * w, (1 - m.y) * h);
            switch (m.t)
            {
                case "key":
                    if (!Enum.TryParse(m.k, out Key key) || key == Key.None) return;
                    keys.Set(key, m.d);
                    InputState.Change(Device<Keyboard>("RemoteKeyboard"), keys);
                    break;
                case "text":
                    foreach (var ch in m.s ?? "") Device<Keyboard>("RemoteKeyboard").OnTextInput(ch);
                    break;
                case "mouse":
                    mouse.delta = pos - lastMouse;
                    mouse.position = lastMouse = pos;
                    ChangeMouse();
                    break;
                case "btn":
                    mouse = mouse.WithButton((MouseButton)Mathf.Clamp(m.b, 0, 4), m.d);
                    ChangeMouse();
                    break;
                case "scroll":
                    mouse.scroll = new Vector2(m.x, m.y);
                    ChangeMouse();
                    mouse.scroll = Vector2.zero;
                    break;
                case "touch":
                    var phase = m.s == "began" ? TouchPhase.Began : m.s == "ended" ? TouchPhase.Ended : m.s == "canceled" ? TouchPhase.Canceled : TouchPhase.Moved;
                    Touch(Device<Touchscreen>("RemoteTouchscreen"), new TouchState
                    {
                        touchId = m.b + 1, // 0 is reserved by the Input System
                        position = pos,
                        phase = phase,
                    });
                    break;
                case "pad":
                    InputState.Change(Device<Gamepad>("RemoteGamepad"), new GamepadState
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
                    InputState.Change(Device<Accelerometer>("RemoteAccelerometer").acceleration, new Vector3(m.v[0], m.v[1], m.v[2]));
                    InputState.Change(Device<Gyroscope>("RemoteGyroscope").angularVelocity, new Vector3(m.v[3], m.v[4], m.v[5]));
                    InputState.Change(Device<AttitudeSensor>("RemoteAttitude").attitude, new Quaternion(m.v[6], m.v[7], m.v[8], m.v[9]));
                    break;
            }
        }

        // The touchscreen assigns fingers to slots itself, from single-touch events.
        static unsafe void Touch(Touchscreen screen, TouchState touch)
        {
            int size = sizeof(StateEvent) - 1 + sizeof(TouchState); // StateEvent already counts one byte of state
            byte* buffer = stackalloc byte[size];
            var e = (StateEvent*)buffer;
            e->baseEvent = new InputEvent(StateEvent.Type, size, screen.deviceId, Time.realtimeSinceStartupAsDouble);
            e->stateFormat = touch.format;
            *(TouchState*)e->state = touch;
            ((IInputStateCallbackReceiver)screen).OnStateEvent(new InputEventPtr((InputEvent*)buffer));
        }

        static void ChangeMouse()
        {
            InputState.Change(Device<Mouse>("RemoteMouse"), mouse);
            mouse.delta = Vector2.zero;
        }

        // Called when the viewer disconnects so no key or button stays stuck down.
        public static void ReleaseAll()
        {
            if (!Application.isPlaying || !hooked) { keys = default; mouse = default; return; }
            pending.Enqueue((null, 0, 0));
        }

        static void Release()
        {
            if (InputSystem.GetDevice("RemoteKeyboard") is Keyboard k) InputState.Change(k, keys = default);
            if (InputSystem.GetDevice("RemoteMouse") is Mouse mo) InputState.Change(mo, mouse = new MouseState { position = lastMouse });
            if (InputSystem.GetDevice("RemoteGamepad") is Gamepad g) InputState.Change(g, new GamepadState());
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
