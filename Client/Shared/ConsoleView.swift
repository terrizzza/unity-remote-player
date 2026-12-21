import SwiftUI

/// Mirror of the Unity Console: level filters with counts, Clear, tap a row to see its stack trace.
struct ConsoleView: View {
    @ObservedObject var session: RemoteSession
    @State private var shown: Set<Int> = [0, 1, 2]
    @State private var expanded: Set<UUID> = []

    private static let icons = ["info.circle.fill", "exclamationmark.triangle.fill", "xmark.octagon.fill"]
    private static let colors: [Color] = [.secondary, .yellow, .red]

    var body: some View {
        let counts = (0...2).map { l in session.logs.lazy.filter { $0.level == l }.count }
        VStack(spacing: 0) {
            HStack(spacing: 12) {
                Button("Limpiar") { session.logs.removeAll(); expanded.removeAll() }
                Spacer()
                ForEach(0...2, id: \.self) { l in
                    Button {
                        if shown.contains(l) { shown.remove(l) } else { shown.insert(l) }
                    } label: {
                        Label("\(counts[l])", systemImage: Self.icons[l])
                            .foregroundStyle(Self.colors[l])
                            .opacity(shown.contains(l) ? 1 : 0.35)
                    }
                    .buttonStyle(.borderless)
                }
            }
            .padding(.horizontal, 10).padding(.vertical, 6)
            Divider()
            ScrollViewReader { proxy in
                List(session.logs.filter { shown.contains($0.level) }) { e in
                    row(e).id(e.id)
                }
                .listStyle(.plain)
                .onChange(of: session.logs.count) {
                    if let last = session.logs.last { proxy.scrollTo(last.id, anchor: .bottom) }
                }
            }
        }
    }

    private func row(_ e: LogEntry) -> some View {
        let open = expanded.contains(e.id)
        return VStack(alignment: .leading, spacing: 4) {
            HStack(alignment: .top, spacing: 6) {
                Image(systemName: Self.icons[e.level]).foregroundStyle(Self.colors[e.level])
                Text(e.message).lineLimit(open ? nil : 2).textSelection(.enabled)
            }
            if open && !e.stack.isEmpty {
                Text(e.stack).font(.caption.monospaced()).foregroundStyle(.secondary).textSelection(.enabled)
            }
        }
        .font(.callout)
        .frame(maxWidth: .infinity, alignment: .leading)
        .contentShape(Rectangle())
        .onTapGesture { if open { expanded.remove(e.id) } else { expanded.insert(e.id) } }
        .listRowBackground(e.level == 2 ? Color.red.opacity(0.15) : e.level == 1 ? Color.yellow.opacity(0.08) : Color.clear)
    }
}

/// "Compilando…" / "Recargando Unity…" over the frozen frame while the Editor is busy.
struct BusyOverlay: View {
    @ObservedObject var session: RemoteSession

    private var title: String? {
        switch session.busy {
        case "compiling": "Compilando scripts…"
        case "importing": "Importando assets…"
        case "switching": session.editorState == "editing" ? "Entrando en Play…" : "Saliendo de Play…"
        case "reloading": "Recargando Unity…"
        case "working": "Cargando…"
        case "errors": "⛔️ Errores de compilación"
        default: nil
        }
    }

    var body: some View {
        if let title {
            VStack(spacing: 10) {
                if session.busy != "errors" {
                    if let p = session.busyProgress { ProgressView(value: p).frame(width: 220) } else { ProgressView() }
                }
                Text(title).font(.headline)
                if let d = session.busyDetail, !d.isEmpty { Text(d).font(.caption).foregroundStyle(.secondary) }
            }
            .padding(20)
            .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 14))
            .allowsHitTesting(false)
        }
    }
}
