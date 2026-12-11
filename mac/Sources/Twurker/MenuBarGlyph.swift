import AppKit

/// The menu bar icon: a speech bubble with an eye, designed on a 24x24 grid (y down)
/// and drawn as a 21x21 pt template image.
enum MenuBarGlyph {
    static func image(active: Bool) -> NSImage {
        let image = NSImage(size: NSSize(width: 21, height: 21), flipped: true) { _ in
            let scale = NSAffineTransform()
            scale.scale(by: 21.0 / 24.0)
            scale.concat()
            NSColor.black.set()  // template: macOS tints it to match the menu bar
            if active {
                let shape = bubble()
                shape.append(eye())
                shape.windingRule = .evenOdd  // cuts the eye out of the bubble
                shape.fill()
                iris(radius: 2.9).fill()
            } else {
                let outline = bubble()
                outline.lineWidth = 1.5
                outline.lineJoinStyle = .round
                outline.stroke()
                let lids = eye()
                lids.lineWidth = 1.3
                lids.lineJoinStyle = .round
                lids.stroke()
                iris(radius: 2.3).fill()
            }
            return true
        }
        image.isTemplate = true
        return image
    }

    private static func bubble() -> NSBezierPath {
        let p = NSBezierPath()
        p.move(to: NSPoint(x: 4.5, y: 2))
        p.line(to: NSPoint(x: 19.5, y: 2))
        p.quad(to: NSPoint(x: 22, y: 4.5), control: NSPoint(x: 22, y: 2))
        p.line(to: NSPoint(x: 22, y: 14))
        p.quad(to: NSPoint(x: 19.5, y: 16.5), control: NSPoint(x: 22, y: 16.5))
        p.line(to: NSPoint(x: 10, y: 16.5))
        p.line(to: NSPoint(x: 5.5, y: 21))
        p.line(to: NSPoint(x: 5.5, y: 16.5))
        p.line(to: NSPoint(x: 4.5, y: 16.5))
        p.quad(to: NSPoint(x: 2, y: 14), control: NSPoint(x: 2, y: 16.5))
        p.line(to: NSPoint(x: 2, y: 4.5))
        p.quad(to: NSPoint(x: 4.5, y: 2), control: NSPoint(x: 2, y: 2))
        p.close()
        return p
    }

    private static func eye() -> NSBezierPath {
        let p = NSBezierPath()
        p.move(to: NSPoint(x: 4.6, y: 9.3))
        p.quad(to: NSPoint(x: 19.4, y: 9.3), control: NSPoint(x: 12, y: 2.1))
        p.quad(to: NSPoint(x: 4.6, y: 9.3), control: NSPoint(x: 12, y: 16.5))
        p.close()
        return p
    }

    private static func iris(radius r: CGFloat) -> NSBezierPath {
        NSBezierPath(ovalIn: NSRect(x: 12 - r, y: 9.3 - r, width: r * 2, height: r * 2))
    }
}

private extension NSBezierPath {
    /// Quadratic curve expressed as the equivalent cubic (macOS 13 has no public quad curve).
    func quad(to p: NSPoint, control c: NSPoint) {
        let p0 = currentPoint
        curve(
            to: p,
            controlPoint1: NSPoint(x: p0.x + 2 / 3 * (c.x - p0.x), y: p0.y + 2 / 3 * (c.y - p0.y)),
            controlPoint2: NSPoint(x: p.x + 2 / 3 * (c.x - p.x), y: p.y + 2 / 3 * (c.y - p.y))
        )
    }
}
