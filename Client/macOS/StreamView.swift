import SwiftUI
import AppKit

/// Shows the stream (aspect-fit) and forwards keyboard, mouse and trackpad while the window is focused.
struct StreamView: NSViewRepresentable {
    let session: RemoteSession
    let image: CGImage?
    let touchMode: Bool

    func makeNSView(context: Context) -> InputView {
        let v = InputView()
        v.session = session
        return v
    }

    func updateNSView(_ v: InputView, context: Context) {
        v.layer?.contents = image
        v.touchMode = touchMode
        if let image { v.imageSize = CGSize(width: image.width, height: image.height) }
    }
}

final class InputView: NSView {
    weak var session: RemoteSession?
    var imageSize = CGSize(width: 16, height: 9)
    var touchMode = true
    private var heldModifiers = Set<UInt16>()
    private var pinch: (center: CGPoint, scale: CGFloat)?

    override init(frame: NSRect) {
        super.init(frame: frame)
        wantsLayer = true
        layer?.backgroundColor = NSColor.black.cgColor
        layer?.contentsGravity = .resizeAspect
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .activeInKeyWindow, .inVisibleRect], owner: self))
    }
    required init?(coder: NSCoder) { fatalError() }

    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func viewDidMoveToWindow() { window?.makeFirstResponder(self) }

    /// Point in the aspect-fit image, normalized 0...1 with y down.
    private func normalized(_ p: CGPoint) -> CGPoint {
        let scale = min(bounds.width / imageSize.width, bounds.height / imageSize.height)
        let w = imageSize.width * scale, h = imageSize.height * scale
        let x = (p.x - (bounds.width - w) / 2) / w
        let y = (p.y - (bounds.height - h) / 2) / h
        return CGPoint(x: min(max(x, 0), 1), y: min(max(1 - y, 0), 1))
    }

    private func point(_ e: NSEvent) -> CGPoint { normalized(convert(e.locationInWindow, from: nil)) }

    private func touch(_ id: Int, _ phase: String, _ p: CGPoint) {
        session?.send(["t": "touch", "b": id, "s": phase, "x": p.x, "y": p.y])
    }

    private func mouse(_ e: NSEvent) {
        let p = point(e)
        session?.send(["t": "mouse", "x": p.x, "y": p.y])
    }

    private func button(_ e: NSEvent, _ b: Int, _ down: Bool) {
        if touchMode && b == 0 { touch(0, down ? "began" : "ended", point(e)); return }
        mouse(e)
        session?.send(["t": "btn", "b": b, "d": down])
    }

    override func mouseMoved(with e: NSEvent) { if !touchMode { mouse(e) } }
    override func mouseDragged(with e: NSEvent) { touchMode ? touch(0, "moved", point(e)) : mouse(e) }
    override func rightMouseDragged(with e: NSEvent) { mouse(e) }
    override func otherMouseDragged(with e: NSEvent) { mouse(e) }
    override func mouseDown(with e: NSEvent) { window?.makeFirstResponder(self); button(e, 0, true) }
    override func mouseUp(with e: NSEvent) { button(e, 0, false) }
    override func rightMouseDown(with e: NSEvent) { button(e, 1, true) }
    override func rightMouseUp(with e: NSEvent) { button(e, 1, false) }
    override func otherMouseDown(with e: NSEvent) { button(e, 2, true) }
    override func otherMouseUp(with e: NSEvent) { button(e, 2, false) }

    override func scrollWheel(with e: NSEvent) {
        mouse(e) // in touch mode the game does not know where the cursor is
        // The Input System counts 1 per wheel notch; 12 trackpad points count as a notch.
        let k: CGFloat = e.hasPreciseScrollingDeltas ? 1.0 / 12 : 1
        session?.send(["t": "scroll", "x": e.scrollingDeltaX * k, "y": e.scrollingDeltaY * k])
    }

    /// Trackpad pinch becomes two touches spreading around the cursor.
    override func magnify(with e: NSEvent) {
        guard touchMode else { return }
        if e.phase == .began { pinch = (point(e), 1) }
        guard var p = pinch else { return }
        p.scale = max(0.1, p.scale + e.magnification)
        pinch = p
        let d = 0.08 * p.scale
        let phase = e.phase == .began ? "began" : (e.phase == .ended || e.phase == .cancelled) ? "ended" : "moved"
        touch(1, phase, CGPoint(x: p.center.x - d, y: p.center.y))
        touch(2, phase, CGPoint(x: p.center.x + d, y: p.center.y))
        if phase == "ended" { pinch = nil }
    }

    override func keyDown(with e: NSEvent) {
        if !e.isARepeat, let k = macKeyToUnity[e.keyCode] { session?.send(["t": "key", "k": k, "d": true]) }
        if let s = e.characters, !s.isEmpty, s.unicodeScalars.allSatisfy({ $0.value >= 32 && $0.value < 0xF700 }) {
            session?.send(["t": "text", "s": s])
        }
    }

    override func keyUp(with e: NSEvent) {
        if let k = macKeyToUnity[e.keyCode] { session?.send(["t": "key", "k": k, "d": false]) }
    }

    override func flagsChanged(with e: NSEvent) {
        guard let k = macKeyToUnity[e.keyCode] else { return }
        let down = heldModifiers.insert(e.keyCode).inserted
        if !down { heldModifiers.remove(e.keyCode) }
        session?.send(["t": "key", "k": k, "d": down])
    }
}

/// macOS virtual key codes (kVK_*) to UnityEngine.InputSystem.Key names.
let macKeyToUnity: [UInt16: String] = {
    var m: [UInt16: String] = [
        0x00: "A", 0x01: "S", 0x02: "D", 0x03: "F", 0x04: "H", 0x05: "G", 0x06: "Z", 0x07: "X", 0x08: "C", 0x09: "V",
        0x0B: "B", 0x0C: "Q", 0x0D: "W", 0x0E: "E", 0x0F: "R", 0x10: "Y", 0x11: "T", 0x1F: "O", 0x20: "U", 0x22: "I",
        0x23: "P", 0x25: "L", 0x26: "J", 0x28: "K", 0x2D: "N", 0x2E: "M",
        0x12: "Digit1", 0x13: "Digit2", 0x14: "Digit3", 0x15: "Digit4", 0x17: "Digit5", 0x16: "Digit6",
        0x1A: "Digit7", 0x1C: "Digit8", 0x19: "Digit9", 0x1D: "Digit0",
        0x18: "Equals", 0x1B: "Minus", 0x1E: "RightBracket", 0x21: "LeftBracket", 0x27: "Quote", 0x29: "Semicolon",
        0x2A: "Backslash", 0x2B: "Comma", 0x2C: "Slash", 0x2F: "Period", 0x32: "Backquote",
        0x24: "Enter", 0x30: "Tab", 0x31: "Space", 0x33: "Backspace", 0x35: "Escape", 0x75: "Delete",
        0x37: "LeftMeta", 0x36: "RightMeta", 0x38: "LeftShift", 0x3C: "RightShift", 0x3A: "LeftAlt", 0x3D: "RightAlt",
        0x3B: "LeftCtrl", 0x3E: "RightCtrl", 0x39: "CapsLock",
        0x7B: "LeftArrow", 0x7C: "RightArrow", 0x7D: "DownArrow", 0x7E: "UpArrow",
        0x73: "Home", 0x77: "End", 0x74: "PageUp", 0x79: "PageDown",
        0x7A: "F1", 0x78: "F2", 0x63: "F3", 0x76: "F4", 0x60: "F5", 0x61: "F6", 0x62: "F7", 0x64: "F8",
        0x65: "F9", 0x6D: "F10", 0x67: "F11", 0x6F: "F12",
        0x41: "NumpadPeriod", 0x43: "NumpadMultiply", 0x45: "NumpadPlus", 0x4B: "NumpadDivide", 0x4C: "NumpadEnter",
        0x4E: "NumpadMinus", 0x51: "NumpadEquals",
    ]
    for (i, code) in [0x52, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5B, 0x5C].enumerated() { m[UInt16(code)] = "Numpad\(i)" }
    return m
}()
