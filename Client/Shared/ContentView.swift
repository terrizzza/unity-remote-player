import SwiftUI

@main
struct RemotePlayerApp: App {
    var body: some Scene {
        WindowGroup { ContentView() }
    }
}

struct ContentView: View {
    @StateObject private var session = RemoteSession()
    @AppStorage("host") private var host = "<IP>"
    @AppStorage("port") private var port = 47800
    @AppStorage("token") private var token = ""
    @AppStorage("touchMode") private var touchMode = true
    @State private var gamepad: GamepadForwarder?
    @State private var wantConnected = false

    var body: some View {
        Group {
            if wantConnected {
                stream
            } else {
                connectForm
            }
        }
        .onAppear {
            if gamepad == nil { gamepad = GamepadForwarder(session: session) }
            // `-autoconnect YES` on the command line skips the form.
            if UserDefaults.standard.bool(forKey: "autoconnect") { connect() }
        }
    }

    private var connectForm: some View {
        Form {
            TextField("Dirección del Mac con Unity", text: $host)
            TextField("Puerto", value: $port, format: .number.grouping(.never))
            SecureField("Token (opcional)", text: $token)
            if let e = session.error { Text(e).foregroundStyle(.red) }
            Button("Conectar", action: connect).keyboardShortcut(.defaultAction)
        }
        .padding()
        .frame(maxWidth: 420)
    }

    private var status: String {
        session.isConnected ? "\(session.editorState) · \(session.fps) fps · \(Int(session.rtt)) ms" : (session.error ?? "conectando…")
    }

    private func controls() -> some View {
        Group {
            Button { session.command(session.editorState == "editing" ? "play" : "stop") } label: {
                Image(systemName: session.editorState == "editing" ? "play.fill" : "stop.fill")
            }
            .help("Play / Stop")
            Button { session.command("pause") } label: { Image(systemName: "pause.fill") }.help("Pause")
            Button { session.command("step") } label: { Image(systemName: "forward.frame.fill") }.help("Step")
        }
        .disabled(!session.isConnected)
    }

    private func connect() {
        wantConnected = true
        session.connect(host: host.trimmingCharacters(in: .whitespaces), port: UInt16(clamping: port), token: token)
    }

    private func disconnect() {
        wantConnected = false
        session.disconnect()
    }

    #if os(macOS)
    private var stream: some View {
        StreamView(session: session, image: session.image, touchMode: touchMode)
            .frame(minWidth: 320, minHeight: 200)
            .navigationTitle(host)
            .toolbar {
                ToolbarItemGroup { controls() }
                ToolbarItem { Text(status).monospacedDigit().foregroundStyle(.secondary) }
                ToolbarItem { Toggle("Ratón = táctil", isOn: $touchMode).help("El clic izquierdo y el pellizco del trackpad llegan como toques") }
                ToolbarItem { Button("Desconectar", action: disconnect) }
            }
    }
    #else
    @State private var showOverlay = true

    private var stream: some View {
        ZStack(alignment: .top) {
            StreamView(session: session, image: session.image).ignoresSafeArea()
            if showOverlay {
                HStack(spacing: 18) {
                    controls()
                    Text(status).font(.caption).monospacedDigit()
                    Button(action: disconnect) { Image(systemName: "xmark") }
                    Button { showOverlay = false } label: { Image(systemName: "chevron.up") }
                }
                .padding(.horizontal, 14).padding(.vertical, 8)
                .background(.ultraThinMaterial, in: Capsule())
            } else {
                Button { showOverlay = true } label: { Image(systemName: "chevron.down").padding(6) }
                    .background(.ultraThinMaterial, in: Circle())
            }
        }
        .statusBarHidden()
        .persistentSystemOverlays(.hidden)
    }
    #endif
}
