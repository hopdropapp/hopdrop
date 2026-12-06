import AVFoundation
import Foundation

/// What a sound is for.
enum Cue: CaseIterable {
    /// A key click: tabs, opening a card, primary buttons.
    case tap
    /// The pocket goes to someone: a hop up.
    case send
    /// You accepted something coming in.
    case accept
    /// Something you sent arrived: a rising chord that lands.
    case land
    /// Something arrived here: the chord coming down into place.
    case received
    /// Someone wants to send you something: a two-tone doorbell.
    case knock
    /// A device joined your orbit.
    case paired
    /// Declined, failed or cancelled: soft and low, never alarming.
    case fail
    /// Files or text went into the pocket: a plop.
    case pocket
    /// The window turns over to settings: a swish.
    case flip
    /// Copied to the clipboard: a tiny tick.
    case copy
    /// A new style or light/dark: an airy sweep.
    case wipe

    /// Transfers starting and ending, knocks, pairing, failures.
    var isKey: Bool {
        switch self {
        case .send, .accept, .land, .received, .knock, .paired, .fail: true
        default: false
        }
    }
}

enum SoundLevel {
    case off
    /// Transfers starting and ending, knocks, pairing, failures.
    case keyMoments
    /// Key moments plus clicks, the pocket, the flip and copying.
    case everything
}

/// Hopdrop's sounds, synthesized on the fly, the same as on Windows. Every
/// style has its own timbre, as it has its own glyph: Hop plucks, Courier
/// knocks on wood, Chamber beeps, Glide chimes, Draft ticks like a pencil,
/// Riso pops. The motifs stay the same, so a landing always sounds like a
/// landing.
enum Sound {
    static var level: SoundLevel = .keyMoments
    /// 0…1.
    static var volume: Float = 0.6
    static var style: ThemeStyle = .hop

    private static let rate = 44_100
    private static var cache: [String: Data] = [:]
    private static var last: [Cue: Date] = [:]
    /// Players stay alive until they finish, so sounds overlap.
    private static var playing: [AVAudioPlayer] = []

    static func play(_ cue: Cue, preview: Bool = false) {
        if !preview && (level == .off || (level == .keyMoments && !cue.isKey)) { return }
        // The same cue twice within 60 ms is one sound (two landings in one sync).
        let now = Date.now
        if let t = last[cue], now.timeIntervalSince(t) < 0.06 { return }
        last[cue] = now
        let key = "\(style.rawValue)/\(cue)"
        let wav = cache[key] ?? {
            let data = Self.wav(render(style, cue))
            cache[key] = data
            return data
        }()
        guard let player = try? AVAudioPlayer(data: wav) else { return }
        player.volume = volume
        playing.removeAll { !$0.isPlaying }
        playing.append(player)
        player.play()
    }

    // MARK: The design

    /// How a style sounds.
    private struct Voice {
        var wave: (Double) -> Double
        var decay, attack, octave, glide, glideTime, noise, detune: Double
    }

    private static func sine(_ p: Double) -> Double { sin(2 * .pi * p) }
    private static func triangle(_ p: Double) -> Double { 1 - 4 * abs(p - (p + 0.5).rounded(.down)) }
    private static func softSquare(_ p: Double) -> Double { (sine(p) + sine(3 * p) / 3 + sine(5 * p) / 5) * 0.8 }
    private static func marimba(_ p: Double) -> Double { sine(p) * 0.8 + sine(4 * p) * 0.2 }

    private static func voice(_ s: ThemeStyle) -> Voice {
        switch s {
        // Stickers and a bouncing ball: a plucked note that bounces into pitch.
        case .hop: Voice(wave: triangle, decay: 0.11, attack: 0.003, octave: 0, glide: 1.35, glideTime: 0.025, noise: 0.05, detune: 0)
        // Stamps and envelopes: soft wood with a paper tap on each note.
        case .courier: Voice(wave: marimba, decay: 0.09, attack: 0.002, octave: -1, glide: 1, glideTime: 0, noise: 0.35, detune: 0)
        // The test lab: clean electronic beeps.
        case .chamber: Voice(wave: softSquare, decay: 0.16, attack: 0.004, octave: 0, glide: 1, glideTime: 0, noise: 0, detune: 0)
        // Sky and glass: soft chimes with a long tail and a little shimmer.
        case .glide: Voice(wave: sine, decay: 0.42, attack: 0.012, octave: 0, glide: 1, glideTime: 0, noise: 0, detune: 0.004)
        // Blueprint and red pencil: short, high and a bit scratchy.
        case .draft: Voice(wave: triangle, decay: 0.05, attack: 0.001, octave: 1, glide: 1, glideTime: 0, noise: 0.45, detune: 0)
        // Riso blobs: bubbly pops that drop into pitch.
        case .riso: Voice(wave: sine, decay: 0.1, attack: 0.002, octave: 0, glide: 1.9, glideTime: 0.04, noise: 0.03, detune: 0)
        }
    }

    /// One note of a motif: semitones above the style's root, when, how loud, how long it rings.
    private struct Note {
        var semi: Double
        var at: Double
        var amp = 0.55
        var ring = 1.0
    }

    private static func motif(_ cue: Cue) -> [Note] {
        switch cue {
        case .tap: [Note(semi: 7, at: 0, amp: 0.22, ring: 0.35)]
        case .send: [Note(semi: 0, at: 0, amp: 0.45, ring: 0.7), Note(semi: 7, at: 0.07, amp: 0.5, ring: 1)]
        case .accept: [Note(semi: -5, at: 0, amp: 0.45, ring: 0.7), Note(semi: 0, at: 0.08, amp: 0.5, ring: 1)]
        case .land: [Note(semi: 0, at: 0, amp: 0.4), Note(semi: 4, at: 0.08, amp: 0.42), Note(semi: 7, at: 0.16, amp: 0.45),
                     Note(semi: 12, at: 0.24, amp: 0.5, ring: 2.6)]
        case .received: [Note(semi: 12, at: 0, amp: 0.4), Note(semi: 7, at: 0.08, amp: 0.42), Note(semi: 4, at: 0.16, amp: 0.45),
                         Note(semi: 0, at: 0.24, amp: 0.5, ring: 2.6), Note(semi: 12, at: 0.24, amp: 0.2, ring: 2.6)]
        case .knock: [Note(semi: 7, at: 0, amp: 0.55, ring: 2.2), Note(semi: 3, at: 0.24, amp: 0.55, ring: 3)]
        case .paired: [Note(semi: 0, at: 0, amp: 0.4, ring: 1.5), Note(semi: 7, at: 0.09, amp: 0.42, ring: 1.5),
                       Note(semi: 12, at: 0.18, amp: 0.45, ring: 2.2), Note(semi: 19, at: 0.27, amp: 0.3, ring: 2.4)]
        case .fail: [Note(semi: -12, at: 0, amp: 0.42, ring: 1.2), Note(semi: -15, at: 0.13, amp: 0.4, ring: 1.8)]
        case .pocket: [Note(semi: -12, at: 0, amp: 0.45, ring: 0.8)]
        case .copy: [Note(semi: 12, at: 0, amp: 0.2, ring: 0.3)]
        case .flip, .wipe: []
        }
    }

    /// Repeatable noise, so a style's sound is the same every time.
    private struct Noise {
        var state: UInt64
        mutating func next() -> Double {
            state = state &* 6364136223846793005 &+ 1442695040888963407
            return Double(state >> 11) / Double(1 << 53) * 2 - 1
        }
    }

    private static func render(_ style: ThemeStyle, _ cue: Cue) -> [Int16] {
        let v = voice(style)
        let root = 1046.5 * pow(2, v.octave) / 2 // C5, shifted by the style's octave
        var buf: [Double]
        switch cue {
        case .flip: buf = swish(seconds: 0.2, from: 1200, to: 3800, amp: 0.35)
        case .wipe: buf = sweep(root: root, seconds: 0.5, v)
        default:
            let notes = motif(cue)
            // Pocket and Riso pops drop more steeply: the plop.
            let glide = cue == .pocket ? max(v.glide, 2.2) : v.glide
            let glideTime = cue == .pocket ? max(v.glideTime, 0.05) : v.glideTime
            let length = (notes.map { $0.at + v.decay * $0.ring * 6 }.max() ?? 0) + 0.02
            buf = Array(repeating: 0, count: Int(length * Double(rate)))
            for n in notes {
                let f = root * pow(2, n.semi / 12)
                let start = Int(n.at * Double(rate))
                let tau = v.decay * n.ring
                var phase = 0.0, phase2 = 0.0
                var noise = Noise(state: UInt64(1234 + Int(n.semi * 31) + 10_000))
                var i = 0
                while start + i < buf.count {
                    let t = Double(i) / Double(rate)
                    let env = (t < v.attack ? t / v.attack : 1) * exp(-(t - v.attack) / tau)
                    if env < 0.0005 && t > v.attack { break }
                    let g = glideTime > 0 && t < glideTime ? 1 + (glide - 1) * (1 - t / glideTime) * (1 - t / glideTime) : 1
                    phase += f * g / Double(rate)
                    var s = v.wave(phase)
                    if v.detune > 0 {
                        phase2 += f * g * (1 + v.detune) / Double(rate)
                        s = (s + v.wave(phase2)) * 0.5
                    }
                    // A short burst of noise on the attack: paper, pencil, a pluck.
                    if v.noise > 0 && t < 0.006 { s += noise.next() * v.noise * (1 - t / 0.006) }
                    buf[start + i] += s * env * n.amp
                    i += 1
                }
            }
        }
        // Soft clip, fade the very end, and scale to 16 bits.
        return buf.indices.map { i in
            let x = tanh(buf[i] * 1.1)
            let tail = buf.count - i < 200 ? Double(buf.count - i) / 200 : 1
            return Int16(x * tail * 30_000)
        }
    }

    /// Filtered noise that rises and falls: the window turning over.
    private static func swish(seconds: Double, from: Double, to: Double, amp: Double) -> [Double] {
        let n = Int(seconds * Double(rate))
        var noise = Noise(state: 7)
        var lp = 0.0, bp = 0.0
        return (0..<n).map { i in
            let t = Double(i) / Double(n)
            let fc = from + (to - from) * t
            let k = 2 * sin(.pi * fc / Double(rate))
            // State-variable band-pass.
            lp += k * bp
            let hp = noise.next() - lp - 0.6 * bp
            bp += k * hp
            let env = sin(.pi * t)
            return bp * env * env * amp * 1.6
        }
    }

    /// An airy upward glide over an octave: a new look washing in.
    private static func sweep(root: Double, seconds: Double, _ v: Voice) -> [Double] {
        let n = Int(seconds * Double(rate))
        var phase = 0.0, phase5 = 0.0
        return (0..<n).map { i in
            let t = Double(i) / Double(n)
            let f = root * pow(2, t)
            phase += f / Double(rate)
            phase5 += f * 1.5 / Double(rate)
            let env = sin(.pi * pow(t, 0.7)) * 0.3
            return (v.wave(phase) * 0.7 + sine(phase5) * 0.3) * env
        }
    }

    /// 16-bit mono PCM in a WAV file, for AVAudioPlayer.
    private static func wav(_ pcm: [Int16]) -> Data {
        var d = Data()
        func put<T: FixedWidthInteger>(_ x: T) { withUnsafeBytes(of: x.littleEndian) { d.append(contentsOf: $0) } }
        let bytes = UInt32(pcm.count * 2)
        d.append(contentsOf: Array("RIFF".utf8)); put(36 + bytes)
        d.append(contentsOf: Array("WAVEfmt ".utf8)); put(UInt32(16)); put(UInt16(1)); put(UInt16(1))
        put(UInt32(rate)); put(UInt32(rate * 2)); put(UInt16(2)); put(UInt16(16))
        d.append(contentsOf: Array("data".utf8)); put(bytes)
        pcm.forEach { put($0) }
        return d
    }
}
