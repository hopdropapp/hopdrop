import SwiftUI

extension Palette {
    /// The button border, or a hairline when the style has none.
    var softBtnBorder: Stroke { btnBorder.width == 0 ? Stroke(width: 1, dash: [], color: line) : btnBorder }
    var softCardBorder: Stroke { cardBorder.width == 0 ? Stroke(width: 1, dash: [], color: line) : cardBorder }
}

extension Theme {
    /// Corner radius for a control of the given height.
    func controlRadius(_ height: CGFloat) -> CGFloat { min(traits.controlRadius, height / 2) }
    var smallRadius: CGFloat { min(traits.controlRadius, 10) }
    var popRadius: CGFloat { min(traits.radius, 16) }
    /// The outline of a control at any size: a pill in round styles, the
    /// style's own corner otherwise. Switches, bars and small buttons use it.
    var controlShape: ClampedRect { ClampedRect(radius: traits.controlRadius) }
    /// A tag, badge or chip: the style's corner, never rounder than `cap`.
    func tagShape(_ cap: CGFloat) -> ClampedRect { ClampedRect(radius: min(traits.controlRadius, cap)) }
}

/// A rounded rectangle whose corners never pass half its shorter side, so a
/// style's "999" radius makes a pill or a circle at any size.
nonisolated struct ClampedRect: InsettableShape {
    var radius: CGFloat
    var inset: CGFloat = 0

    func path(in rect: CGRect) -> Path {
        let r = rect.insetBy(dx: inset, dy: inset)
        let corner = max(0, min(radius - inset, min(r.width, r.height) / 2))
        return RoundedRectangle(cornerRadius: corner, style: .continuous).path(in: r)
    }

    func inset(by amount: CGFloat) -> ClampedRect {
        var s = self
        s.inset += amount
        return s
    }
}


// MARK: - Words

extension LocalizedStringResource {
    /// Text that is already in the reader's language, or in none: a device,
    /// a file or a folder name. It passes through the catalog unchanged.
    static func verbatim(_ text: String) -> LocalizedStringResource { "\(text)" }
}
// MARK: - Buttons

/// The design's buttons: primary (accent), secondary (card), danger, and the
/// dashed prototype button.
struct ThemedButtonStyle: ButtonStyle {
    enum Kind { case primary, secondary, danger, proto }
    var kind: Kind = .secondary
    var height: CGFloat = 32
    @Environment(\.theme) private var theme
    @Environment(\.isEnabled) private var enabled

    func makeBody(configuration: Configuration) -> some View {
        let p = theme.palette
        let shape = RoundedRectangle(cornerRadius: theme.controlRadius(height), style: .continuous)
        let label = configuration.label
            .font(.system(size: height < 30 ? 12 : 13, weight: .semibold))
            .lineLimit(1)
            .padding(.horizontal, height < 30 ? 10 : 14)
            .frame(height: height)
            .contentShape(shape)
        Group {
            switch kind {
            case .primary:
                if theme.isGlass {
                    // Glass surfaces only take a faint tint, which reads as
                    // disabled here: the main action keeps its full accent.
                    label.foregroundStyle(p.onAccent)
                        .glassEffect(.regular.tint(p.accent), in: shape)
                } else {
                    label.foregroundStyle(p.onAccent)
                        .surface(shape, fill: p.accent, border: p.btnBorder, shadows: shadows(p))
                }
            case .secondary:
                label.foregroundStyle(p.text)
                    .surface(shape, fill: p.card, border: p.softBtnBorder, shadows: shadows(p))
            case .danger:
                label.foregroundStyle(p.softText)
                    .surface(shape, fill: p.card, border: p.softBtnBorder, shadows: shadows(p))
            case .proto:
                label.foregroundStyle(p.ink)
                    .overlay(shape.strokeBorder(p.ink, style: StrokeStyle(lineWidth: 1.5, dash: [4, 3])))
            }
        }
        // Faded as one piece, so the fill doesn't show the layers under it.
        .compositingGroup()
        .opacity(enabled ? 1 : 0.45)
        .offset(y: configuration.isPressed ? 1 : 0)
        .brightness(configuration.isPressed ? -0.04 : 0)
    }
}

extension ThemedButtonStyle {
    /// A disabled button sits flat: no lift to suggest it can be pressed.
    private func shadows(_ p: Palette) -> [Shadow] { enabled ? p.btnShadow : [] }
}

extension ButtonStyle where Self == ThemedButtonStyle {
    static var primary: ThemedButtonStyle { ThemedButtonStyle(kind: .primary) }
    static var secondary: ThemedButtonStyle { ThemedButtonStyle(kind: .secondary) }
    static var danger: ThemedButtonStyle { ThemedButtonStyle(kind: .danger) }
    static var proto: ThemedButtonStyle { ThemedButtonStyle(kind: .proto) }
    static func small(_ kind: ThemedButtonStyle.Kind = .secondary) -> ThemedButtonStyle { ThemedButtonStyle(kind: kind, height: 26) }
}

/// A plain row button that highlights on hover. The highlight reaches
/// `inset` past the content on both sides, so the content stays lined up
/// with the card while the highlight has room around it.
struct RowButtonStyle: ButtonStyle {
    static let inset: CGFloat = 10
    var radius: CGFloat = 8
    @Environment(\.theme) private var theme
    @State private var hovering = false

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .padding(.horizontal, Self.inset)
            .contentShape(Rectangle())
            .background(theme.palette.field.opacity(hovering || configuration.isPressed ? 1 : 0), in: .rect(cornerRadius: radius))
            .padding(.horizontal, -Self.inset)
            .onHover { hovering = $0 }
    }
}

extension View {
    /// Lets row highlights inside a scroll view reach past its edges.
    func rowHighlightRoom() -> some View {
        contentMargins(.horizontal, RowButtonStyle.inset, for: .scrollContent)
            .padding(.horizontal, -RowButtonStyle.inset)
    }
}

// MARK: - Card parts

/// The small tilted label at the top of a card.
struct Kicker: View {
    @Environment(\.theme) private var theme
    var text: LocalizedStringResource
    var warn = false

    var body: some View {
        let p = theme.palette
        Text(String(localized: text).uppercased())
            .font(.system(size: 10.5, weight: .heavy))
            .tracking(1.05)
            .foregroundStyle(warn ? p.warnFg : p.softText)
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .background(warn ? p.warnBg : p.soft, in: .rect(cornerRadius: min(theme.traits.controlRadius, 6)))
            .rotationEffect(.degrees(theme.traits.tilt * 3))
    }
}

struct CloseButton: View {
    @Environment(\.theme) private var theme
    var action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: "xmark")
                .font(.system(size: 10, weight: .bold))
                .foregroundStyle(theme.palette.muted)
                .frame(width: 26, height: 26)
                .background(theme.palette.track, in: theme.controlShape)
        }
        .buttonStyle(.plain)
        .accessibilityLabel("Close")
        .help("Close")
    }
}

/// Kicker on the left, close button on the right.
struct CardHeader: View {
    var kicker: LocalizedStringResource
    var warn = false
    var close: (() -> Void)?

    var body: some View {
        HStack {
            Kicker(text: kicker, warn: warn)
            Spacer()
            if let close { CloseButton(action: close) }
        }
        .frame(minHeight: 24)
    }
}

/// A card title in the style's display face.
struct CardTitle: View {
    @Environment(\.theme) private var theme
    var text: LocalizedStringResource
    var size: CGFloat = 20

    var body: some View {
        Text(theme.title(String(localized: text)))
            .font(theme.display(size))
            .foregroundStyle(theme.palette.text)
            .lineLimit(2)
            .fixedSize(horizontal: false, vertical: true)
    }
}

/// Small muted text.
struct Small: View {
    @Environment(\.theme) private var theme
    var text: LocalizedStringResource

    init(_ text: LocalizedStringResource) { self.text = text }

    var body: some View {
        Text(text)
            .font(.system(size: 11.5))
            .foregroundStyle(theme.palette.muted)
            .fixedSize(horizontal: false, vertical: true)
    }
}

/// A box on the soft accent tint, for steps and tips.
struct SoftBox<Content: View>: View {
    @Environment(\.theme) private var theme
    @ViewBuilder var content: Content

    var body: some View {
        VStack(alignment: .leading, spacing: 5) { content }
            .font(.system(size: 12.5))
            .foregroundStyle(theme.palette.text)
            .padding(.horizontal, 12)
            .padding(.vertical, 10)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(theme.palette.soft, in: .rect(cornerRadius: min(theme.traits.radius, 12)))
    }
}

/// Numbered steps in a soft box.
struct Steps: View {
    var items: [Text]

    var body: some View {
        SoftBox {
            ForEach(Array(items.enumerated()), id: \.offset) { i, t in
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    Text("\(i + 1).").monospacedDigit()
                    t.fixedSize(horizontal: false, vertical: true)
                }
            }
        }
    }
}

// MARK: - Inputs

/// Two or three options in a pill track.
struct SegmentedTabs: View {
    @Environment(\.theme) private var theme
    var labels: [LocalizedStringResource]
    @Binding var selection: Int
    var disabled = false

    var body: some View {
        let p = theme.palette
        let r = theme.traits.controlRadius >= 999 ? 999 : theme.traits.controlRadius
        HStack(spacing: 0) {
            ForEach(Array(labels.enumerated()), id: \.offset) { i, label in
                Button {
                    withAnimation(.snappy(duration: 0.2)) { selection = i }
                } label: {
                    Text(label)
                        .font(.system(size: 12.5, weight: selection == i ? .bold : .medium))
                        .foregroundStyle(p.text)
                        .frame(maxWidth: .infinity)
                        .frame(height: 28)
                        .background {
                            if selection == i {
                                RoundedRectangle(cornerRadius: min(r, 14), style: .continuous)
                                    .fill(p.card)
                                    .shadow(color: .black.opacity(0.12), radius: 1.5, y: 1)
                            }
                        }
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(selection == i ? .isSelected : [])
            }
        }
        // Its own highlight moves even where the content it switches doesn't.
        .animation(.snappy(duration: 0.2), value: selection)
        .padding(3)
        .background(p.track, in: .rect(cornerRadius: min(r, 17), style: .continuous))
        .disabled(disabled)
        .opacity(disabled ? 0.45 : 1)
    }
}

/// An on/off switch in the accent color.
struct ThemedSwitch: View {
    @Environment(\.theme) private var theme
    var label: LocalizedStringResource
    @Binding var isOn: Bool
    var disabled = false

    var body: some View {
        let p = theme.palette
        Button {
            withAnimation(.snappy(duration: 0.18)) { isOn.toggle() }
        } label: {
            theme.controlShape
                .fill(isOn ? p.accent : p.track)
                .overlay(alignment: isOn ? .trailing : .leading) {
                    theme.controlShape.inset(by: 2.5)
                        .fill(.white)
                        .shadow(color: .black.opacity(0.2), radius: 1, y: 1)
                        .frame(width: 22, height: 22)
                }
                .frame(width: 38, height: 22)
        }
        .buttonStyle(.plain)
        .disabled(disabled)
        .opacity(disabled ? 0.45 : 1)
        .accessibilityLabel(Text(label))
        .accessibilityValue(isOn ? "On" : "Off")
        .accessibilityAddTraits(.isToggle)
    }
}

/// A slider drawn in the style: a track and a handle in the control shape.
struct ThemedSlider: View {
    @Environment(\.theme) private var theme
    @Environment(\.isEnabled) private var enabled
    @Binding var value: Double
    var range: ClosedRange<Double>
    var step: Double = 1

    private static let handle: CGFloat = 16

    var body: some View {
        let p = theme.palette
        let span = range.upperBound - range.lowerBound
        let fraction = span > 0 ? (min(max(value, range.lowerBound), range.upperBound) - range.lowerBound) / span : 0
        GeometryReader { g in
            let travel = max(g.size.width - Self.handle, 1)
            ZStack(alignment: .leading) {
                theme.controlShape.fill(p.track).frame(height: 4)
                theme.controlShape.fill(p.accent).frame(width: Self.handle / 2 + travel * fraction, height: 4)
                theme.controlShape
                    .fill(Color.white)
                    .overlay(theme.controlShape.strokeBorder(p.line))
                    .shadow(color: .black.opacity(0.2), radius: 1.5, y: 1)
                    .frame(width: Self.handle, height: Self.handle)
                    .offset(x: travel * fraction)
            }
            .frame(maxHeight: .infinity)
            .contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0).onChanged { drag in
                guard enabled else { return }
                let f = min(max((drag.location.x - Self.handle / 2) / travel, 0), 1)
                set(range.lowerBound + f * span)
            })
        }
        .frame(height: 22)
        .accessibilityElement()
        .accessibilityValue("\(Int(value))")
        .accessibilityAdjustableAction { direction in
            switch direction {
            case .increment: set(value + step)
            case .decrement: set(value - step)
            @unknown default: break
            }
        }
    }

    private func set(_ v: Double) {
        let stepped = step > 0 ? (v / step).rounded() * step : v
        value = min(max(stepped, range.lowerBound), range.upperBound)
    }
}

/// A checkbox in the style's corner, filled with the accent when on.
struct ThemedCheckbox: View {
    @Environment(\.theme) private var theme
    var label: LocalizedStringResource
    @Binding var isOn: Bool

    var body: some View {
        let p = theme.palette
        let box = theme.tagShape(4)
        Button {
            isOn.toggle()
        } label: {
            HStack(spacing: 7) {
                box.fill(isOn ? p.accent : p.field)
                    .overlay(box.strokeBorder(isOn ? p.accent : p.muted, lineWidth: 1.2))
                    .overlay {
                        Image(systemName: "checkmark")
                            .font(.system(size: 9, weight: .heavy))
                            .foregroundStyle(p.onAccent)
                            .opacity(isOn ? 1 : 0)
                    }
                    .frame(width: 15, height: 15)
                Text(label).font(.system(size: 13)).foregroundStyle(p.text)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(Text(label))
        .accessibilityValue(isOn ? "On" : "Off")
        .accessibilityAddTraits(.isToggle)
    }
}

/// A one-line text field on the field color.
struct ThemedField: View {
    @Environment(\.theme) private var theme
    var placeholder: LocalizedStringResource
    @Binding var text: String
    var mono = false
    var onSubmit: () -> Void = {}

    var body: some View {
        let p = theme.palette
        let font: Font = mono ? .system(size: 12, design: .monospaced) : .system(size: 13)
        TextField(text: $text, prompt: Text(verbatim: "")) { Text(placeholder) }
            .textFieldStyle(.plain)
            .font(font)
            .foregroundStyle(p.text)
            .fieldPrompt(placeholder, font: font, shown: text.isEmpty)
            .padding(.horizontal, 10)
            .frame(height: 32)
            .background(p.field, in: .rect(cornerRadius: theme.smallRadius))
            .overlay(RoundedRectangle(cornerRadius: theme.smallRadius).strokeBorder(p.line))
            .onSubmit(onSubmit)
    }
}

extension View {
    /// A plain text field's placeholder, drawn where its text goes. AppKit
    /// draws its own a little to the right of the text, so it jumped left
    /// as the cursor went in. Give the field an empty prompt to use this.
    func fieldPrompt(_ prompt: LocalizedStringResource, font: Font, shown: Bool) -> some View {
        overlay(alignment: .leading) {
            if shown {
                Text(prompt)
                    .font(font)
                    .foregroundStyle(Color(nsColor: .placeholderTextColor))
                    .lineLimit(1)
                    .allowsHitTesting(false)
                    .accessibilityHidden(true)
            }
        }
    }
}

/// Something to copy: the words in the style's face, or a code in monospace.
struct CopyRow: View {
    enum Look { case words, mono }
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var text: String
    var shown: String?
    var look: Look = .mono
    var key: String
    var message: LocalizedStringResource

    /// The box and the Copy button share one height.
    private var height: CGFloat { look == .words ? 38 : 30 }

    var body: some View {
        let p = theme.palette
        HStack(spacing: 6) {
            Group {
                switch look {
                case .words:
                    Text(theme.title(shown ?? text))
                        .font(theme.display(theme.traits.uppercase ? 18 : 22))
                        // Wide display faces shrink the words rather than cut one.
                        .minimumScaleFactor(0.6)
                        .foregroundStyle(p.softText)
                        .padding(.horizontal, 12)
                        .frame(maxWidth: .infinity, minHeight: height, alignment: .leading)
                        .background(p.soft, in: .rect(cornerRadius: theme.smallRadius))
                case .mono:
                    Text(shown ?? text)
                        .font(.system(size: 11.5, design: .monospaced))
                        // Shrink a little before cutting the middle out of a short link.
                        .minimumScaleFactor(shown == nil ? 1 : 0.8)
                        .foregroundStyle(p.text)
                        .padding(.horizontal, 9)
                        .frame(maxWidth: .infinity, minHeight: height, alignment: .leading)
                        .background(p.field, in: .rect(cornerRadius: min(theme.traits.controlRadius, 8)))
                        .overlay(RoundedRectangle(cornerRadius: min(theme.traits.controlRadius, 8)).strokeBorder(p.line))
                }
            }
            .lineLimit(1)
            .truncationMode(.middle)
            // Not selectable: the Copy button takes it whole, and selectable
            // text made the pointer flick between arrow and I-beam over it.
            Button(store.copyLabel(key)) { store.copy(text, key: key, message: String(localized: message)) }
                .buttonStyle(ThemedButtonStyle(kind: .secondary, height: height))
                .frame(minWidth: 64)
        }
    }
}

// MARK: - Surfaces

extension View {
    /// A floating panel: card fill, soft border, a deep shadow.
    func popoverSurface() -> some View {
        modifier(PopoverSurface())
    }

    /// The side cards' frame: padding, card surface, fixed width.
    func laneCard() -> some View {
        modifier(LaneCardSurface())
    }
}

private struct PopoverSurface: ViewModifier {
    @Environment(\.theme) private var theme

    func body(content: Content) -> some View {
        let p = theme.palette
        content
            .surface(RoundedRectangle(cornerRadius: theme.popRadius, style: .continuous),
                     fill: p.card, border: p.softCardBorder, shadows: [])
            // One shadow for the whole card, not one under every row in it.
            .compositingGroup()
            .shadow(color: .black.opacity(0.28), radius: 22, y: 18)
    }
}

private struct LaneCardSurface: ViewModifier {
    func body(content: Content) -> some View {
        content
            .padding(16)
            .frame(width: 348, alignment: .leading)
            .themedCard()
    }
}

/// The arrow badge for sent and received rows.
struct DirectionBadge: View {
    @Environment(\.theme) private var theme
    var outgoing: Bool

    var body: some View {
        let p = theme.palette
        Image(systemName: outgoing ? "arrow.up.right" : "arrow.down.left")
            .font(.system(size: 12, weight: .heavy))
            .foregroundStyle(outgoing ? p.softText : p.okFg)
            .frame(width: 28, height: 28)
            .background(outgoing ? p.soft : p.okBg, in: theme.traits.bubbleShape.shape)
    }
}

/// A slider with its value on the right.
struct ValueSlider: View {
    @Environment(\.theme) private var theme
    @Binding var value: Double
    var range: ClosedRange<Double>
    var text: LocalizedStringResource
    var disabled = false

    var body: some View {
        HStack(spacing: 10) {
            ThemedSlider(value: $value, range: range)
                .frame(width: 200)
            Text(text)
                .font(.system(size: 11.5).monospacedDigit())
                .foregroundStyle(theme.palette.muted)
                .frame(width: 58, alignment: .trailing)
        }
        .disabled(disabled)
        .opacity(disabled ? 0.45 : 1)
    }
}
