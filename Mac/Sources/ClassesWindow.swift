import AppKit
import SwiftUI
import UniformTypeIdentifiers
import RemoteKit

/// Klassen anlegen, Sitzplan eintippen oder aus CSV laden, Mitarbeit exportieren.
struct ClassesView: View {
    let book: Gradebook
    @State private var selection: String?
    init(book: Gradebook) { self.book = book; _selection = State(initialValue: book.plans.first?.id) }

    var body: some View {
        NavigationSplitView {
            List(book.plans, selection: $selection) { Text($0.name.isEmpty ? "Ohne Namen" : $0.name).tag($0.id) }
                .toolbar {
                    Button("Neue Klasse", systemImage: "plus") { add(SeatingPlan(name: "Neue Klasse")) }
                    Button("Aus CSV …", systemImage: "square.and.arrow.down") { importCSV() }
                }
                .navigationSplitViewColumnWidth(200)
        } detail: {
            if let plan = book.plans.first(where: { $0.id == selection }) {
                PlanEditor(book: book, plan: plan).id(plan.id)
            } else {
                Text("Links eine Klasse wählen oder mit + anlegen.\nSitzplan aus Excel: als CSV speichern und mit „Aus CSV …“ laden – jede Zelle ist ein Platz, die Tafel ist unten.")
                    .multilineTextAlignment(.center).foregroundStyle(.secondary).padding()
            }
        }
        .frame(width: 900, height: 620)
    }

    private func add(_ plan: SeatingPlan) { book.upsert(plan); selection = plan.id }

    private func importCSV() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.commaSeparatedText, .plainText]
        guard panel.runModal() == .OK, let url = panel.url,
              let data = try? Data(contentsOf: url) else { return }
        let text = String(data: data, encoding: .utf8) ?? String(data: data, encoding: .windowsCP1252) ?? ""
        add(SeatingPlan(name: url.deletingPathExtension().lastPathComponent, csv: text))
    }
}

struct PlanEditor: View {
    let book: Gradebook
    @State var plan: SeatingPlan

    var body: some View {
        let today = book.todayLog[plan.id] ?? [:]
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                TextField("Name der Klasse", text: $plan.name).font(.title2).textFieldStyle(.plain)
                Spacer()
                Button("Mitarbeit exportieren …", systemImage: "square.and.arrow.up") { export() }
                Button("Löschen", systemImage: "trash", role: .destructive) { book.delete(plan.id) }
            }
            HStack(spacing: 20) {
                Stepper("Reihen: \(plan.rows)", value: Binding(get: { plan.rows }, set: { plan.resize(rows: $0, cols: plan.cols) }), in: 1...15)
                Stepper("Plätze pro Reihe: \(plan.cols)", value: Binding(get: { plan.cols }, set: { plan.resize(rows: plan.rows, cols: $0) }), in: 1...15)
                Spacer()
                Text("\(plan.students.count) Schüler · \(book.log(plan.id).count) Stunden protokolliert").foregroundStyle(.secondary)
            }
            ScrollView([.horizontal, .vertical]) {
                Grid(horizontalSpacing: 6, verticalSpacing: 6) {
                    ForEach(0..<plan.rows, id: \.self) { r in
                        GridRow {
                            ForEach(0..<plan.cols, id: \.self) { c in
                                let i = r * plan.cols + c
                                VStack(spacing: 2) {
                                    TextField("frei", text: $plan.seats[i]).multilineTextAlignment(.center)
                                    Text(Participation.symbol(today[plan.seats[i]] ?? 0)).font(.caption.bold()).foregroundStyle(.green)
                                }
                                .frame(width: 110)
                            }
                        }
                    }
                }
                Text("Tafel").font(.caption).padding(.horizontal, 60).padding(.vertical, 4).background(.quaternary, in: Capsule())
                    .frame(maxWidth: .infinity).padding(.top, 8)
            }
        }
        .padding()
        .onChange(of: plan) { _, p in book.upsert(p) }
    }

    private func export() {
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.commaSeparatedText]
        panel.nameFieldStringValue = "Mitarbeit \(plan.name) \(Gradebook.today).csv"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        try? Participation.csv(plan: plan, log: book.log(plan.id)).write(to: url, atomically: true, encoding: .utf8)
    }
}

/// Eigenes Fenster (Menüleisten-App). Feste Größe aus demselben Grund wie bei der Einrichtung.
@MainActor
enum ClassesWindow {
    private static var window: NSWindow?

    static func show(_ book: Gradebook) {
        if window == nil {
            let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 900, height: 620), styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
            let host = NSHostingView(rootView: ClassesView(book: book))
            host.sizingOptions = []
            w.contentView = host
            w.title = "Klassen – Folienheld"
            w.isReleasedWhenClosed = false
            window = w
        }
        window?.center()
        window?.makeKeyAndOrderFront(nil)
        NSApp.activate()
    }
}
