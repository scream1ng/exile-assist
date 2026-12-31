import AppKit
import Carbon.HIToolbox
import ScreenCaptureKit
import UniformTypeIdentifiers

// Keep these numbers in step with Program.cs. Every event arrives on the main thread.
enum Event: Int32 { case ready = 1, tick, key, keyUp, pointer, wake, league, refresh, scanKey, hover, click }
public typealias EventFn = @convention(c) (Int32, Int32, Int32) -> Void

let gameID = "com.GGG.PathOfExile2"
let bgra = CGBitmapInfo.byteOrder32Little.rawValue
let srgb = CGColorSpace(name: CGColorSpace.sRGB)!
// Windows key codes used by the shared code, and the Mac key pressed together with Command.
let keyMap: [Int32: (code: Int, modifiers: Int)] = [
    0x71: (kVK_ANSI_3, cmdKey), 0x72: (kVK_ANSI_8, cmdKey), 0x73: (kVK_ANSI_4, cmdKey), 0x74: (kVK_ANSI_5, cmdKey), 0x75: (kVK_ANSI_6, cmdKey), 0x76: (kVK_ANSI_7, cmdKey),
    0x78: (kVK_ANSI_9, cmdKey), 0x79: (kVK_ANSI_0, cmdKey), 0x7A: (kVK_ANSI_Minus, cmdKey), 0x1B: (kVK_Escape, 0)]

struct Game { var window: CGWindowID, frame: CGRect, scale: CGFloat }   // frame in Cocoa points

// The settings window. It takes clicks without taking focus from the game.
final class MenuView: NSView {
    override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
    override func updateTrackingAreas() {
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseMoved, .mouseEnteredAndExited, .activeAlways], owner: self))
    }
    func point(_ e: NSEvent) -> (Int32, Int32) {
        let p = convert(e.locationInWindow, from: nil), s = host.game?.scale ?? 2
        return (Int32(p.x * s), Int32((bounds.height - p.y) * s))
    }
    override func mouseMoved(with e: NSEvent) { let p = point(e); host.emit(.hover, p.0, p.1) }
    override func mouseExited(with e: NSEvent) { host.emit(.hover, -1, -1) }
    override func mouseUp(with e: NSEvent) {
        // Releasing outside the window cancels the click, as in other Mac apps.
        guard bounds.contains(convert(e.locationInWindow, from: nil)) else { return }
        let p = point(e)
        // Shift travels in the sign bit so an event stays two numbers.
        host.emit(.click, e.modifierFlags.contains(.shift) ? ~p.0 : p.0, p.1)
    }
}

final class Host: NSObject, NSApplicationDelegate {
    let send: EventFn
    var item: NSStatusItem!, layers: [Int32: NSPanel] = [:], keys: [Int32: EventHotKeyRef] = [:]
    var game: Game?, watching = false, timer: Timer?

    init(_ send: @escaping EventFn) { self.send = send }
    func emit(_ e: Event, _ a: Int32 = 0, _ b: Int32 = 0) { send(e.rawValue, a, b) }
    var front: NSRunningApplication? {
        guard let a = NSWorkspace.shared.frontmostApplication, a.bundleIdentifier == gameID else { return nil }
        return a
    }
    func applicationDidFinishLaunching(_ n: Notification) {
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let icon = NSImage(named: "App") { icon.size = NSSize(width: 18, height: 18); item.button?.image = icon }
        var types = [EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed)),
                     EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyReleased))]
        InstallEventHandler(GetApplicationEventTarget(), { _, e, _ in
            var id = EventHotKeyID()
            GetEventParameter(e, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                              MemoryLayout<EventHotKeyID>.size, nil, &id)
            host.emit(GetEventKind(e) == UInt32(kEventHotKeyPressed) ? .key : .keyUp, Int32(id.id))
            return noErr
        }, 2, &types, nil, nil)
        // Clicks on our own settings window never reach a global monitor.
        NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown, .scrollWheel]) { [weak self] _ in
            if let self, self.watching { self.emit(.pointer) }
        }
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(tick),
            name: NSWorkspace.didActivateApplicationNotification, object: nil)
        if !CGPreflightScreenCaptureAccess() { CGRequestScreenCaptureAccess() }
        emit(.ready)
        timer = Timer(timeInterval: 0.1, target: self, selector: #selector(tick), userInfo: nil, repeats: true)
        RunLoop.main.add(timer!, forMode: .common)
    }
    @objc func tick() { emit(.tick) }

    func locate() -> Game? {
        guard let pid = front?.processIdentifier,
              let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[CFString: Any]] else { return nil }
        var best: (id: CGWindowID, r: CGRect)?
        for w in list where w[kCGWindowOwnerPID] as? pid_t == pid && w[kCGWindowLayer] as? Int == 0 {
            guard let b = w[kCGWindowBounds], let r = CGRect(dictionaryRepresentation: b as! CFDictionary),
                  let id = w[kCGWindowNumber] as? CGWindowID else { continue }
            if r.width * r.height > (best?.r.width ?? 0) * (best?.r.height ?? 0) { best = (id, r) }
        }
        guard let best else { return nil }
        // Window positions count down from the top of the primary screen. Cocoa counts up from its bottom.
        let r = CGRect(x: best.r.minX, y: NSScreen.screens[0].frame.height - best.r.maxY, width: best.r.width, height: best.r.height)
        let screen = NSScreen.screens.first { $0.frame.contains(CGPoint(x: r.midX, y: r.midY)) } ?? NSScreen.screens[0]
        return Game(window: best.id, frame: r, scale: screen.backingScaleFactor)
    }
    func bind(_ vk: Int32, _ on: Bool) -> Bool {
        if !on { if let k = keys.removeValue(forKey: vk) { UnregisterEventHotKey(k) }; return true }
        guard let k = keyMap[vk] else { return false }
        var ref: EventHotKeyRef?
        guard RegisterEventHotKey(UInt32(k.code), UInt32(k.modifiers), EventHotKeyID(signature: 0x45584153, id: UInt32(vk)),
                                  GetApplicationEventTarget(), 0, &ref) == noErr else { return false }
        keys[vk] = ref
        return true
    }
    func panel(_ id: Int32) -> NSPanel {
        if let p = layers[id] { return p }
        let p = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        let menu = id == 3
        if menu { p.contentView = MenuView() }
        p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = false; p.animationBehavior = .none
        p.ignoresMouseEvents = !menu; p.acceptsMouseMovedEvents = menu; p.hidesOnDeactivate = false
        p.level = menu ? NSWindow.Level(rawValue: NSWindow.Level.screenSaver.rawValue + 1) : .screenSaver
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        p.contentView!.wantsLayer = true
        p.contentView!.layer!.contentsGravity = .resize
        layers[id] = p
        return p
    }
    // Position and size are game pixels from the top left. Without a picture the layer only moves.
    func paint(_ id: Int32, _ data: UnsafeRawPointer?, _ x: Int, _ y: Int, _ w: Int, _ h: Int) {
        guard let g = game else { return }
        let p = panel(id), s = g.scale
        let r = CGRect(x: g.frame.minX + CGFloat(x) / s, y: g.frame.maxY - CGFloat(y + h) / s, width: CGFloat(w) / s, height: CGFloat(h) / s)
        guard let data else { p.setFrameOrigin(r.origin); return }
        if p.frame != r { p.setFrame(r, display: false) }
        CATransaction.begin(); CATransaction.setDisableActions(true)
        p.contentView!.layer!.contents = image(data, w, h)
        CATransaction.commit()
        if !p.isVisible { p.orderFrontRegardless() }
    }
    func hide(_ id: Int32) {
        guard let p = layers[id], p.isVisible else { return }
        p.orderOut(nil); p.contentView!.layer!.contents = nil
    }
    func image(_ p: UnsafeRawPointer, _ w: Int, _ h: Int) -> CGImage? {
        guard let data = CGDataProvider(data: Data(bytes: p, count: w * h * 4) as CFData) else { return nil }
        return CGImage(width: w, height: h, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: w * 4, space: srgb,
                       bitmapInfo: CGBitmapInfo(rawValue: bgra | CGImageAlphaInfo.premultipliedFirst.rawValue),
                       provider: data, decode: nil, shouldInterpolate: true, intent: .defaultIntent)
    }
    func menu(_ title: String, _ state: String, _ leagues: [String], _ current: String, _ key: Int32) {
        let m = NSMenu()
        @discardableResult func add(_ to: NSMenu, _ title: String, _ action: Selector?, _ on: Bool = false, _ tag: Int = 0) -> NSMenuItem {
            let i = NSMenuItem(title: title, action: action, keyEquivalent: "")
            i.target = self; i.state = on ? .on : .off; i.tag = tag; to.addItem(i); return i
        }
        add(m, title, nil); add(m, state, nil)
        if !CGPreflightScreenCaptureAccess() { add(m, "Allow Screen Recording…", #selector(permission)) }
        m.addItem(.separator())
        let sub = NSMenu(), scan = NSMenu()
        for (n, name) in leagues.enumerated() { add(sub, name, #selector(pickLeague), name == current, n) }
        add(scan, "⌘9   (default)", #selector(pickKey), key == 0x78, 0x78); add(scan, "⌘7", #selector(pickKey), key == 0x76, 0x76)
        add(m, "League   ·   " + current, nil).submenu = sub
        add(m, "Scan key   ·   " + (key == 0x78 ? "⌘9" : "⌘7"), nil).submenu = scan
        m.addItem(.separator())
        add(m, "Refresh poe.ninja prices", #selector(refresh))
        m.addItem(.separator())
        add(m, "Exit Exile Assist", #selector(quit))
        item.menu = m
    }
    @objc func pickLeague(_ i: NSMenuItem) { emit(.league, Int32(i.tag)) }
    @objc func pickKey(_ i: NSMenuItem) { emit(.scanKey, Int32(i.tag)) }
    @objc func refresh() { emit(.refresh) }
    @objc func quit() { NSApp.terminate(nil) }
    @objc func permission() {
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")!)
    }
    // Dialogs need the keyboard, so the game loses focus until they close.
    func dialog<T>(_ w: NSWindow, _ run: () -> T) -> T {
        let back = front
        w.level = NSWindow.Level(rawValue: NSWindow.Level.screenSaver.rawValue + 2)
        w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        NSApp.activate(ignoringOtherApps: true)
        defer { back?.activate() }
        return run()
    }
    func chooseLog() -> String? {
        let p = NSOpenPanel()
        p.message = "Select Path of Exile 2 / Cache / Logs / Client.txt"
        p.allowedContentTypes = [.plainText]
        if let folder = gameFolder() { p.directoryURL = URL(fileURLWithPath: folder + "/Cache/Logs") }
        return dialog(p) { p.runModal() } == .OK ? p.url?.path : nil
    }
    func gameFolder() -> String? {
        NSRunningApplication.runningApplications(withBundleIdentifier: gameID).first?.bundleURL?.deletingLastPathComponent().path
    }
    // Returns the chosen name, "" to find the log again, or nil.
    func profile(_ names: [String], _ current: String, _ note: String) -> String? {
        let a = NSAlert(), box = NSComboBox(frame: CGRect(x: 0, y: 0, width: 300, height: 26))
        a.messageText = "Campaign profile"
        a.informativeText = "Select a save or enter your exact character name.\n" + note
        box.addItems(withObjectValues: names); box.stringValue = current
        a.accessoryView = box
        a.addButton(withTitle: "Use profile"); a.addButton(withTitle: "Cancel"); a.addButton(withTitle: "Auto-find log")
        switch dialog(a.window, { a.runModal() }) {
        case .alertFirstButtonReturn: return box.stringValue.isEmpty ? nil : String(box.stringValue.prefix(40))
        case .alertThirdButtonReturn: return ""
        default: return nil
        }
    }
}

// Reads the game window only, so our own layers are never in the picture. Called from worker threads.
final class Grabber: @unchecked Sendable {
    let lock = NSLock()
    var window: SCWindow?, id: CGWindowID = 0
    final class Box<T>: @unchecked Sendable { var value: T? }
    func find(_ wanted: CGWindowID) -> SCWindow? {
        if let window, id == wanted { return window }
        let done = DispatchSemaphore(value: 0), box = Box<SCWindow>()
        SCShareableContent.getExcludingDesktopWindows(false, onScreenWindowsOnly: true) { c, _ in
            box.value = c?.windows.first { $0.windowID == wanted }; done.signal()
        }
        guard done.wait(timeout: .now() + 3) == .success else { return nil }
        window = box.value; id = wanted
        return window
    }
    func grab(_ wanted: CGWindowID, _ w: Int, _ h: Int, _ out: UnsafeMutableRawPointer) -> Int32 {
        guard CGPreflightScreenCaptureAccess() else { return 1 }
        lock.lock(); defer { lock.unlock() }
        guard let window = find(wanted) else { return 2 }
        let c = SCStreamConfiguration()
        c.width = w; c.height = h; c.showsCursor = false; c.colorSpaceName = CGColorSpace.sRGB
        c.captureResolution = .best; c.ignoreShadowsSingleWindow = true
        let done = DispatchSemaphore(value: 0), box = Box<CGImage>()
        SCScreenshotManager.captureImage(contentFilter: SCContentFilter(desktopIndependentWindow: window), configuration: c) { i, _ in
            box.value = i; done.signal()
        }
        guard done.wait(timeout: .now() + 3) == .success, let image = box.value,
              let ctx = CGContext(data: out, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: srgb,
                                  bitmapInfo: bgra | CGImageAlphaInfo.noneSkipFirst.rawValue) else { self.window = nil; return 2 }
        ctx.draw(image, in: CGRect(x: 0, y: 0, width: w, height: h))
        return 0
    }
}

nonisolated(unsafe) var host: Host!
let grabber = Grabber()
func text(_ p: UnsafePointer<CChar>) -> String { String(cString: p) }

@_cdecl("ea_run") public func eaRun(_ send: @escaping EventFn) {
    let app = NSApplication.shared
    app.setActivationPolicy(.accessory)
    host = Host(send); app.delegate = host
    app.run()
}
// ea_wake and ea_grab may be called from any thread. The rest belong to the main thread.
@_cdecl("ea_wake") public func eaWake() { DispatchQueue.main.async { host.emit(.wake) } }
@_cdecl("ea_grab") public func eaGrab(_ window: Int32, _ w: Int32, _ h: Int32, _ out: UnsafeMutableRawPointer) -> Int32 {
    grabber.grab(CGWindowID(window), Int(w), Int(h), out)
}
@_cdecl("ea_target") public func eaTarget(_ out: UnsafeMutablePointer<Int32>) -> Int32 {
    host.game = host.locate()
    guard let g = host.game else { return 0 }
    out[0] = Int32(g.window); out[1] = Int32(g.frame.minX); out[2] = Int32(g.frame.minY)
    out[3] = Int32(g.frame.width * g.scale); out[4] = Int32(g.frame.height * g.scale)
    return 1
}
@_cdecl("ea_cursor") public func eaCursor(_ out: UnsafeMutablePointer<Int32>) {
    guard let g = host.game else { out[0] = -1; out[1] = -1; return }
    let p = NSEvent.mouseLocation
    out[0] = Int32((p.x - g.frame.minX) * g.scale); out[1] = Int32((g.frame.maxY - p.y) * g.scale)
}
@_cdecl("ea_bind") public func eaBind(_ vk: Int32, _ on: Int32) -> Int32 { host.bind(vk, on != 0) ? 1 : 0 }
@_cdecl("ea_watch") public func eaWatch(_ on: Int32) { host.watching = on != 0 }
@_cdecl("ea_layer") public func eaLayer(_ id: Int32, _ data: UnsafeRawPointer?, _ x: Int32, _ y: Int32, _ w: Int32, _ h: Int32) {
    host.paint(id, data, Int(x), Int(y), Int(w), Int(h))
}
@_cdecl("ea_hide") public func eaHide(_ id: Int32) { host.hide(id) }
@_cdecl("ea_menu") public func eaMenu(_ title: UnsafePointer<CChar>, _ state: UnsafePointer<CChar>, _ leagues: UnsafePointer<CChar>,
                                     _ current: UnsafePointer<CChar>, _ key: Int32) {
    host.menu(text(title), text(state), text(leagues).components(separatedBy: "\n"), text(current), key)
}
@_cdecl("ea_quit") public func eaQuit() { host.quit() }
// The caller frees these strings with ea_free.
@_cdecl("ea_game_folder") public func eaGameFolder() -> UnsafeMutablePointer<CChar>? { host.gameFolder().flatMap { strdup($0) } }
@_cdecl("ea_choose_log") public func eaChooseLog() -> UnsafeMutablePointer<CChar>? { host.chooseLog().flatMap { strdup($0) } }
@_cdecl("ea_profile") public func eaProfile(_ names: UnsafePointer<CChar>, _ current: UnsafePointer<CChar>,
                                           _ note: UnsafePointer<CChar>) -> UnsafeMutablePointer<CChar>? {
    host.profile(text(names).components(separatedBy: "\n"), text(current), text(note)).flatMap { strdup($0) }
}
@_cdecl("ea_free") public func eaFree(_ p: UnsafeMutableRawPointer?) { free(p) }
