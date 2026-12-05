import SwiftUI

@main
struct HopdropApp: App {
    @State private var model = AppModel()
    @State private var look = LookSettings()

    var body: some Scene {
        Window("Hopdrop", id: "main") {
            MainView()
                .environment(model)
                .environment(look)
                .preferredColorScheme(look.colorScheme)
                .frame(minWidth: 1040, minHeight: 640)
                .task { await model.start() }
        }
        .windowToolbarStyle(.unified)
        .defaultSize(width: 1200, height: 704)
        .commands { LookCommands(look: look) }

        #if DEBUG
        Window("Developer", id: "developer") {
            DevShellView()
                .environment(model)
        }
        .defaultSize(width: 720, height: 640)
        #endif
    }
}

/// The Style menu, until the settings panel exists, and a Develop menu in
/// debug builds.
struct LookCommands: Commands {
    @Bindable var look: LookSettings
    @Environment(\.openWindow) private var openWindow
    @AppStorage("debug.demo") private var demo = true

    var body: some Commands {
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
            Toggle("Show Demo Devices", isOn: $demo)
            Button("Open Developer Window") { openWindow(id: "developer") }
                .keyboardShortcut("d", modifiers: [.command, .option])
        }
        #endif
    }
}
