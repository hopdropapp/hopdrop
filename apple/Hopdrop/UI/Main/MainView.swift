import SwiftUI

/// The main window: title bar, the style's strip, the orbit with the flight
/// log beside it, and the dock.
struct MainView: View {
    @Environment(AppModel.self) private var model
    @Environment(LookSettings.self) private var look
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @AppStorage("debug.demo") private var demo = true
    @State private var query = ""

    var body: some View {
        let theme = look.theme(systemDark: colorScheme == .dark, reduceTransparency: reduceTransparency)
        #if DEBUG
        let data = demo ? ScreenData.demo : model.screen
        #else
        let data = model.screen
        #endif
        VStack(spacing: 0) {
            StyleStrip()
            ZStack(alignment: .topTrailing) {
                StageBackground()
                StageView(data: data, reservedRight: 362)
                FlightLogCard(log: data.log)
                    .padding(.top, 12)
                    .padding(.trailing, 14)
            }
            .clipped()
            DockBar(data: data)
        }
        .background {
            if theme.isGlass {
                theme.palette.win.opacity(theme.dark ? 0.35 : 0.45)
            } else {
                theme.palette.win
            }
        }
        .containerBackground(for: .window) {
            if theme.isGlass {
                Rectangle().fill(.ultraThinMaterial)
            } else {
                theme.palette.win
            }
        }
        .environment(\.theme, theme)
        .toolbar {
            HeaderToolbar(theme: theme, subtitle: data.subtitle, query: $query) {
                look.appearance = theme.dark ? .light : .dark
            }
        }
        .toolbar(removing: .title)
        .toolbarBackground(theme.isGlass ? AnyShapeStyle(.clear) : AnyShapeStyle(theme.palette.win), for: .windowToolbar)
        .tint(theme.palette.accent)
        .animation(.easeInOut(duration: 0.25), value: look.style)
    }
}
