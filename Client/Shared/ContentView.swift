import SwiftUI

@main
struct RemotePlayerApp: App {
    var body: some Scene {
        WindowGroup { ContentView() }
    }
}

struct ContentView: View {
    @StateObject private var session = RemoteSession()
    @AppStorage("host") private var host = ""
    @AppStorage("port") private var port = 47800
    @AppStorage("token") private var token = ""
    @AppStorage("touchMode") private var touchMode = true
    @State private var gamepad: GamepadForwarder?
    @State private var wantConnected = false
    @State private var showConsole = false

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
            Button("Conectar", action: connect).keyboardShortcut(.defaultAction).disabled(host.trimmingCharacters(in: .whitespaces).isEmpty)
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
            Menu {
                Button("Refrescar assets") { session.command("refresh") }
                Button("Guardar todo") { session.command("save") }
                Button("Recompilar") { session.command("recompile") }
                Button("Reiniciar Unity") { session.command("restart") }
            } label: { Image(systemName: "hammer") }
            .help("Acciones del Editor")
        }
        .disabled(!session.isConnected)
    }

    private var sizePicker: some View {
        Picker("Resolución", selection: Binding(get: { session.sizeIndex }, set: { session.selectSize($0) })) {
            ForEach(Array(session.sizes.enumerated()), id: \.offset) { i, name in Text(name).tag(i) }
        }
        .disabled(session.sizes.isEmpty)
        .help("Resolución del Game view")
    }

    private var consoleButton: some View {
        let errors = session.logs.lazy.filter { $0.level == 2 }.count
        return Button { showConsole.toggle() } label: {
            Label(errors > 0 ? "Consola (\(errors))" : "Consola", systemImage: "terminal")
                .foregroundStyle(errors > 0 ? .red : .primary)
        }
        .help("Consola de Unity")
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
        HSplitView {
            StreamView(session: session, image: session.image, touchMode: touchMode)
                .overlay { BusyOverlay(session: session) }
                .frame(minWidth: 320, minHeight: 200)
            if showConsole { ConsoleView(session: session).frame(minWidth: 260, idealWidth: 380) }
        }
            .navigationTitle(host)
            .navigationSubtitle(status)
            .toolbar {
                // Icons only: text items overflowed into ">>" on normal window widths.
                ToolbarItemGroup { controls() }
                ToolbarItem { consoleButton.labelStyle(.iconOnly) }
                ToolbarItem {
                    Toggle(isOn: $touchMode) { Label("Ratón = táctil", systemImage: "hand.tap") }
                        .help("Ratón = táctil: el clic izquierdo y el pellizco del trackpad llegan como toques")
                }
                ToolbarItem { Menu { sizePicker.pickerStyle(.inline) } label: { Label("Resolución", systemImage: "aspectratio") }.help("Resolución del Game view") }
                ToolbarItem { Button(action: disconnect) { Label("Desconectar", systemImage: "xmark.circle") }.help("Desconectar") }
            }
    }
    #else
    @State private var showOverlay = true

    private var stream: some View {
        ZStack(alignment: .top) {
            StreamView(session: session, image: session.image).ignoresSafeArea()
            BusyOverlay(session: session).frame(maxHeight: .infinity)
            if showOverlay {
                HStack(spacing: 18) {
                    controls()
                    Text(status).font(.caption).monospacedDigit()
                    consoleButton.labelStyle(.iconOnly)
                    Menu { sizePicker } label: { Image(systemName: "aspectratio") }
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
        .sheet(isPresented: $showConsole) { ConsoleView(session: session).presentationDetents([.medium, .large]) }
        .statusBarHidden()
        .persistentSystemOverlays(.hidden)
    }
    #endif
}
