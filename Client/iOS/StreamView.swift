import SwiftUI
import UIKit
import CoreMotion

/// Shows the stream (aspect-fit) and forwards native multi-touch and device motion.
struct StreamView: UIViewRepresentable {
    let session: RemoteSession
    let image: CGImage?

    func makeUIView(context: Context) -> TouchView {
        let v = TouchView()
        v.session = session
        return v
    }

    func updateUIView(_ v: TouchView, context: Context) {
        v.layer.contents = image
        if let image { v.imageSize = CGSize(width: image.width, height: image.height) }
    }

    static func dismantleUIView(_ v: TouchView, coordinator: ()) { v.motion.stopDeviceMotionUpdates() }
}

final class TouchView: UIView {
    weak var session: RemoteSession? { didSet { startMotion() } }
    var imageSize = CGSize(width: 16, height: 9)
    let motion = CMMotionManager()
    private var ids: [ObjectIdentifier: Int] = [:]

    override init(frame: CGRect) {
        super.init(frame: frame)
        backgroundColor = .black
        isMultipleTouchEnabled = true
        layer.contentsGravity = .resizeAspect
    }
    required init?(coder: NSCoder) { fatalError() }

    private func normalized(_ p: CGPoint) -> CGPoint {
        let scale = min(bounds.width / imageSize.width, bounds.height / imageSize.height)
        let w = imageSize.width * scale, h = imageSize.height * scale
        return CGPoint(x: min(max((p.x - (bounds.width - w) / 2) / w, 0), 1),
                       y: min(max((p.y - (bounds.height - h) / 2) / h, 0), 1))
    }

    private func forward(_ touches: Set<UITouch>, _ phase: String) {
        for t in touches {
            let key = ObjectIdentifier(t)
            if phase == "began" { ids[key] = (0...9).first { !ids.values.contains($0) } ?? 9 }
            guard let id = ids[key] else { continue }
            let p = normalized(t.location(in: self))
            session?.send(["t": "touch", "b": id, "s": phase, "x": p.x, "y": p.y])
            if phase == "ended" || phase == "canceled" { ids[key] = nil }
        }
    }

    override func touchesBegan(_ t: Set<UITouch>, with e: UIEvent?) { forward(t, "began") }
    override func touchesMoved(_ t: Set<UITouch>, with e: UIEvent?) { forward(t, "moved") }
    override func touchesEnded(_ t: Set<UITouch>, with e: UIEvent?) { forward(t, "ended") }
    override func touchesCancelled(_ t: Set<UITouch>, with e: UIEvent?) { forward(t, "canceled") }

    /// Raw CoreMotion values: acceleration in g, rotation rate in rad/s, attitude quaternion.
    private func startMotion() {
        guard motion.isDeviceMotionAvailable, !motion.isDeviceMotionActive else { return }
        motion.deviceMotionUpdateInterval = 1.0 / 60
        motion.startDeviceMotionUpdates(to: .main) { [weak self] m, _ in
            guard let m, let s = self?.session, s.editorState == "playing" else { return }
            let a = m.userAcceleration, g = m.gravity, r = m.rotationRate, q = m.attitude.quaternion
            s.send(["t": "motion", "v": [a.x + g.x, a.y + g.y, a.z + g.z, r.x, r.y, r.z, q.x, q.y, q.z, q.w]])
        }
    }
}
