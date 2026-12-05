import SwiftUI

/// The bottom bar: the pocket, the shelf of earlier batches, and whatever is
/// in flight right now.
struct DockBar: View {
    @Environment(\.theme) private var theme
    var data: ScreenData

    var body: some View {
        HStack(spacing: 10) {
            if let pocket = data.pocket {
                PocketCard(batch: pocket)
            } else {
                EmptyPocket()
            }
            ForEach(data.shelf) { ShelfTile(batch: $0) }
            if !data.shelf.isEmpty { MoreTile() }
            ForEach(data.live) { LiveCard(transfer: $0) }
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 16)
        .frame(height: 92)
        .background(theme.isGlass ? AnyShapeStyle(.clear) : AnyShapeStyle(theme.palette.win))
        .overlay(alignment: .top) { Rectangle().fill(theme.palette.line).frame(height: 1) }
    }
}

private struct PocketCard: View {
    @Environment(\.theme) private var theme
    var batch: Batch

    var body: some View {
        let p = theme.palette
        HStack(spacing: 12) {
            FileStack(kinds: batch.kinds)
            VStack(alignment: .leading, spacing: 1) {
                Text(theme.title(batch.name)).font(theme.display(15)).foregroundStyle(p.text)
                Text(batch.meta).font(.system(size: 11.5)).foregroundStyle(p.muted)
                Text("Click bubbles to \(theme.traits.verb.lowercased())")
                    .font(.system(size: 11.5, weight: .semibold)).foregroundStyle(p.ink)
            }
            .lineLimit(1)
            Spacer(minLength: 4)
            VStack(spacing: 4) {
                SmallButton(title: "+")
                SmallButton(title: "New")
            }
        }
        .padding(.leading, 8)
        .padding(.trailing, 12)
        .frame(width: 290, height: 64)
        .surface(RoundedRectangle(cornerRadius: theme.traits.radius, style: .continuous),
                 fill: p.card, border: p.cardBorder, shadows: p.btnShadow)
    }
}

private struct EmptyPocket: View {
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(theme.title("Empty pocket")).font(theme.display(15))
            Text("Drop files here, paste, or type a note").font(.system(size: 11.5)).foregroundStyle(theme.palette.muted)
        }
        .padding(.horizontal, 12)
        .frame(width: 290, height: 64, alignment: .leading)
        .background(theme.palette.field, in: .rect(cornerRadius: theme.traits.radius))
        .overlay(RoundedRectangle(cornerRadius: theme.traits.radius).strokeBorder(theme.palette.ink, style: StrokeStyle(lineWidth: 2, dash: [6, 4])))
    }
}

/// Three fanned file cards, like the design's pocket.
private struct FileStack: View {
    @Environment(\.theme) private var theme
    var kinds: [String]

    var body: some View {
        let p = theme.palette
        let fills = [p.pkt, p.c2, p.card]
        let inks = [p.onAccent, p.c2Text, p.text]
        ZStack {
            ForEach(Array(kinds.prefix(3).enumerated()), id: \.offset) { i, kind in
                RoundedRectangle(cornerRadius: 4)
                    .fill(fills[i])
                    .overlay(RoundedRectangle(cornerRadius: 4).strokeBorder(p.pktStroke, lineWidth: 1))
                    .overlay(alignment: .bottomLeading) {
                        Text(kind).font(.system(size: 7, weight: .heavy)).foregroundStyle(inks[i]).padding(4)
                    }
                    .frame(width: 30, height: 38)
                    .rotationEffect(.degrees(Double(i - 1) * -10))
                    .offset(x: CGFloat(i) * 8 - 8)
            }
        }
        .frame(width: 56, height: 50)
    }
}

private struct SmallButton: View {
    @Environment(\.theme) private var theme
    var title: String

    var body: some View {
        Button {} label: {
            Text(title)
                .font(.system(size: 12, weight: .bold))
                .foregroundStyle(theme.palette.text)
                .frame(minWidth: 40, minHeight: 24)
                .padding(.horizontal, 2)
                .background(theme.palette.field, in: .rect(cornerRadius: min(theme.traits.controlRadius, 12)))
                .overlay(RoundedRectangle(cornerRadius: min(theme.traits.controlRadius, 12)).strokeBorder(theme.palette.line))
        }
        .buttonStyle(.plain)
    }
}

private struct ShelfTile: View {
    @Environment(\.theme) private var theme
    var batch: Batch

    var body: some View {
        let p = theme.palette
        VStack(spacing: 4) {
            Text(batch.kinds.first ?? "")
                .font(.system(size: 8, weight: .heavy))
                .foregroundStyle(p.onAccent)
                .frame(width: 28, height: 28)
                .background(p.pkt, in: .rect(cornerRadius: 4))
            Text("→\(batch.sentTo)").font(.system(size: 10.5, weight: .semibold)).foregroundStyle(p.okFg)
        }
        .frame(width: 50, height: 64)
        .background(p.card, in: .rect(cornerRadius: min(theme.traits.radius, 14)))
        .overlay(RoundedRectangle(cornerRadius: min(theme.traits.radius, 14)).strokeBorder(p.line))
    }
}

private struct MoreTile: View {
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(spacing: 4) {
            Text("⋯").font(.system(size: 16, weight: .bold))
            Text("all").font(.system(size: 10.5))
        }
        .foregroundStyle(theme.palette.text)
        .frame(width: 50, height: 64)
        .background(theme.palette.card, in: .rect(cornerRadius: min(theme.traits.radius, 14)))
        .overlay(RoundedRectangle(cornerRadius: min(theme.traits.radius, 14)).strokeBorder(theme.palette.line))
    }
}

private struct LiveCard: View {
    @Environment(\.theme) private var theme
    var transfer: LiveTransfer

    var body: some View {
        let p = theme.palette
        HStack(spacing: 12) {
            Circle().fill(p.arc).frame(width: 14, height: 14)
                .overlay(Circle().strokeBorder(p.pktStroke.opacity(0.6), lineWidth: 1))
            VStack(alignment: .leading, spacing: 3) {
                HStack {
                    Text((transfer.outgoing ? "→ " : "← ") + transfer.title)
                        .font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                    Spacer()
                    Text("\(Int(transfer.fraction * 100))%")
                        .font(.system(size: 12.5, weight: .semibold)).foregroundStyle(p.ink).monospacedDigit()
                }
                Text(transfer.detail).font(.system(size: 11.5)).foregroundStyle(p.muted)
                GeometryReader { g in
                    ZStack(alignment: .leading) {
                        Capsule().fill(p.track)
                        Capsule().fill(p.arc).frame(width: g.size.width * transfer.fraction)
                    }
                }
                .frame(height: 4)
            }
            .lineLimit(1)
        }
        .padding(.horizontal, 14)
        .frame(width: 220, height: 64)
        .background(p.card, in: .rect(cornerRadius: min(theme.traits.radius, 14)))
        .overlay(RoundedRectangle(cornerRadius: min(theme.traits.radius, 14)).strokeBorder(p.line))
    }
}
