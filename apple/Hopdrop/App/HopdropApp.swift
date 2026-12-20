import SwiftUI

@main
struct HopdropApp: App {
    @NSApplicationDelegateAdaptor private var appDelegate: AppDelegate
    @Environment(\.openWindow) private var openWindow
    @State private var model: AppModel
    @State private var look: LookSettings
    @State private var settings: AppSettings
    @State private var store: Store

    init() {
        let model = AppModel()
        let look = LookSettings()
        let settings = AppSettings()
        AppSettings.applyLanguage(settings.language)
        model.prepare(settings.coreSettings)
        #if DEBUG
        let demo = UserDefaults.standard.object(forKey: "debug.demo") as? Bool ?? true
        #else
        let demo = false
        #endif
        _model = State(initialValue: model)
        _look = State(initialValue: look)
        _settings = State(initialValue: settings)
        let store = Store(look: look, settings: settings, model: model, demo: demo)
        _store = State(initialValue: store)
        AppDelegate.receive = { store.addFiles($0) }
        AppDelegate.store = store
    }

    var body: some Scene {
        // Registered here rather than in MainView so clicking the menu bar or
        // Dock still opens the window after a login launch with no restored windows.
        AppDelegate.openMain = { [openWindow] in openWindow(id: "main") }
        return scenes
    }

    @SceneBuilder
    private var scenes: some Scene {
        Window("Hopdrop", id: "main") {
            MainView()
                .environment(model)
                .environment(look)
                .environment(settings)
                .environment(store)
                .preferredColorScheme(look.colorScheme)
                .frame(minWidth: 1040, minHeight: 640)
        }
        .windowToolbarStyle(.unified)
        .defaultSize(width: 1200, height: 704)
        .commands { AppCommands(store: store, look: look) }

        #if DEBUG
        Window("Developer", id: "developer") {
            DevShellView()
                .environment(model)
        }
        .defaultSize(width: 720, height: 640)
        #endif
    }
}

/// Menu commands: settings, search, the pocket, the Style menu, and a
/// Develop menu in debug builds.
struct AppCommands: Commands {
    var store: Store
    @Bindable var look: LookSettings
    @Environment(\.openWindow) private var openWindow

    var body: some Commands {
        CommandGroup(after: .appInfo) {
            Button("Check for Updates…") {
                store.settingsTab = 5
                withAnimation(.easeInOut(duration: 0.28)) { store.flipped = true }
                AppDelegate.showMainWindow()
                store.updates.check()
            }
        }
        CommandGroup(replacing: .appSettings) {
            Button("Settings…") {
                withAnimation(.easeInOut(duration: 0.28)) { store.flipped = true }
                AppDelegate.showMainWindow()
            }
            .keyboardShortcut(",")
        }
        CommandGroup(replacing: .newItem) {
            Button("Add Files…") { store.chooseFiles() }
                .keyboardShortcut("o")
            Button("Write Text…") { store.openText() }
                .keyboardShortcut("t")
            Button("New Batch") { withAnimation { store.emptyPocket() } }
                .keyboardShortcut("n")
                .disabled(store.pocket == nil)
        }
        CommandGroup(after: .textEditing) {
            Divider()
            Button("Search") { store.openSearch() }
            .keyboardShortcut("k")
        }
        CommandMenu("Go") {
            Button("History") { withAnimation { store.flipped = false; store.toggle(.history) } }
                .keyboardShortcut("y")
            Button("Receive") { withAnimation { store.flipped = false; store.toggle(.me) } }
                .keyboardShortcut("r")
            Button("Invite Someone Far Away") { withAnimation { store.flipped = false; store.toggle(.invite) } }
                .keyboardShortcut("i")
        }
        CommandMenu("Style") {
            Picker("Style", selection: $look.style) {
                ForEach(ThemeStyle.allCases) { Text($0.traits.name).tag($0) }
            }
            .pickerStyle(.inline)
            Divider()
            Picker("Appearance", selection: $look.appearance) {
                ForEach(AppearanceChoice.allCases) { Text($0.label).tag($0) }
            }
            Picker("Material", selection: $look.material) {
                Text("Solid").tag(SurfaceMaterial.solid)
                Text("Glass").tag(SurfaceMaterial.glass)
            }
        }
        #if DEBUG
        CommandMenu("Develop") {
            Toggle("Show Demo Devices", isOn: Binding(
                get: { store.demo },
                set: {
                    UserDefaults.standard.set($0, forKey: "debug.demo")
                    store.setDemo($0)
                }))
            Divider()
            Button("Knock") { store.startIncoming() }.disabled(!store.demo)
            Button("Across 2 NATs") { store.sendAcrossNATs() }.disabled(!store.demo)
            Button("Crowded Network") { withAnimation { store.toggleCrowd() } }.disabled(!store.demo)
            Button("Reset Demo") { withAnimation { store.resetDemo() } }.disabled(!store.demo)
            Divider()
            Button("Open Developer Window") { openWindow(id: "developer") }
                .keyboardShortcut("d", modifiers: [.command, .option])
        }
        #endif
    }
}
