// Draws the disk image window's background: a heading, an arrow from Ollo to the Applications folder, and (for a
// build without an Apple Developer ID) how to open it the first time. Writes background.png (640 × 400) and
// background@2x.png beside it, which make-dmg.sh hands to dmgbuild as one HiDPI image.
// Used by make-dmg.sh:  swift mac/Resources/render-dmg-background.swift <out-dir> [--unsigned]
//
// The icon centres here must match make-dmg.sh's (APP_X, APPS_X, ICONS_Y), in the same top-left coordinates.
import AppKit

let args = Array(CommandLine.arguments.dropFirst())
guard (1...2).contains(args.count), args.count == 1 || args[1] == "--unsigned" else {
    FileHandle.standardError.write("usage: render-dmg-background.swift <out-dir> [--unsigned]\n".data(using: .utf8)!)
    exit(1)
}
let outDir = URL(fileURLWithPath: args[0])
let unsigned = args.count == 2

let width: CGFloat = 640, height: CGFloat = 400
let appX: CGFloat = 170, appsX: CGFloat = 470, iconsY: CGFloat = 190

func color(_ hex: UInt32, _ alpha: CGFloat = 1) -> NSColor {
    NSColor(srgbRed: CGFloat(hex >> 16 & 0xff) / 255, green: CGFloat(hex >> 8 & 0xff) / 255,
            blue: CGFloat(hex & 0xff) / 255, alpha: alpha)
}
let brand = color(0x2347c8)
let ink = color(0x1b2240)
let muted = color(0x5b6480)

/// Text centred on x, with its first line's top at y (top-left coordinates).
func text(_ string: String, x: CGFloat, y: CGFloat, width w: CGFloat, font: NSFont, color c: NSColor) {
    let style = NSMutableParagraphStyle()
    style.alignment = .center
    style.lineSpacing = 2
    let attributed = NSAttributedString(string: string, attributes: [.font: font, .foregroundColor: c, .paragraphStyle: style])
    let box = attributed.boundingRect(with: NSSize(width: w, height: 200), options: [.usesLineFragmentOrigin])
    attributed.draw(with: NSRect(x: x - w / 2, y: height - y - ceil(box.height), width: w, height: ceil(box.height)),
                    options: [.usesLineFragmentOrigin])
}

func draw() {
    // A pale ground, a touch bluer at the bottom, so Finder's dark icon labels read on it.
    NSGradient(starting: color(0xfbfcff), ending: color(0xeaeef9))!.draw(in: NSRect(x: 0, y: 0, width: width, height: height), angle: -90)
    // A soft glow of the brand colour behind the drop target.
    NSGradient(starting: color(0x2347c8, 0.10), ending: color(0x2347c8, 0))!
        .draw(fromCenter: NSPoint(x: appsX, y: height - iconsY), radius: 0,
              toCenter: NSPoint(x: appsX, y: height - iconsY), radius: 120, options: [])

    text("Drag Ollo into Applications", x: width / 2, y: 40, width: 560,
         font: .systemFont(ofSize: 20, weight: .semibold), color: ink)
    text("Your recordings, transcripts and notes stay on this Mac.", x: width / 2, y: 70, width: 560,
         font: .systemFont(ofSize: 13), color: muted)

    // The arrow: three of the mark's rounded bars, growing, then a chevron, between the two icons.
    brand.setFill()
    let mid = height - iconsY
    let bars: [(x: CGFloat, w: CGFloat, alpha: CGFloat)] = [(250, 14, 0.35), (272, 22, 0.6), (302, 30, 0.85)]
    for bar in bars {
        color(0x2347c8, bar.alpha).setFill()
        NSBezierPath(roundedRect: NSRect(x: bar.x, y: mid - 4, width: bar.w, height: 8), xRadius: 4, yRadius: 4).fill()
    }
    let chevron = NSBezierPath()
    chevron.move(to: NSPoint(x: 352, y: mid + 16))
    chevron.line(to: NSPoint(x: 370, y: mid))
    chevron.line(to: NSPoint(x: 352, y: mid - 16))
    chevron.lineWidth = 8
    chevron.lineCapStyle = .round
    chevron.lineJoinStyle = .round
    brand.setStroke()
    chevron.stroke()

    if unsigned {
        // How to open an app macOS can't check, on a card along the bottom.
        let card = NSRect(x: 40, y: 22, width: width - 80, height: 66)
        color(0xffffff, 0.75).setFill()
        let shape = NSBezierPath(roundedRect: card, xRadius: 12, yRadius: 12)
        shape.fill()
        color(0xd5dbeb).setStroke()
        shape.lineWidth = 1
        shape.stroke()
        text("Opening Ollo for the first time", x: width / 2, y: height - card.maxY + 12, width: card.width - 32,
             font: .systemFont(ofSize: 12, weight: .semibold), color: ink)
        text("If macOS says it can't verify Ollo, open System Settings → Privacy & Security,\nscroll down and click Open Anyway. You only do this once.",
             x: width / 2, y: height - card.maxY + 30, width: card.width - 32,
             font: .systemFont(ofSize: 11.5), color: muted)
    }
}

for scale in [1, 2] {
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(width) * scale, pixelsHigh: Int(height) * scale,
                               bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                               colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    rep.size = NSSize(width: width, height: height) // points, so scale 2 draws the same layout at twice the pixels
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    draw()
    NSGraphicsContext.restoreGraphicsState()
    let name = scale == 1 ? "background.png" : "background@2x.png"
    try! rep.representation(using: .png, properties: [:])!.write(to: outDir.appendingPathComponent(name))
}
