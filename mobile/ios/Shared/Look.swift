import SentriPetKit
import SwiftUI
import WidgetKit

extension Color {
    /// 0xAARRGGBB from the snapshot.
    init(argb: UInt32) {
        self.init(.sRGB,
                  red: Double((argb >> 16) & 0xFF) / 255,
                  green: Double((argb >> 8) & 0xFF) / 255,
                  blue: Double(argb & 0xFF) / 255,
                  opacity: 1)
    }

    /// The ring's colour by the quota left: green, orange below 30 %, red below 12 % (as on the desktop).
    static func level(_ left: Double?) -> Color {
        switch Level.of(left) {
        case .none: return .gray
        case .good: return .green
        case .low: return .orange
        case .critical: return .red
        }
    }

    /// The jelly pet's ink (eyes, mouth, outline).
    static let petInk = Color(.sRGB, red: 43 / 255, green: 33 / 255, blue: 30 / 255, opacity: 1)
    static let petGreen = Color(.sRGB, red: 69 / 255, green: 209 / 255, blue: 160 / 255, opacity: 1)
    static let iconBackground = Color(.sRGB, red: 27 / 255, green: 30 / 255, blue: 38 / 255, opacity: 1)
}

extension Provider {
    /// How full its ring is (0–1; nil = an empty track) and in which colour.
    func ring(_ now: Date) -> (fraction: Double?, color: Color) {
        if endless { return (fraction: 1.0, color: Color.green) }
        let left = remainingAt(now)
        return (fraction: left.map { $0 / 100 }, color: Color.level(left))
    }
}

/// A ring that fills clockwise from the top, like the Activity rings: round ends on a faint track of the same colour.
struct Ring<Content: View>: View {
    let fraction: Double?
    let color: Color
    let lineWidth: CGFloat
    let content: Content

    init(fraction: Double?, color: Color, lineWidth: CGFloat, @ViewBuilder content: () -> Content) {
        self.fraction = fraction
        self.color = color
        self.lineWidth = lineWidth
        self.content = content()
    }

    var body: some View {
        ZStack {
            Circle()
                .stroke(color.opacity(0.22), lineWidth: lineWidth)
            Circle()
                .trim(from: 0, to: CGFloat(Swift.min(Swift.max(fraction ?? 0, 0), 1)))
                .stroke(color, style: StrokeStyle(lineWidth: lineWidth, lineCap: .round))
                .rotationEffect(.degrees(-90))
                .widgetAccentable()
            content
        }
        .padding(lineWidth / 2)
    }
}

extension Ring where Content == EmptyView {
    init(fraction: Double?, color: Color, lineWidth: CGFloat) {
        self.init(fraction: fraction, color: color, lineWidth: lineWidth) { EmptyView() }
    }
}

/// "66%" with a smaller per cent sign (and "≈" for an estimate); "∞" without a limit, "–" without a number.
struct PercentText: View {
    let left: Double?
    var approx = false
    var unlimited = false
    let size: CGFloat

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 0) {
            if unlimited {
                Text(verbatim: "∞")
            } else if let left {
                if approx { Text(verbatim: "≈").font(.system(size: size * 0.6, weight: .medium, design: .rounded)) }
                Text(verbatim: String(Int(left.rounded())))
                Text(verbatim: "%").font(.system(size: size * 0.55, weight: .semibold, design: .rounded))
            } else {
                Text(verbatim: "–")
            }
        }
        .font(.system(size: size, weight: .semibold, design: .rounded))
        .monospacedDigit()
        .lineLimit(1)
        .minimumScaleFactor(0.6)
    }
}

// MARK: - The jelly pet (the desktop's PetTheme body and face, 80 × 66)

struct PetBody: Shape {
    func path(in r: CGRect) -> Path {
        let sx = r.width / 80
        let sy = r.height / 66
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: r.minX + x * sx, y: r.minY + y * sy) }
        var path = Path()
        path.move(to: p(14, 66))
        path.addCurve(to: p(0, 48), control1: p(4, 66), control2: p(0, 58))
        path.addCurve(to: p(40, 0), control1: p(0, 20), control2: p(18, 0))
        path.addCurve(to: p(80, 48), control1: p(62, 0), control2: p(80, 20))
        path.addCurve(to: p(66, 66), control1: p(80, 58), control2: p(76, 66))
        path.closeSubpath()
        return path
    }
}

struct PetEyes: Shape {
    func path(in r: CGRect) -> Path {
        let s = r.width / 80
        var path = Path()
        path.addEllipse(in: CGRect(x: r.minX + 22.7 * s, y: r.minY + 27.7 * s, width: 8.6 * s, height: 10.6 * s))
        path.addEllipse(in: CGRect(x: r.minX + 48.7 * s, y: r.minY + 27.7 * s, width: 8.6 * s, height: 10.6 * s))
        return path
    }
}

struct PetShine: Shape {
    func path(in r: CGRect) -> Path {
        let s = r.width / 80
        var path = Path()
        path.addEllipse(in: CGRect(x: r.minX + 23.8 * s, y: r.minY + 28.9 * s, width: 3.2 * s, height: 3.4 * s))
        path.addEllipse(in: CGRect(x: r.minX + 49.8 * s, y: r.minY + 28.9 * s, width: 3.2 * s, height: 3.4 * s))
        return path
    }
}

struct PetMouth: Shape {
    func path(in r: CGRect) -> Path {
        let s = r.width / 80
        var path = Path()
        path.move(to: CGPoint(x: r.minX + 35.5 * s, y: r.minY + 43 * s))
        path.addQuadCurve(to: CGPoint(x: r.minX + 44.5 * s, y: r.minY + 43 * s),
                          control: CGPoint(x: r.minX + 40 * s, y: r.minY + 47.5 * s))
        return path
    }
}

/// The jelly pet: a body in [fill] with the face in [ink]; [outline] and the eyes' shine for the large icon.
struct PetView: View {
    var fill: Color
    var ink: Color = .petInk
    var detailed = false

    var body: some View {
        GeometryReader { g in
            let s = g.size.width / 80
            ZStack {
                PetBody().fill(fill)
                if detailed { PetBody().stroke(ink, style: StrokeStyle(lineWidth: 2.4 * s, lineJoin: .round)) }
                PetEyes().fill(ink)
                if detailed { PetShine().fill(Color.white) }
                PetMouth().stroke(ink, style: StrokeStyle(lineWidth: (detailed ? 1.8 : 3) * s, lineCap: .round))
            }
        }
        .aspectRatio(80.0 / 66.0, contentMode: .fit)
    }
}

/// The AI's colour as a rounded square with the white pet, like the icons in Settings.
struct Avatar: View {
    let ai: Provider
    var size: CGFloat = 32

    var body: some View {
        RoundedRectangle(cornerRadius: size * 0.26, style: .continuous)
            .fill(Color(argb: ai.color))
            .overlay { PetView(fill: .white).padding(size * 0.17) }
            .frame(width: size, height: size)
    }
}

/// The app's icon: the green pet on the dark rounded square.
struct AppIconView: View {
    var size: CGFloat

    var body: some View {
        RoundedRectangle(cornerRadius: size * 0.225, style: .continuous)
            .fill(Color.iconBackground)
            .overlay { PetView(fill: .petGreen, detailed: true).padding(size * 0.17) }
            .frame(width: size, height: size)
    }
}
