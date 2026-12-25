#if RP_INPUTSYSTEM
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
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
        static Vector2 scrolled;

        static T Device<T>(string name) where T : InputDevice
        {
            var d = InputSystem.GetDevice(name) as T;
            if (d != null) return d;
            readyFrame = Time.frameCount + 1;
            return InputSystem.AddDevice<T>(name);
        }

        // The game only listens to a new device from the next frame on, so whatever adds one has to wait for it.
        static int readyFrame;

        static void AddDevice(string type)
        {
            switch (type)
            {
                case "key": case "text": Device<Keyboard>("RemoteKeyboard"); break;
                case "mouse": case "btn": case "scroll": Device<Mouse>("RemoteMouse"); break;
                case "touch": Device<Touchscreen>("RemoteTouchscreen"); break;
                case "pad": Device<Gamepad>("RemoteGamepad"); break;
            }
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
            if (!hooked)
            {
                hooked = true;
                InputSystem.onAfterUpdate += Deliver;
                // With no EventSystem registered (none in the scene, or a persistent one whose duplicate was destroyed on scene load),
                // UI Toolkit handles input itself and ignores it while unfocused. This is the switch Unity Remote uses; it has no public API.
                typeof(UnityEngine.UIElements.VisualElement).Assembly.GetType("UnityEngine.UIElements.DefaultEventSystem")
                    ?.GetField("IsEditorRemoteConnected", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, (Func<bool>)(() => true));
            }
            pending.Enqueue((m, w, h));
        }

        static void Deliver()
        {
            if (!Application.isPlaying) { pending.Clear(); touches.Clear(); held = null; return; }
            if (InputState.currentUpdateType == InputUpdateType.Editor) return;
            // One press or release per game frame: games poll once per frame and miss a tap that starts and ends within one.
            bool edge = false;
            while (pending.Count > 0)
            {
                var (m, w, h) = pending.Peek();
                if (m != null) AddDevice(m.t);
                if (Time.frameCount < readyFrame) break;
                bool isEdge = m == null || m.t == "key" || m.t == "btn" || (m.t == "touch" && m.s != "moved");
                if (isEdge && edge) break;
                edge |= isEdge;
                // The end of this finger's last touch got lost: lift it now and start the new touch next frame.
                if (m != null && m.t == "touch" && m.s == "began" && touches.ContainsKey(Finger(m))) { Lift(Finger(m)); break; }
                pending.Dequeue();
                if (m == null) Release(); else Apply(m, w, h);
            }
            // Games read one scroll value per frame, so a trackpad's many small steps go in together, after the pointer has moved.
            if (scrolled != Vector2.zero)
            {
                mouse.scroll = scrolled;
                ChangeMouse();
                mouse.scroll = scrolled = Vector2.zero;
            }
            held?.MakeCurrent();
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
                    Change(Device<Keyboard>("RemoteKeyboard"), keys);
                    QueueKey(key, m.d);
                    break;
                case "text":
                    foreach (var ch in m.s ?? "")
                    {
                        Device<Keyboard>("RemoteKeyboard").OnTextInput(ch);
                        if (char.IsControl(ch)) continue; // the macOS app sends Backspace as text too
                        // Ctrl+A is a shortcut, not an "a"; Ctrl+Alt is AltGr, which does type.
                        if (!Held(Key.LeftCtrl, Key.RightCtrl) || Held(Key.LeftAlt, Key.RightAlt)) QueueChar(ch);
                    }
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
                    scrolled += new Vector2(m.x, m.y);
                    break;
                case "touch":
                    var phase = m.s == "began" ? TouchPhase.Began : m.s == "ended" ? TouchPhase.Ended : m.s == "canceled" ? TouchPhase.Canceled : TouchPhase.Moved;
                    Touch(Finger(m), pos, phase);
                    break;
                case "pad":
                    Change(Device<Gamepad>("RemoteGamepad"), new GamepadState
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

        static bool Held(Key left, Key right)
        {
            var keyboard = Device<Keyboard>("RemoteKeyboard");
            return keyboard[left].isPressed || keyboard[right].isPressed;
        }

        // Input fields (uGUI, TextMeshPro, UI Toolkit) and OnGUI read IMGUI events, never Input System devices.
        static void QueueKey(Key key, bool down)
        {
            // Every other key an input field reacts to has the same name in both enums.
            string name = key == Key.Enter ? "Return" : key == Key.NumpadEnter ? "KeypadEnter" : key.ToString();
            if (!Enum.TryParse(name, out KeyCode code)) return;
            var modifiers = EventModifiers.None;
            if (Held(Key.LeftShift, Key.RightShift)) modifiers |= EventModifiers.Shift;
            if (Held(Key.LeftCtrl, Key.RightCtrl)) modifiers |= EventModifiers.Control;
            if (Held(Key.LeftAlt, Key.RightAlt)) modifiers |= EventModifiers.Alt;
            if (Held(Key.LeftMeta, Key.RightMeta)) modifiers |= EventModifiers.Command;
            // UI Toolkit only deletes and moves the caret when these carry the flag, as the real ones do.
            if (code == KeyCode.Backspace || code == KeyCode.Delete || (code >= KeyCode.UpArrow && code <= KeyCode.F15)) modifiers |= EventModifiers.FunctionKey;
            EditorGUIUtility.QueueGameViewInputEvent(new Event { type = down ? EventType.KeyDown : EventType.KeyUp, keyCode = code, modifiers = modifiers });
            if (down && (key == Key.Enter || key == Key.NumpadEnter)) QueueChar('\n'); // multiline fields wait for the character
        }

        static void QueueChar(char ch) => EditorGUIUtility.QueueGameViewInputEvent(new Event { type = EventType.KeyDown, character = ch });

        // Games read Pointer.current, Gamepad.current…; only native events set it, so set it ourselves.
        static void Change<T>(InputDevice device, T state) where T : struct
        {
            InputState.Change(device, state);
            device.MakeCurrent();
        }

        // While a remote press lasts, the real mouse moving over the viewer must not take over as Pointer.current.
        static InputDevice held;
        static readonly Dictionary<int, int> touches = new Dictionary<int, int>(); // finger -> Input System touch id
        static int lastTouchId;

        static void Hold(InputDevice device, bool down)
        {
            if (down) held = device;
            else if (held == device) held = null;
        }

        static int Finger(Msg m) => (int)m.ts * 16 + m.b; // ts is the viewer's id: two viewers may touch at once

        static void Lift(int finger) => Touch(finger, default, TouchPhase.Canceled);

        // A finger that never lifts keeps the whole screen "pressed" and hides every later press from the game,
        // so each touch gets a fresh id and only touches that are down can move or end.
        static unsafe void Touch(int finger, Vector2 position, TouchPhase phase)
        {
            if (phase == TouchPhase.Began) touches[finger] = ++lastTouchId;
            if (!touches.TryGetValue(finger, out int id)) return;
            var screen = Device<Touchscreen>("RemoteTouchscreen");
            var touch = new TouchState { touchId = id, position = position, phase = phase };
            int size = sizeof(StateEvent) - 1 + sizeof(TouchState); // StateEvent already counts one byte of state
            byte* buffer = stackalloc byte[size];
            var e = (StateEvent*)buffer;
            e->baseEvent = new InputEvent(StateEvent.Type, size, screen.deviceId, Time.realtimeSinceStartupAsDouble);
            e->stateFormat = touch.format;
            *(TouchState*)e->state = touch;
            ((IInputStateCallbackReceiver)screen).OnStateEvent(new InputEventPtr((InputEvent*)buffer));
            screen.MakeCurrent();
            if (phase == TouchPhase.Ended || phase == TouchPhase.Canceled) touches.Remove(finger);
            Hold(screen, touches.Count > 0);
        }

        static void ChangeMouse()
        {
            Change(Device<Mouse>("RemoteMouse"), mouse);
            Hold(Device<Mouse>("RemoteMouse"), mouse.buttons != 0);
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
            held = null;
            foreach (int finger in new List<int>(touches.Keys)) Lift(finger);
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
