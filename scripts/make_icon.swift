// Draws the app icon and writes Resources/AppIcon.icns.
//   swift scripts/make_icon.swift
// PNGs go to build/AppIcon.iconset. Design space is 1024x1024 with y pointing down.
import AppKit

let root = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent()
let iconset = root.appendingPathComponent("build/AppIcon.iconset")
let icns = root.appendingPathComponent("Resources/AppIcon.icns")
let sRGB = CGColorSpace(name: CGColorSpace.sRGB)!

func color(_ hex: UInt32, _ alpha: CGFloat = 1) -> CGColor {
    CGColor(colorSpace: sRGB, components: [
        CGFloat((hex >> 16) & 0xFF) / 255, CGFloat((hex >> 8) & 0xFF) / 255, CGFloat(hex & 0xFF) / 255, alpha,
    ])!
}

func pt(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: x, y: y) }

func circle(_ ctx: CGContext, _ x: CGFloat, _ y: CGFloat, _ r: CGFloat, _ fill: CGColor) {
    ctx.setFillColor(fill)
    ctx.fillEllipse(in: CGRect(x: x - r, y: y - r, width: r * 2, height: r * 2))
}

func render(_ px: Int) -> Data {
    let ctx = CGContext(data: nil, width: px, height: px, bitsPerComponent: 8, bytesPerRow: 0,
                        space: sRGB, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    let k = CGFloat(px) / 1024
    ctx.translateBy(x: 0, y: CGFloat(px))
    ctx.scaleBy(x: k, y: -k)

    // 1. Rounded square with a vertical gradient.
    ctx.saveGState()
    ctx.addPath(CGPath(roundedRect: CGRect(x: 100, y: 100, width: 824, height: 824),
                       cornerWidth: 185, cornerHeight: 185, transform: nil))
    ctx.clip()
    let gradient = CGGradient(colorsSpace: sRGB, colors: [color(0x2A2A33), color(0x0E0E12)] as CFArray,
                              locations: [0, 1])!
    ctx.drawLinearGradient(gradient, start: pt(0, 100), end: pt(0, 924), options: [])
    ctx.restoreGState()

    // 2. Speech bubble. Shadows ignore the CTM: offset is in pixels with y up.
    let bubble = CGMutablePath()
    bubble.move(to: pt(300, 250))
    bubble.addLine(to: pt(724, 250))
    bubble.addQuadCurve(to: pt(794, 320), control: pt(794, 250))
    bubble.addLine(to: pt(794, 600))
    bubble.addQuadCurve(to: pt(724, 670), control: pt(794, 670))
    bubble.addLine(to: pt(470, 670))
    bubble.addLine(to: pt(340, 790))
    bubble.addLine(to: pt(340, 670))
    bubble.addLine(to: pt(300, 670))
    bubble.addQuadCurve(to: pt(230, 600), control: pt(230, 670))
    bubble.addLine(to: pt(230, 320))
    bubble.addQuadCurve(to: pt(300, 250), control: pt(230, 250))
    bubble.closeSubpath()
    ctx.saveGState()
    ctx.setShadow(offset: CGSize(width: 0, height: -14 * k), blur: 14 * k, color: color(0x000000, 0.28))
    ctx.setFillColor(color(0x9146FF))
    ctx.addPath(bubble)
    ctx.fillPath()
    ctx.restoreGState()

    // 3. Eye.
    let eye = CGMutablePath()
    eye.move(to: pt(302, 460))
    eye.addQuadCurve(to: pt(722, 460), control: pt(512, 210))
    eye.addQuadCurve(to: pt(302, 460), control: pt(512, 710))
    eye.closeSubpath()
    ctx.setFillColor(color(0xFFFFFF))
    ctx.addPath(eye)
    ctx.fillPath()

    // 4. Iris, pupil, highlight.
    circle(ctx, 512, 460, 90, color(0x9146FF))
    circle(ctx, 512, 460, 40.5, color(0x18181B))
    circle(ctx, 543.5, 428.5, 18, color(0xFFFFFF))

    let rep = NSBitmapImageRep(cgImage: ctx.makeImage()!)
    return rep.representation(using: .png, properties: [:])!
}

try? FileManager.default.removeItem(at: iconset)
try FileManager.default.createDirectory(at: iconset, withIntermediateDirectories: true)
for size in [16, 32, 128, 256, 512] {
    try render(size).write(to: iconset.appendingPathComponent("icon_\(size)x\(size).png"))
    try render(size * 2).write(to: iconset.appendingPathComponent("icon_\(size)x\(size)@2x.png"))
}

let tool = Process()
tool.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
tool.arguments = ["-c", "icns", iconset.path, "-o", icns.path]
try tool.run()
tool.waitUntilExit()
guard tool.terminationStatus == 0 else { exit(tool.terminationStatus) }
print("Wrote \(icns.path)")
