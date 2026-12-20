import GameController

/// Forwards the first connected controller as a Unity Input System Gamepad.
@MainActor
final class GamepadForwarder {
    private weak var session: RemoteSession?

    init(session: RemoteSession) {
        self.session = session
        NotificationCenter.default.addObserver(forName: .GCControllerDidConnect, object: nil, queue: .main) { [weak self] _ in
            Task { @MainActor in self?.attach() }
        }
        GCController.shouldMonitorBackgroundEvents = true
        attach()
    }

    private func attach() {
        for pad in GCController.controllers().compactMap(\.extendedGamepad) {
            pad.valueChangedHandler = { [weak self] pad, _ in
                Task { @MainActor in self?.send(pad) }
            }
        }
    }

    private func send(_ p: GCExtendedGamepad) {
        // Bit order matches UnityEngine.InputSystem.LowLevel.GamepadButton.
        let bits: [Bool] = [
            p.dpad.up.isPressed, p.dpad.down.isPressed, p.dpad.left.isPressed, p.dpad.right.isPressed,
            p.buttonY.isPressed, p.buttonB.isPressed, p.buttonA.isPressed, p.buttonX.isPressed,
            p.leftThumbstickButton?.isPressed ?? false, p.rightThumbstickButton?.isPressed ?? false,
            p.leftShoulder.isPressed, p.rightShoulder.isPressed,
            p.buttonMenu.isPressed, p.buttonOptions?.isPressed ?? false,
        ]
        let mask = bits.enumerated().reduce(0) { $1.element ? $0 | (1 << $1.offset) : $0 }
        session?.send([
            "t": "pad", "b": mask,
            "lx": p.leftThumbstick.xAxis.value, "ly": p.leftThumbstick.yAxis.value,
            "rx": p.rightThumbstick.xAxis.value, "ry": p.rightThumbstick.yAxis.value,
            "lt": p.leftTrigger.value, "rt": p.rightTrigger.value,
        ])
    }
}
