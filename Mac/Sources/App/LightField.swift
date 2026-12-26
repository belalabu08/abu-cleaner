import AppKit
import Metal
import QuartzCore
import SwiftUI

/// Was die Oberfläche dem Lichtraum mitteilt: wo die Nacht liegt, woher das Licht kommt und wie viel gerade passiert.
@MainActor
final class LightState {
    struct Core { var center: CGPoint; var radius: CGFloat; var disc: CGFloat; var energy: CGFloat; var words: Words }
    /// Wo Schrift neben der Lichtquelle steht. Dort bleibt das Licht ruhig.
    enum Words { case none, beside, below }
    /// Eine Schicht im Lichtspeicher. `share` ist ihr Anteil an der Höhe des Gefäßes.
    struct Layer: Equatable {
        enum Style: Float { case plain, sea, beam }
        var id: String, share: Double, color: SIMD3<Float>, style = Style.plain, isLit = true
    }
    /// Ein Gefäß voller Licht. Ein offenes hat oben Luft und eine Sonne auf der Oberfläche.
    struct Vessel: Equatable {
        enum Slot: Int { case whole, folder }
        var slot: Slot, frame: CGRect, layers: [Layer], isRough = false
        /// Wechselt der Inhalt ganz, wachsen die neuen Schichten aus diesem Bereich heraus.
        var key = "", origin: ClosedRange<Double>?
        var isOpen: Bool { slot == .whole }
    }
    fileprivate var vessels: [(id: UUID, vessel: Vessel, place: [String: String])] = []
    fileprivate var pools: [(id: UUID, frame: CGRect, since: Double, place: [String: String])] = []
    fileprivate var cores: [(id: UUID, core: Core, place: [String: String])] = []
    fileprivate(set) var pulse: (at: CGPoint, start: Double)?
    fileprivate(set) var flash: Double?
    /// Lage des Horizonts und Höhe des gewählten Bereichs, von dem das Licht ausgeht.
    var edge: CGFloat = 250 { didSet { changed() } }
    var sun: CGFloat = 120 { didSet { changed() } }
    fileprivate var changed: () -> Void = {}
    /// Welcher Zustand auf jeder Ebene gerade gilt.
    private var current: [String: String] = [:]
    func enter(_ level: String, _ name: String) { current[level] = name; changed() }
    private func applies(_ place: [String: String]) -> Bool { place.allSatisfy { current[$0] == nil || current[$0] == $1 } }
    fileprivate var pool: (id: UUID, frame: CGRect, since: Double, place: [String: String])? { pools.last { applies($0.place) } }
    fileprivate var core: Core? { cores.last { applies($0.place) }?.core }

    fileprivate func vessel(_ slot: Vessel.Slot) -> (id: UUID, vessel: Vessel)? { vessels.last { $0.vessel.slot == slot && applies($0.place) }.map { ($0.id, $0.vessel) } }

    /// Ohne Grafikchip gibt es keinen Lichtraum. Dann behalten die Flächen ihren eigenen Hintergrund.
    static func make() -> LightState? { LightRenderer.shared == nil ? nil : LightState() }

    func send(from point: CGPoint) { pulse = (point, CACurrentMediaTime()); changed() }
    func celebrate() { flash = CACurrentMediaTime(); changed() }

    func pool(_ id: UUID, _ frame: CGRect?, in place: [String: String] = [:]) {
        if let frame {
            if let index = pools.firstIndex(where: { $0.id == id }) { pools[index].frame = frame }
            else { pools.append((id, frame, CACurrentMediaTime(), place)) }
        } else { pools.removeAll { $0.id == id } }
        changed()
    }
    func vessel(_ id: UUID, _ vessel: Vessel?, in place: [String: String] = [:]) {
        if let vessel {
            if let index = vessels.firstIndex(where: { $0.id == id }) { if vessels[index].vessel == vessel { return }; vessels[index].vessel = vessel } else { vessels.append((id, vessel, place)) }
        } else { vessels.removeAll { $0.id == id } }
        changed()
    }
    func core(_ id: UUID, _ core: Core?, in place: [String: String] = [:]) {
        if let core {
            if let index = cores.firstIndex(where: { $0.id == id }) { cores[index].core = core } else { cores.append((id, core, place)) }
        } else { cores.removeAll { $0.id == id } }
        changed()
    }
}

private struct LightKey: EnvironmentKey { static let defaultValue: LightState? = nil }
extension EnvironmentValues { var light: LightState? { get { self[LightKey.self] } set { self[LightKey.self] = newValue } } }

private struct PlaceKey: EnvironmentKey { static let defaultValue: [String: String] = [:] }
extension EnvironmentValues { var place: [String: String] { get { self[PlaceKey.self] } set { self[PlaceKey.self] = newValue } } }
extension View {
    /// Sagt dem Licht darin, zu welchem Zustand es gehört. Gilt ein anderer, erlischt es sofort und nicht erst, wenn die alte Ansicht ausgeblendet ist.
    func place(_ level: String, _ name: String) -> some View { transformEnvironment(\.place) { $0[level] = name } }
}

/// Bezugssystem für alle Orte im Lichtraum.
extension CoordinateSpaceProtocol where Self == NamedCoordinateSpace { static var lightRoom: NamedCoordinateSpace { .named("lichtraum") } }

extension View {
    /// Bühne: ein Fenster in die Nacht, genau so groß wie diese Ansicht. Ihr Inhalt steht deshalb immer auf Dunkel.
    /// Nicht in Listen verwenden, die scrollen: Der klare Rand liefe dem Inhalt sonst hinterher.
    func nightStage() -> some View { modifier(NightStage()) }
}

private struct NightStage: ViewModifier {
    @Environment(\.light) private var light
    @Environment(\.place) private var place
    @State private var id = UUID()
    func body(content: Content) -> some View {
        if let light {
            content.clipShape(.rect(cornerRadius: 26)).environment(\.colorScheme, .dark)
                .onGeometryChange(for: CGRect.self) { $0.frame(in: .lightRoom) } action: { if $0.width > 1 { light.pool(id, $0, in: place) } }
                .onDisappear { light.pool(id, nil) }
        } else { content.nightCard() }
    }
}

/// Der Lichtraum als Ansicht. Liegt einmal hinter dem ganzen Fenster.
struct LightField: NSViewRepresentable {
    let state: LightState
    @Environment(\.colorScheme) private var scheme
    func makeNSView(context: Context) -> LightFieldView { LightFieldView(state: state, isDark: scheme == .dark) }
    func updateNSView(_ view: LightFieldView, context: Context) { view.isDark = scheme == .dark }
}

@MainActor
final class LightRenderer {
    static let shared = LightRenderer()
    let device: any MTLDevice
    private let queue: any MTLCommandQueue
    private let pipeline: any MTLRenderPipelineState

    private init?() {
        guard let device = MTLCreateSystemDefaultDevice(), let queue = device.makeCommandQueue(),
              let library = try? device.makeLibrary(source: lightShader, options: nil) else { return nil }
        let plan = MTLRenderPipelineDescriptor()
        plan.vertexFunction = library.makeFunction(name: "lightCorner")
        plan.fragmentFunction = library.makeFunction(name: "lightRoom")
        plan.colorAttachments[0].pixelFormat = .bgra8Unorm
        guard let pipeline = try? device.makeRenderPipelineState(descriptor: plan) else { return nil }
        self.device = device; self.queue = queue; self.pipeline = pipeline
    }

    func draw(_ values: [SIMD4<Float>], on texture: any MTLTexture, then finish: (any MTLCommandBuffer) -> Void) {
        let pass = MTLRenderPassDescriptor()
        pass.colorAttachments[0].texture = texture
        pass.colorAttachments[0].loadAction = .dontCare
        pass.colorAttachments[0].storeAction = .store
        guard let buffer = queue.makeCommandBuffer(), let encoder = buffer.makeRenderCommandEncoder(descriptor: pass) else { return }
        encoder.setRenderPipelineState(pipeline)
        encoder.setFragmentBytes(values, length: MemoryLayout<SIMD4<Float>>.stride * values.count, index: 0)
        encoder.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: 3)
        encoder.endEncoding()
        finish(buffer)
    }
}

/// Ein Wert, der seinem Ziel weich folgt und dabei Schwung behält.
private struct Spring {
    var value: CGFloat, target: CGFloat, speed: CGFloat = 0
    let response: CGFloat
    var damping: CGFloat = 0.86
    init(_ value: CGFloat, _ response: CGFloat, damping: CGFloat = 0.86) { self.value = value; target = value; self.response = response; self.damping = damping }
    var isSettled: Bool { abs(value - target) < 0.004 * max(1, abs(target)) && abs(speed) < 0.02 * max(1, abs(target)) }
    mutating func snap() { value = target; speed = 0 }
    mutating func step(_ time: CGFloat) {
        let omega = 2 * .pi / response, slices = max(1, Int((time / 0.008).rounded(.up))), dt = time / CGFloat(slices)
        for _ in 0..<slices { speed += (omega * omega * (target - value) - 2 * damping * omega * speed) * dt; value += speed * dt }
    }
}

/// Füllstand eines Gefäßes: Jede Schicht folgt ihrer Dicke mit Schwung, dabei schwappt das Licht.
private struct Tide {
    static let most = 14
    var frame = CGRect(x: 0, y: 0, width: 2, height: 2), on = Spring(0, 0.4, damping: 1), offset = Spring(0, 0.55, damping: 0.9), rough = Spring(0, 0.8, damping: 1)
    var layers: [(layer: LightState.Layer, share: Spring, lit: Spring)] = []
    private var owner: UUID?, key = ""

    mutating func aim(_ next: (id: UUID, vessel: LightState.Vessel)?) {
        guard let (id, vessel) = next else { on.target = 0; return }
        let isNew = id != owner || on.value < 0.02, isTurned = !isNew && vessel.key != key
        if isNew { layers = [] }
        let old = Dictionary(layers.map { ($0.layer.id, $0) }) { first, _ in first }, start = isTurned ? vessel.origin : nil
        layers = vessel.layers.prefix(Self.most).map { layer in
            var share = start.map { Spring(layer.share * ($0.upperBound - $0.lowerBound), 0.55, damping: 0.9) } ?? old[layer.id]?.share ?? Spring(0, vessel.isOpen ? 0.85 : 0.6, damping: vessel.isOpen ? 0.7 : 0.9)
            var lit = old[layer.id]?.lit ?? Spring(1, 0.22, damping: 1)
            share.target = layer.share; lit.target = layer.isLit ? 1 : 0
            return (layer, share, lit)
        }
        if let start { offset.value = start.lowerBound; offset.speed = 0 } else if isNew { offset.snap() }
        frame = vessel.frame; owner = id; key = vessel.key; on.target = 1; rough.target = vessel.isRough ? 1 : 0
    }
    mutating func snap() { on.snap(); offset.snap(); rough.snap(); for index in layers.indices { layers[index].share.snap(); layers[index].lit.snap() } }
    mutating func step(_ time: CGFloat) {
        on.step(time); offset.step(time); rough.step(time)
        for index in layers.indices { layers[index].share.step(time); layers[index].lit.step(time) }
    }
    var isSettled: Bool { on.isSettled && offset.isSettled && rough.isSettled && layers.allSatisfy { $0.share.isSettled && $0.lit.isSettled } }

    /// Oberkante, Unterkante, Helligkeit, Art und Farbe je Schicht. Offene Gefäße füllen sich vom Boden aus.
    func spans(isOpen: Bool) -> [SIMD4<Float>] {
        let shares = layers.map { max(0, $0.share.value) }
        var edge = isOpen ? 1 - min(1, shares.reduce(0, +)) : offset.value, spans: [SIMD4<Float>] = []
        for (index, item) in layers.enumerated() {
            let next = edge + shares[index]
            spans += [SIMD4(Float(edge), Float(next), Float(min(1, max(0, item.lit.value))), item.layer.style.rawValue), SIMD4(item.layer.color, 1)]
            edge = next
        }
        return spans + Array(repeating: .zero, count: 2 * (Self.most - layers.count))
    }
    /// Schwappt, solange sich der Pegel bewegt.
    var unrest: CGFloat { min(1, max(0, rough.value) + min(0.6, abs(layers.reduce(0) { $0 + $1.share.speed }) * 0.35)) }
}

final class LightFieldView: NSView {
    /// Nur für Prüfläufe: läuft auch in Fenstern im Hintergrund weiter.
    static var ignoresActivity = false
    /// Nur für Prüfläufe: zeichnet ein festes Bild, das sich ablichten lässt.
    static var isStill = false

    private let state: LightState
    private var link: CADisplayLink?
    private var last = 0.0
    private var time = Double.random(in: 0...400)
    private var dark: Spring, edge: Spring, sun: Spring
    private var stageX = Spring(0, 0.5), stageY = Spring(0, 0.5), stageWidth = Spring(1, 0.5), stageHeight = Spring(1, 0.5), stageOn = Spring(0, 0.3, damping: 1), energy = Spring(0, 0.9, damping: 1)
    private var coreX = Spring(0, 0.6), coreY = Spring(0, 0.6), coreRadius = Spring(1, 0.6), coreOn = Spring(0, 0.5, damping: 1), disc = Spring(0, 0.55, damping: 0.72)
    private var beside = Spring(0, 0.6, damping: 1), below = Spring(0, 0.6, damping: 1)
    private var pointerX = Spring(0, 0.5), pointerY = Spring(0, 0.5), pointerOn = Spring(0, 0.6, damping: 1)
    private var whole = Tide(), folder = Tide()
    private var stageOwner: UUID?
    private var isFirst = true
    private var watchers: [any NSObjectProtocol] = []

    var isDark: Bool { didSet { if isDark != oldValue { wake() } } }

    init(state: LightState, isDark: Bool) {
        self.state = state; self.isDark = isDark
        dark = Spring(isDark ? 1 : 0, 0.8, damping: 1); edge = Spring(state.edge, 0.7); sun = Spring(state.sun, 0.5, damping: 0.78)
        super.init(frame: .zero)
        wantsLayer = true
        layerContentsRedrawPolicy = Self.isStill ? .onSetNeedsDisplay : .duringViewResize
        state.changed = { [weak self] in self?.wake() }
        setAccessibilityElement(false)
    }
    required init?(coder: NSCoder) { nil }

    override var isFlipped: Bool { true }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }
    override func makeBackingLayer() -> CALayer {
        guard !Self.isStill, let device = LightRenderer.shared?.device else { return CALayer() }
        let layer = CAMetalLayer()
        layer.device = device; layer.pixelFormat = .bgra8Unorm; layer.isOpaque = true
        layer.colorspace = CGColorSpace(name: CGColorSpace.sRGB)
        layer.maximumDrawableCount = 3; layer.allowsNextDrawableTimeout = true
        layer.contentsGravity = .resize
        return layer
    }
    /// Weiches Licht braucht keine volle Auflösung, die feinen Bahnen etwas mehr als einfache.
    private var pixelScale: CGFloat { min(1.5, window?.backingScaleFactor ?? 1.5) }

    // MARK: Leben

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        for watcher in watchers { NotificationCenter.default.removeObserver(watcher) }
        watchers = []; link?.invalidate(); link = nil
        guard let window else { return }
        for name in [NSApplication.didBecomeActiveNotification, NSApplication.didResignActiveNotification] { watch(name, nil) }
        watch(NSWindow.didChangeOcclusionStateNotification, window)
        watch(NSWindow.didChangeBackingPropertiesNotification, window)
        guard !Self.isStill else { return }
        let link = displayLink(target: self, selector: #selector(tick))
        link.add(to: .main, forMode: .common)
        self.link = link
        wake()
    }
    private func watch(_ name: Notification.Name, _ object: Any?) {
        watchers.append(NotificationCenter.default.addObserver(forName: name, object: object, queue: .main) { [weak self] _ in MainActor.assumeIsolated { self?.wake() } })
    }

    override func setFrameSize(_ size: NSSize) {
        super.setFrameSize(size)
        if Self.isStill { needsDisplay = true } else if window != nil, size.width > 1 { advance(0); render(waits: inLiveResize) }
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .mouseEnteredAndExited, .activeInKeyWindow, .inVisibleRect], owner: self))
    }
    override func mouseMoved(with event: NSEvent) {
        let point = convert(event.locationInWindow, from: nil)
        pointerX.target = point.x; pointerY.target = point.y
        if pointerOn.target == 0 { pointerX.snap(); pointerY.snap() }
        pointerOn.target = 1
    }
    override func mouseExited(with event: NSEvent) { pointerOn.target = 0 }

    private var isAlive: Bool { !Motion.isReduced && (NSApp.isActive || Self.ignoresActivity) }
    private var isVisible: Bool { Self.ignoresActivity || window?.occlusionState.contains(.visible) == true }

    private func wake() {
        if Self.isStill { needsDisplay = true; return }
        if isFirst || Motion.isReduced { aim(); settle() }
        if let link, link.isPaused { last = 0; link.isPaused = false }
    }

    @objc private func tick(_ link: CADisplayLink) {
        guard isVisible else { link.isPaused = true; return }
        let now = CACurrentMediaTime(), passed = last == 0 ? 0 : min(0.1, now - last)
        last = now
        advance(passed)
        render(waits: false)
        isFirst = false
        let isMoving = !isSettled || (state.pulse.map { now - $0.start < 2 } ?? false) || (state.flash.map { now - $0 < 2.5 } ?? false)
        // Ruhiges Wogen braucht nur 30 Bilder je Sekunde, Übergänge bekommen alle.
        let rate: Float = isMoving && !Motion.isReduced ? 60 : 30
        if link.preferredFrameRateRange.preferred != rate { link.preferredFrameRateRange = CAFrameRateRange(minimum: 24, maximum: rate == 60 ? 120 : 30, preferred: rate) }
        if !isAlive, !isMoving || Motion.isReduced { link.isPaused = true }
    }

    // MARK: Werte

    private func aim() {
        dark.target = isDark ? 1 : 0; edge.target = state.edge; sun.target = state.sun
        let pool = state.pool
        stageOn.target = pool == nil ? 0 : 1
        if let pool {
            stageX.target = pool.frame.midX; stageY.target = pool.frame.midY; stageWidth.target = pool.frame.width / 2; stageHeight.target = pool.frame.height / 2
            // Bei Größenänderungen muss die Bühne am Inhalt kleben, nur beim Wechsel fließt sie von einem Ort zum nächsten.
            if stageOn.value < 0.05 || pool.id == stageOwner && CACurrentMediaTime() - pool.since > 1 { snapStage() }
        }
        stageOwner = pool?.id
        let core = state.core
        if let core {
            coreX.target = core.center.x; coreY.target = core.center.y; coreRadius.target = core.radius
            if coreOn.value < 0.05 { coreX.snap(); coreY.snap(); coreRadius.snap() }
        }
        coreOn.target = core == nil ? 0 : 1; disc.target = core?.disc ?? 0; energy.target = core?.energy ?? 0
        whole.aim(state.vessel(.whole)); folder.aim(state.vessel(.folder))
        if let core { beside.target = core.words == .beside ? 1 : 0; below.target = core.words == .below ? 1 : 0 }
    }
    private func settle() {
        dark.snap(); edge.snap(); sun.snap(); snapStage(); stageOn.snap(); energy.snap(); coreX.snap(); coreY.snap(); coreRadius.snap(); coreOn.snap(); disc.snap(); beside.snap(); below.snap(); whole.snap(); folder.snap()
    }
    private func snapStage() { stageX.snap(); stageY.snap(); stageWidth.snap(); stageHeight.snap() }
    /// Nur für Prüfläufe: wie weit die Bühne gerade sichtbar ist.
    var stageShown: CGFloat { stageOn.value }
    private var isSettled: Bool {
        [dark, edge, sun, stageX, stageY, stageWidth, stageHeight, stageOn, energy, coreX, coreY, coreRadius, coreOn, disc, pointerX, pointerY, pointerOn].allSatisfy(\.isSettled) && whole.isSettled && folder.isSettled
    }
    private func advance(_ passed: Double) {
        aim()
        if !Motion.isReduced { time += passed * Double(1 + 1.6 * energy.value) }
        let dt = CGFloat(passed)
        guard dt > 0 else { return }
        dark.step(dt); edge.step(dt); sun.step(dt); stageX.step(dt); stageY.step(dt); stageWidth.step(dt); stageHeight.step(dt); stageOn.step(dt); energy.step(dt); coreX.step(dt); coreY.step(dt); coreRadius.step(dt); coreOn.step(dt); disc.step(dt); beside.step(dt); below.step(dt); whole.step(dt); folder.step(dt)
        pointerX.step(dt); pointerY.step(dt); pointerOn.step(dt)
    }

    private func values(_ scale: CGFloat) -> [SIMD4<Float>] {
        func four(_ a: CGFloat, _ b: CGFloat, _ c: CGFloat, _ d: CGFloat) -> SIMD4<Float> { SIMD4(Float(a), Float(b), Float(c), Float(d)) }
        let now = CACurrentMediaTime(), pulse = Motion.isReduced ? nil : state.pulse.flatMap { now - $0.start < 2.5 ? $0 : nil }
        let flash = Motion.isReduced ? nil : state.flash.flatMap { now - $0 < 2.5 ? now - $0 : nil }
        func box(_ tide: Tide) -> SIMD4<Float> { four(tide.frame.midX, tide.frame.midY, tide.frame.width / 2, tide.frame.height / 2) }
        func form(_ tide: Tide, _ isOpen: Bool) -> SIMD4<Float> { four(min(1, max(0, tide.on.value)), isOpen ? 1 : 0, CGFloat(tide.layers.count), tide.unrest) }
        let sea = whole.spans(isOpen: true), slice = whole.layers.firstIndex { $0.layer.style == .beam }.map { sea[2 * $0] }
        let top = Float(whole.frame.minY), height = Float(whole.frame.height), beam = slice.map { SIMD4(top + $0.x * height, top + $0.y * height, Float(min(whole.on.value, folder.on.value)), 0) } ?? .zero
        return [four(bounds.width, bounds.height, time.truncatingRemainder(dividingBy: 36000), min(1, max(0, dark.value))),
                four(edge.value, min(1, max(0, stageOn.value)), sun.value, max(0, energy.value)),
                four(pointerX.value, pointerY.value, max(0, pointerOn.value), scale),
                four(pulse?.at.x ?? 0, pulse?.at.y ?? 0, pulse.map { now - $0.start } ?? 9, pulse == nil ? 0 : 1),
                four(coreX.value, coreY.value, coreRadius.value, min(1, max(0, coreOn.value))),
                four(max(0, disc.value), flash == nil ? 0 : 1, flash ?? 9, 0),
                four(beside.value, below.value, 0, 0),
                four(stageX.value, stageY.value, max(27, stageWidth.value), max(27, stageHeight.value)),
                box(whole), box(folder), form(whole, true), form(folder, false), beam] + sea + folder.spans(isOpen: false)
    }

    // MARK: Zeichnen

    private func render(waits: Bool) {
        guard let layer = layer as? CAMetalLayer, let renderer = LightRenderer.shared, bounds.width > 1, bounds.height > 1 else { return }
        let scale = pixelScale, size = CGSize(width: (bounds.width * scale).rounded(), height: (bounds.height * scale).rounded())
        if layer.drawableSize != size { layer.drawableSize = size; layer.contentsScale = scale }
        layer.presentsWithTransaction = waits
        guard let drawable = layer.nextDrawable() else { return }
        renderer.draw(values(scale), on: drawable.texture) { buffer in
            if waits { buffer.commit(); buffer.waitUntilScheduled(); drawable.present() } else { buffer.present(drawable); buffer.commit() }
        }
    }

    /// Festes Bild für Prüfläufe.
    override func draw(_ dirty: NSRect) {
        guard Self.isStill, let renderer = LightRenderer.shared, bounds.width > 1, let context = NSGraphicsContext.current?.cgContext else { return }
        aim(); settle(); time = 40
        let width = Int(bounds.width * 1.5), height = Int(bounds.height * 1.5)
        let plan = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm, width: width, height: height, mipmapped: false)
        plan.usage = [.renderTarget, .shaderRead]; plan.storageMode = .shared
        guard let texture = renderer.device.makeTexture(descriptor: plan) else { return }
        renderer.draw(values(1.5), on: texture) { $0.commit(); $0.waitUntilCompleted() }
        var bytes = [UInt8](repeating: 0, count: width * height * 4)
        texture.getBytes(&bytes, bytesPerRow: width * 4, from: MTLRegionMake2D(0, 0, width, height), mipmapLevel: 0)
        let layout = CGBitmapInfo(rawValue: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)
        guard let source = CGDataProvider(data: Data(bytes) as CFData),
              let image = CGImage(width: width, height: height, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                                  bitmapInfo: layout, provider: source, decode: nil, shouldInterpolate: true, intent: .defaultIntent) else { return }
        context.saveGState(); context.translateBy(x: 0, y: bounds.height); context.scaleBy(x: 1, y: -1)
        context.draw(image, in: bounds); context.restoreGState()
    }
}
