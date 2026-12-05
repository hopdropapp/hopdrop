import SwiftUI

@main
struct HopdropApp: App {
    @State private var model = AppModel()

    var body: some Scene {
        Window("Hopdrop", id: "main") {
            DevShellView()
                .environment(model)
                .task { await model.start() }
        }
        .defaultSize(width: 720, height: 640)
    }
}
