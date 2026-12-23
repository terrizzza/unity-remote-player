import Foundation
import Network
import ImageIO
import CoreGraphics

/// TCP link to the Unity Editor package.
/// Wire format, both directions: [u32 big-endian length][u8 type][payload]; type 1 = UTF-8 JSON, 2 = JPEG.
struct LogEntry: Identifiable {
    let id = UUID()
    let level: Int // 0 log, 1 warning, 2 error
    let message: String
    let stack: String
}

@MainActor
final class RemoteSession: ObservableObject {
    @Published var image: CGImage?
    @Published var editorState = "disconnected"
    @Published var fps = 0
    @Published var rtt = 0.0
    @Published var error: String?
    @Published var logs: [LogEntry] = []
    /// What the Editor is busy with (compiling, importing, switching, reloading, working), nil when idle.
    @Published var busy: String?
    @Published var busyDetail: String?
    @Published var busyProgress: Double?
    /// Game view resolution dropdown of the Editor and the selected entry.
    @Published var sizes: [String] = []
    @Published var sizeIndex = -1

    private var lastLog = ("", 0)

    private var conn: NWConnection?
    private var endpoint: (String, UInt16, String)?
    private var frames = 0
    private var timer: Timer?
    private let queue = DispatchQueue(label: "remote.session")

    var isConnected: Bool { editorState != "disconnected" }

    func connect(host: String, port: UInt16, token: String) {
        endpoint = (host, port, token)
        open()
        timer?.invalidate()
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.everySecond() }
        }
    }

    func disconnect() {
        endpoint = nil
        timer?.invalidate()
        conn?.cancel()
        conn = nil
        editorState = "disconnected"
        image = nil
    }

    func send(_ msg: [String: Any]) {
        guard let conn, let json = try? JSONSerialization.data(withJSONObject: msg) else { return }
        var len = UInt32(json.count + 1).bigEndian
        var data = Data(bytes: &len, count: 4)
        data.append(1)
        data.append(json)
        conn.send(content: data, completion: .idempotent)
    }

    func selectSize(_ i: Int) {
        sizeIndex = i
        send(["t": "size", "b": i])
    }

    func command(_ c: String) {
        send(["t": "cmd", "c": c])
        if c == "play" || (c == "stop" && editorState != "editing") { busy = "switching" }
    }

    private func open() {
        guard let (host, port, token) = endpoint, let p = NWEndpoint.Port(rawValue: port) else { return }
        conn?.cancel()
        let tcp = NWProtocolTCP.Options()
        tcp.noDelay = true
        let c = NWConnection(host: NWEndpoint.Host(host), port: p, using: NWParameters(tls: nil, tcp: tcp))
        conn = c
        c.stateUpdateHandler = { [weak self] st in
            Task { @MainActor in
                guard let self, self.conn === c else { return }
                switch st {
                case .ready:
                    self.error = nil
                    self.send(["t": "hello", "token": token])
                case .failed(let e), .waiting(let e):
                    self.error = e.localizedDescription
                    self.dropped(c)
                case .cancelled:
                    self.dropped(c)
                default: break
                }
            }
        }
        c.start(queue: queue)
        receive(c)
    }

    /// The editor closes the socket on every domain reload (entering Play mode), so reconnect quietly.
    private func dropped(_ c: NWConnection) {
        guard conn === c else { return }
        c.cancel()
        conn = nil
        // A drop while connected is almost always a domain reload (entering/leaving Play, recompiling).
        if editorState != "disconnected" { busy = "reloading"; busyDetail = nil; busyProgress = nil }
        editorState = "disconnected"
        guard endpoint != nil else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self] in
            guard let self, self.conn == nil, self.endpoint != nil else { return }
            self.open()
        }
    }

    private nonisolated func receive(_ c: NWConnection) {
        c.receive(minimumIncompleteLength: 5, maximumLength: 5) { [weak self] header, _, done, err in
            guard let self else { return }
            // The server closing the socket (domain reload) arrives here, not as a state change: reconnect.
            guard let header, header.count == 5, err == nil, !done else {
                Task { @MainActor in self.dropped(c) }
                return
            }
            let len = Int(header.prefix(4).reduce(0) { $0 << 8 | UInt32($1) })
            let type = header[header.startIndex + 4]
            c.receive(minimumIncompleteLength: len - 1, maximumLength: len - 1) { payload, _, _, err in
                guard err == nil else { Task { @MainActor in self.dropped(c) }; return }
                self.handle(type: type, payload: payload ?? Data())
                self.receive(c)
            }
        }
    }

    private nonisolated func handle(type: UInt8, payload: Data) {
        if type == 2 {
            let img = CGImageSourceCreateWithData(payload as CFData, nil).flatMap { CGImageSourceCreateImageAtIndex($0, 0, nil) }
            Task { @MainActor in
                self.send(["t": "ack"])
                if let img { self.image = img; self.frames += 1 }
            }
        } else if type == 1, let msg = try? JSONSerialization.jsonObject(with: payload) as? [String: Any] {
            Task { @MainActor in
                switch msg["t"] as? String {
                case "state":
                    self.editorState = msg["s"] as? String ?? "?"
                    if self.busy == "reloading" { self.busy = nil }
                case "sizes":
                    self.sizes = msg["list"] as? [String] ?? []
                    self.sizeIndex = msg["sel"] as? Int ?? -1
                case "busy":
                    let s = msg["s"] as? String ?? ""
                    let p = msg["p"] as? Double ?? -1
                    self.busy = s.isEmpty ? nil : s
                    self.busyDetail = msg["d"] as? String
                    self.busyProgress = p >= 0 ? p : nil
                case "log":
                    let key = (msg["dom"] as? String ?? "", msg["n"] as? Int ?? 0)
                    if key.0 == self.lastLog.0 && key.1 <= self.lastLog.1 { break } // history replayed on reconnect
                    self.lastLog = key
                    self.logs.append(LogEntry(level: msg["l"] as? Int ?? 0, message: msg["m"] as? String ?? "", stack: msg["st"] as? String ?? ""))
                    if self.logs.count > 1000 { self.logs.removeFirst(self.logs.count - 1000) }
                case "pong": self.rtt = (Date().timeIntervalSince1970 - (msg["ts"] as? Double ?? 0)) * 1000
                case "error": self.error = msg["m"] as? String == "replaced" ? "Otro visor se ha conectado a Unity" : msg["m"] as? String; self.endpoint = nil
                default: break
                }
            }
        }
    }

    private func everySecond() {
        fps = frames
        frames = 0
        if isConnected { send(["t": "ping", "ts": Date().timeIntervalSince1970]) }
    }
}
