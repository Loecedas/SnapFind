import AppKit
import CoreGraphics

/// Lucide 24×24 路径图标。路径数据与上游 SnapFind `Icons.xaml` 对齐，
/// 统一 1.8 描边、圆角端点。采用纯 CoreGraphics CGPath 矢量绘制，
/// 彻底避免加载 CoreSVG / libxml2 动态库，显著降低常驻内存。
enum LucideIcon: String, CaseIterable {
    case grid, keyboard, scan, scanText, cpu, plug, info, check, shield, file, pin, minus, close
    case settings, languages, copy, search, chevronDown, arrowRight, globe, feedback, github
    case folder, download, rotate, trash, external, eyeOff, warning, error
    case clipboard, power, grip, undo, plus, eye, windowSwitch, arrowUp, arrowDown

    var path: String {
        switch self {
        case .grid:
            return "M4 3 L9 3 A1 1 0 0 1 10 4 L10 9 A1 1 0 0 1 9 10 L4 10 A1 1 0 0 1 3 9 L3 4 A1 1 0 0 1 4 3 Z M15 3 L20 3 A1 1 0 0 1 21 4 L21 9 A1 1 0 0 1 20 10 L15 10 A1 1 0 0 1 14 9 L14 4 A1 1 0 0 1 15 3 Z M15 14 L20 14 A1 1 0 0 1 21 15 L21 20 A1 1 0 0 1 20 21 L15 21 A1 1 0 0 1 14 20 L14 15 A1 1 0 0 1 15 14 Z M4 14 L9 14 A1 1 0 0 1 10 15 L10 20 A1 1 0 0 1 9 21 L4 21 A1 1 0 0 1 3 20 L3 15 A1 1 0 0 1 4 14 Z"
        case .keyboard:
            return "M10 8 L10.01 8 M12 12 L12.01 12 M14 8 L14.01 8 M16 12 L16.01 12 M18 8 L18.01 8 M6 8 L6.01 8 M7 16 L17 16 M8 12 L8.01 12 M4 4 L20 4 A2 2 0 0 1 22 6 L22 18 A2 2 0 0 1 20 20 L4 20 A2 2 0 0 1 2 18 L2 6 A2 2 0 0 1 4 4 Z"
        case .scan:
            return "M3 7 L3 5 A2 2 0 0 1 5 3 L7 3 M17 3 L19 3 A2 2 0 0 1 21 5 L21 7 M21 17 L21 19 A2 2 0 0 1 19 21 L17 21 M7 21 L5 21 A2 2 0 0 1 3 19 L3 17 M7 12 L17 12"
        case .scanText:
            return "M3 7 L3 5 A2 2 0 0 1 5 3 L7 3 M17 3 L19 3 A2 2 0 0 1 21 5 L21 7 M21 17 L21 19 A2 2 0 0 1 19 21 L17 21 M7 21 L5 21 A2 2 0 0 1 3 19 L3 17 M7 8 L17 8 M7 12 L17 12 M7 16 L14 16"
        case .cpu:
            return "M12 20 L12 22 M12 2 L12 4 M17 20 L17 22 M17 2 L17 4 M2 12 L4 12 M2 17 L4 17 M2 7 L4 7 M20 12 L22 12 M20 17 L22 17 M20 7 L22 7 M7 20 L7 22 M7 2 L7 4 M6 4 L18 4 A2 2 0 0 1 20 6 L20 18 A2 2 0 0 1 18 20 L6 20 A2 2 0 0 1 4 18 L4 6 A2 2 0 0 1 6 4 Z M9 8 L15 8 A1 1 0 0 1 16 9 L16 15 A1 1 0 0 1 15 16 L9 16 A1 1 0 0 1 8 15 L8 9 A1 1 0 0 1 9 8 Z"
        case .plug:
            return "M15.39 4.39 A1 1 0 0 0 17.07 3.916 A2.5 2.5 0 1 1 20.084 6.931 A1 1 0 0 0 19.61 8.611 L21.293 10.293 A2.414 2.414 0 0 1 21.293 13.707 L19.61 15.39 A1 1 0 0 1 17.93 14.916 A2.5 2.5 0 1 0 14.916 17.931 A1 1 0 0 1 15.39 19.611 L13.707 21.293 A2.414 2.414 0 0 1 10.293 21.293 L8.61 19.61 A1 1 0 0 0 6.93 20.084 A2.5 2.5 0 1 1 3.916 17.069 A1 1 0 0 0 4.39 15.389 L2.707 13.707 A2.414 2.414 0 0 1 2.707 10.293 L4.39 8.61 A1 1 0 0 1 6.07 9.084 A2.5 2.5 0 1 0 9.084 6.069 A1 1 0 0 1 8.61 4.389 L10.293 2.707 A2.414 2.414 0 0 1 13.707 2.707 Z"
        case .info:
            return "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 Z M12 16 L12 12 M12 8 L12.01 8"
        case .check:
            return "M20 6 L9 17 L4 12"
        case .shield:
            return "M20 13 C20 18 16.5 20.5 12.34 21.95 A1 1 0 0 1 11.67 21.94 C7.5 20.5 4 18 4 13 L4 6 A1 1 0 0 1 5 5 C7 5 9.5 3.8 11.24 2.28 A1.17 1.17 0 0 1 12.76 2.28 C14.51 3.81 17 5 19 5 A1 1 0 0 1 20 6 Z M9 12 L11 14 L15 10"
        case .file:
            return "M6 22 A2 2 0 0 1 4 20 L4 4 A2 2 0 0 1 6 2 L14 2 A2.4 2.4 0 0 1 15.704 2.706 L19.292 6.294 A2.4 2.4 0 0 1 20 8 L20 20 A2 2 0 0 1 18 22 Z M14 2 L14 7 A1 1 0 0 0 15 8 L20 8 M10 9 L8 9 M16 13 L8 13 M16 17 L8 17"
        case .pin:
            return "M12 17 L12 22 M9 10.76 A2 2 0 0 1 7.89 12.55 L6.11 13.45 A2 2 0 0 0 5 15.24 L5 16 A1 1 0 0 0 6 17 L18 17 A1 1 0 0 0 19 16 L19 15.24 A2 2 0 0 0 17.89 13.45 L16.11 12.55 A2 2 0 0 1 15 10.76 L15 7 A1 1 0 0 1 16 6 A2 2 0 0 0 16 2 L8 2 A2 2 0 0 0 8 6 A1 1 0 0 1 9 7 Z"
        case .minus:
            return "M5 12 L19 12"
        case .close:
            return "M5 5 L19 19 M19 5 L5 19"
        case .settings:
            return "M14 17 L5 17 M19 7 L10 7 M17 14 A3 3 0 1 0 17 20 A3 3 0 1 0 17 14 Z M7 4 A3 3 0 1 0 7 10 A3 3 0 1 0 7 4 Z"
        case .languages:
            return "M5 8 L11 14 M4 14 L10 8 L12 5 M2 5 L14 5 M7 2 L8 2 M22 22 L17 12 L12 22 M14 18 L20 18"
        case .copy:
            return "M10 8 L20 8 A2 2 0 0 1 22 10 L22 20 A2 2 0 0 1 20 22 L10 22 A2 2 0 0 1 8 20 L8 10 A2 2 0 0 1 10 8 Z M4 16 C2.9 16 2 15.1 2 14 L2 4 C2 2.9 2.9 2 4 2 L14 2 C15.1 2 16 2.9 16 4"
        case .search:
            return "M21 21 L16.66 16.66 M11 3 A8 8 0 1 0 11 19 A8 8 0 1 0 11 3 Z"
        case .chevronDown:
            return "M6 9 L12 15 L18 9"
        case .arrowRight:
            return "M5 12 L19 12 M12 5 L19 12 L12 19"
        case .globe:
            return "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 Z M12 2 A14.5 14.5 0 0 0 12 22 A14.5 14.5 0 0 0 12 2 M2 12 L22 12"
        case .feedback:
            return "M21 15 A2 2 0 0 1 19 17 L7 17 L3 21 L3 5 A2 2 0 0 1 5 3 L19 3 A2 2 0 0 1 21 5 Z M7 8 L17 8 M7 12 L13 12"
        case .github:
            return "M15 22 L15 18 A4.8 4.8 0 0 0 14 14.5 C17.14 14.15 20.44 12.96 20.44 7.5 A5.44 5.44 0 0 0 19 3.77 A5.07 5.07 0 0 0 18.91 0.07 S17.73 -0.28 15 1.55 A13.38 13.38 0 0 0 8 1.55 C5.27 -0.28 4.09 0.07 4.09 0.07 A5.07 5.07 0 0 0 4 3.77 A5.44 5.44 0 0 0 2.5 7.5 C2.5 12.92 5.8 14.11 8.94 14.5 A4.8 4.8 0 0 0 8 17.95 L8 22 M8 19 C3.5 20.5 3.5 16.5 1.5 16"
        case .folder:
            return "M20 20 A2 2 0 0 0 22 18 L22 8 A2 2 0 0 0 20 6 L12.1 6 A2 2 0 0 1 10.41 5.1 L9.6 3.9 A2 2 0 0 0 7.93 3 L4 3 A2 2 0 0 0 2 5 L2 18 A2 2 0 0 0 4 20 Z"
        case .download:
            return "M12 15 L12 3 M21 15 L21 19 A2 2 0 0 1 19 21 L5 21 A2 2 0 0 1 3 19 L3 15 M7 10 L12 15 L17 10"
        case .rotate:
            return "M3 12 A9 9 0 0 1 12 3 A9.75 9.75 0 0 1 18.74 5.74 L21 8 M21 3 L21 8 L16 8 M21 12 A9 9 0 0 1 12 21 A9.75 9.75 0 0 1 5.26 18.26 L3 16 M8 16 L3 16 L3 21"
        case .trash:
            return "M10 11 L10 17 M14 11 L14 17 M19 6 L19 20 A2 2 0 0 1 17 22 L7 22 A2 2 0 0 1 5 20 L5 6 M3 6 L21 6 M8 6 L8 4 A2 2 0 0 1 10 2 L14 2 A2 2 0 0 1 16 4 L16 6"
        case .external:
            return "M7 7 L17 7 L17 17 M7 17 L17 7"
        case .eyeOff:
            return "M10.73 5.08 A10.43 10.43 0 0 1 12 5 C19 5 22 12 22 12 A13.16 13.16 0 0 1 20.33 14.68 M6.61 6.61 A13.5 13.5 0 0 0 2 12 C2 12 5 19 12 19 A9.74 9.74 0 0 0 17.39 17.39 M2 2 L22 22 M9.88 9.88 A3 3 0 0 0 14.12 14.12"
        case .warning:
            return "M21.73 18 L13.73 4 A2 2 0 0 0 10.25 4 L2.25 18 A2 2 0 0 0 4 21 L20 21 A2 2 0 0 0 21.73 18 M12 9 L12 13 M12 17 L12.01 17"
        case .error:
            return "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 Z M15 9 L9 15 M9 9 L15 15"
        case .clipboard:
            return "M9 2 L15 2 A1 1 0 0 1 16 3 L16 5 A1 1 0 0 1 15 6 L9 6 A1 1 0 0 1 8 5 L8 3 A1 1 0 0 1 9 2 Z M16 4 L18 4 A2 2 0 0 1 20 6 L20 20 A2 2 0 0 1 18 22 L6 22 A2 2 0 0 1 4 20 L4 6 A2 2 0 0 1 6 4 L8 4"
        case .power:
            return "M12 2 L12 12 M18.36 6.64 A9 9 0 1 1 5.64 6.64"
        case .grip:
            return "M9 5 A1 1 0 1 0 9 7 A1 1 0 1 0 9 5 Z M9 11 A1 1 0 1 0 9 13 A1 1 0 1 0 9 11 Z M9 17 A1 1 0 1 0 9 19 A1 1 0 1 0 9 17 Z M15 5 A1 1 0 1 0 15 7 A1 1 0 1 0 15 5 Z M15 11 A1 1 0 1 0 15 13 A1 1 0 1 0 15 11 Z M15 17 A1 1 0 1 0 15 19 A1 1 0 1 0 15 17 Z"
        case .undo:
            return "M9 14 L4 9 L9 4 M20 20 L20 13 A4 4 0 0 0 16 9 L4 9"
        case .plus:
            return "M12 5 L12 19 M5 12 L19 12"
        case .eye:
            return "M2 12 C4.5 7 8 5 12 5 C16 5 19.5 7 22 12 C19.5 17 16 19 12 19 C8 19 4.5 17 2 12 Z M12 9 A3 3 0 1 0 12 15 A3 3 0 1 0 12 9 Z"
        case .windowSwitch:
            return "M4 4 L20 4 A2 2 0 0 1 22 6 L22 18 A2 2 0 0 1 20 20 L4 20 A2 2 0 0 1 2 18 L2 6 A2 2 0 0 1 4 4 Z M2 9 L22 9 M6 6.5 L6.01 6.5 M10 6.5 L10.01 6.5"
        case .arrowUp:
            return "M12 19 L12 5 M5 12 L12 5 L19 12"
        case .arrowDown:
            return "M12 5 L12 19 M19 12 L12 19 L5 12"
        }
    }

    var isFilled: Bool { false }
}

/// 轻量级纯 Swift SVG Path 解析器（支持 M/L/H/V/C/S/A/Z），直接输出 CGPath，零外部框架依赖。
private enum SVGPathParser {
    static func parse(_ d: String) -> CGPath {
        let path = CGMutablePath()
        let tokens = tokenize(d)
        var i = 0
        var cmd: Character = " "
        var cur = CGPoint.zero
        var start = CGPoint.zero
        var lastControl: CGPoint?

        func nextFloat() -> CGFloat? {
            guard i < tokens.count, let v = Double(tokens[i]) else { return nil }
            i += 1
            return CGFloat(v)
        }

        while i < tokens.count {
            let tok = tokens[i]
            if tok.count == 1, let ch = tok.first, ch.isLetter {
                cmd = ch
                i += 1
                if cmd == "Z" || cmd == "z" {
                    path.closeSubpath()
                    cur = start
                    lastControl = nil
                    continue
                }
            }

            switch cmd {
            case "M":
                guard let x = nextFloat(), let y = nextFloat() else { return path }
                cur = CGPoint(x: x, y: y)
                start = cur
                path.move(to: cur)
                cmd = "L"
                lastControl = nil
            case "L":
                guard let x = nextFloat(), let y = nextFloat() else { return path }
                cur = CGPoint(x: x, y: y)
                path.addLine(to: cur)
                lastControl = nil
            case "H":
                guard let x = nextFloat() else { return path }
                cur = CGPoint(x: x, y: cur.y)
                path.addLine(to: cur)
                lastControl = nil
            case "V":
                guard let y = nextFloat() else { return path }
                cur = CGPoint(x: cur.x, y: y)
                path.addLine(to: cur)
                lastControl = nil
            case "C":
                guard let x1 = nextFloat(), let y1 = nextFloat(),
                      let x2 = nextFloat(), let y2 = nextFloat(),
                      let x = nextFloat(), let y = nextFloat() else { return path }
                let cp1 = CGPoint(x: x1, y: y1)
                let cp2 = CGPoint(x: x2, y: y2)
                let end = CGPoint(x: x, y: y)
                path.addCurve(to: end, control1: cp1, control2: cp2)
                lastControl = cp2
                cur = end
            case "S":
                guard let x2 = nextFloat(), let y2 = nextFloat(),
                      let x = nextFloat(), let y = nextFloat() else { return path }
                let cp1: CGPoint
                if let lc = lastControl {
                    cp1 = CGPoint(x: 2 * cur.x - lc.x, y: 2 * cur.y - lc.y)
                } else {
                    cp1 = cur
                }
                let cp2 = CGPoint(x: x2, y: y2)
                let end = CGPoint(x: x, y: y)
                path.addCurve(to: end, control1: cp1, control2: cp2)
                lastControl = cp2
                cur = end
            case "A":
                guard let rx = nextFloat(), let ry = nextFloat(),
                      let xAxisRot = nextFloat(),
                      let largeArc = nextFloat(), let sweep = nextFloat(),
                      let x = nextFloat(), let y = nextFloat() else { return path }
                let end = CGPoint(x: x, y: y)
                addSVGArc(
                    to: path,
                    from: cur,
                    to: end,
                    rx: abs(rx),
                    ry: abs(ry),
                    xAxisRotationDeg: xAxisRot,
                    largeArcFlag: largeArc != 0,
                    sweepFlag: sweep != 0
                )
                cur = end
                lastControl = nil
            default:
                i += 1
            }
        }
        return path
    }

    private static func tokenize(_ s: String) -> [String] {
        var result: [String] = []
        let chars = Array(s)
        var i = 0
        while i < chars.count {
            let c = chars[i]
            if c == " " || c == "\t" || c == "\n" || c == "\r" || c == "," {
                i += 1
                continue
            }
            if c.isLetter {
                result.append(String(c))
                i += 1
                continue
            }
            var j = i
            if chars[j] == "-" || chars[j] == "+" { j += 1 }
            var hasDot = false
            while j < chars.count {
                let ch = chars[j]
                if ch.isNumber {
                    j += 1
                } else if ch == "." && !hasDot {
                    hasDot = true
                    j += 1
                } else {
                    break
                }
            }
            if j > i {
                result.append(String(chars[i..<j]))
                i = j
            } else {
                i += 1
            }
        }
        return result
    }

    /// W3C SVG 1.1 F.6.5 endpoint-to-center elliptical arc converted to cubic Bezier segments.
    private static func addSVGArc(
        to path: CGMutablePath,
        from p1: CGPoint,
        to p2: CGPoint,
        rx rxIn: CGFloat,
        ry ryIn: CGFloat,
        xAxisRotationDeg: CGFloat,
        largeArcFlag: Bool,
        sweepFlag: Bool
    ) {
        if hypot(p2.x - p1.x, p2.y - p1.y) < 1e-6 { return }
        if rxIn < 1e-6 || ryIn < 1e-6 {
            path.addLine(to: p2)
            return
        }
        let phi = xAxisRotationDeg * .pi / 180.0
        let cosPhi = cos(phi)
        let sinPhi = sin(phi)

        let dx2 = (p1.x - p2.x) * 0.5
        let dy2 = (p1.y - p2.y) * 0.5
        let x1p = cosPhi * dx2 + sinPhi * dy2
        let y1p = -sinPhi * dx2 + cosPhi * dy2

        var rx = rxIn
        var ry = ryIn
        let lambda = (x1p * x1p) / (rx * rx) + (y1p * y1p) / (ry * ry)
        if lambda > 1.0 {
            let s = sqrt(lambda)
            rx *= s
            ry *= s
        }

        let rx2 = rx * rx
        let ry2 = ry * ry
        let x1p2 = x1p * x1p
        let y1p2 = y1p * y1p

        let num = max(0, rx2 * ry2 - rx2 * y1p2 - ry2 * x1p2)
        let den = max(1e-9, rx2 * y1p2 + ry2 * x1p2)
        let coef = (largeArcFlag == sweepFlag ? -1.0 : 1.0) * sqrt(num / den)
        let cxp = coef * (rx * y1p / ry)
        let cyp = coef * -(ry * x1p / rx)

        let cx = cosPhi * cxp - sinPhi * cyp + (p1.x + p2.x) * 0.5
        let cy = sinPhi * cxp + cosPhi * cyp + (p1.y + p2.y) * 0.5

        func vecAngle(_ ux: CGFloat, _ uy: CGFloat, _ vx: CGFloat, _ vy: CGFloat) -> CGFloat {
            let dot = ux * vx + uy * vy
            let len = max(1e-9, hypot(ux, uy) * hypot(vx, vy))
            var ang = acos(max(-1, min(1, dot / len)))
            if ux * vy - uy * vx < 0 { ang = -ang }
            return ang
        }

        let ux = (x1p - cxp) / rx
        let uy = (y1p - cyp) / ry
        let vx = (-x1p - cxp) / rx
        let vy = (-y1p - cyp) / ry

        let theta1 = vecAngle(1, 0, ux, uy)
        var dTheta = vecAngle(ux, uy, vx, vy)
        if !sweepFlag && dTheta > 0 { dTheta -= 2 * .pi }
        if sweepFlag && dTheta < 0 { dTheta += 2 * .pi }

        let segs = max(1, Int(ceil(abs(dTheta) / (.pi * 0.5))))
        let delta = dTheta / CGFloat(segs)
        let alpha = (4.0 / 3.0) * tan(delta * 0.25)

        var t1 = theta1
        for _ in 0..<segs {
            let t2 = t1 + delta
            let cos1 = cos(t1), sin1 = sin(t1)
            let cos2 = cos(t2), sin2 = sin(t2)

            let e1x = cos1 - alpha * sin1
            let e1y = sin1 + alpha * cos1
            let e2x = cos2 + alpha * sin2
            let e2y = sin2 - alpha * cos2

            func mapPt(_ px: CGFloat, _ py: CGFloat) -> CGPoint {
                let sx = px * rx
                let sy = py * ry
                return CGPoint(
                    x: cosPhi * sx - sinPhi * sy + cx,
                    y: sinPhi * sx + cosPhi * sy + cy
                )
            }

            path.addCurve(to: mapPt(cos2, sin2), control1: mapPt(e1x, e1y), control2: mapPt(e2x, e2y))
            t1 = t2
        }
    }
}

@MainActor
enum LucideImage {
    private static var pathCache: [LucideIcon: CGPath] = [:]
    private static let cache: NSCache<NSString, NSImage> = {
        let c = NSCache<NSString, NSImage>()
        c.countLimit = 48
        return c
    }()

    static func clearCache() {
        cache.removeAllObjects()
    }

    private static func cgPath(for icon: LucideIcon) -> CGPath {
        if let p = pathCache[icon] { return p }
        let parsed = SVGPathParser.parse(icon.path)
        pathCache[icon] = parsed
        return parsed
    }

    static func image(_ icon: LucideIcon, size: CGFloat = 16, color: NSColor? = nil, strokeWidth: CGFloat = 1.8) -> NSImage {
        let hex = color.map(hexString) ?? "template"
        let key = "\(icon.rawValue)-\(size)-\(hex)-\(strokeWidth)" as NSString
        if let cached = cache.object(forKey: key) { return cached }

        let cgPath = cgPath(for: icon)
        let drawColor = color ?? .black
        let image = NSImage(size: NSSize(width: size, height: size), flipped: true) { rect in
            guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
            let scale = min(rect.width, rect.height) / 24.0
            ctx.saveGState()
            ctx.scaleBy(x: scale, y: scale)
            ctx.addPath(cgPath)
            ctx.setStrokeColor(drawColor.cgColor)
            ctx.setLineWidth(strokeWidth)
            ctx.setLineCap(.round)
            ctx.setLineJoin(.round)
            ctx.strokePath()
            ctx.restoreGState()
            return true
        }
        image.isTemplate = (color == nil)
        cache.setObject(image, forKey: key)
        return image
    }

    private static func hexString(_ color: NSColor) -> String {
        guard let rgb = color.usingColorSpace(.sRGB) else { return "#000000" }
        return String(format: "#%02X%02X%02X", Int(rgb.redComponent * 255), Int(rgb.greenComponent * 255), Int(rgb.blueComponent * 255))
    }
}

/// 菜单栏图标：纯 CoreGraphics 矢量绘制（取景框 + 三行文字 + 放大镜），
/// 零 CoreSVG 加载，使用 macOS 模板图自动适配浅色/深色菜单栏。
@MainActor
enum MenuBarIcon {
    private static var cached: NSImage?

    static func image() -> NSImage {
        if let cached { return cached }
        let framePath = SVGPathParser.parse("M58 92 V70 A12 12 0 0 1 70 58 H94 M182 58 H206 A12 12 0 0 1 218 70 V92 M58 182 V204 A12 12 0 0 0 70 216 H94")
        let image = NSImage(size: NSSize(width: 18, height: 18), flipped: true) { rect in
            guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
            let scale = min(rect.width, rect.height) / 202.0
            ctx.saveGState()
            ctx.scaleBy(x: scale, y: scale)
            ctx.translateBy(x: -38, y: -37)

            ctx.setStrokeColor(NSColor.black.cgColor)
            ctx.setFillColor(NSColor.black.cgColor)
            ctx.setLineCap(.round)
            ctx.setLineJoin(.round)

            ctx.addPath(framePath)
            ctx.setLineWidth(14.5)
            ctx.strokePath()

            for (y, w): (CGFloat, CGFloat) in [(88, 84), (118, 56), (148, 38)] {
                let bar = CGPath(roundedRect: CGRect(x: 84, y: y, width: w, height: 14), cornerWidth: 7, cornerHeight: 7, transform: nil)
                ctx.addPath(bar)
                ctx.fillPath()
            }

            ctx.setLineWidth(14.5)
            ctx.strokeEllipse(in: CGRect(x: 140, y: 136, width: 64, height: 64))

            ctx.beginPath()
            ctx.move(to: CGPoint(x: 196, y: 192))
            ctx.addLine(to: CGPoint(x: 219, y: 215))
            ctx.setLineWidth(16)
            ctx.strokePath()

            ctx.restoreGState()
            return true
        }
        image.isTemplate = true
        cached = image
        return image
    }
}

/// 方案 B 品牌图标：纯净白色 macOS Squircle 圆角底板 + 矢量取景框与放大镜（纯 CoreGraphics 绘制）。
@MainActor
enum AppBrandIcon {
    private static var cachedLarge: NSImage?
    private static var cachedSmall: NSImage?

    static func clearCache() {
        cachedLarge = nil
        cachedSmall = nil
    }

    static func image(size: CGFloat) -> NSImage {
        let isSmall = size <= 24
        if let cached = isSmall ? cachedSmall : cachedLarge {
            let copy = cached.copy() as! NSImage
            copy.size = NSSize(width: size, height: size)
            return copy
        }

        let framePath = SVGPathParser.parse("M76 102 V86 A8 8 0 0 1 84 78 H100 M176 78 H192 A8 8 0 0 1 200 86 V102 M76 174 V190 A8 8 0 0 0 84 198 H100")
        let image = NSImage(size: NSSize(width: size, height: size), flipped: true) { rect in
            guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
            let scale = min(rect.width, rect.height) / 208.0
            ctx.saveGState()
            ctx.scaleBy(x: scale, y: scale)
            ctx.translateBy(x: -16, y: -16)

            let cardRect = CGRect(x: 20, y: 20, width: 200, height: 200)
            let cardPath = CGPath(roundedRect: cardRect, cornerWidth: 44, cornerHeight: 44, transform: nil)
            ctx.addPath(cardPath)
            ctx.setFillColor(NSColor.white.cgColor)
            ctx.fillPath()
            ctx.addPath(cardPath)
            ctx.setStrokeColor(NSColor(white: 0, alpha: 0.14).cgColor)
            ctx.setLineWidth(isSmall ? 5.0 : 2.5)
            ctx.strokePath()

            ctx.translateBy(x: -18, y: -18)
            ctx.setLineCap(.round)
            ctx.setLineJoin(.round)

            let brandBlue = NSColor(srgbRed: 0, green: 0.471, blue: 0.831, alpha: 1).cgColor
            let brandDark = NSColor(srgbRed: 0, green: 0.353, blue: 0.620, alpha: 1).cgColor

            ctx.addPath(framePath)
            ctx.setStrokeColor(brandBlue)
            ctx.setLineWidth(isSmall ? 12.0 : 9.5)
            ctx.strokePath()

            let bars: [(CGFloat, CGFloat, NSColor)] = [
                (102, 68, NSColor(srgbRed: 0.067, green: 0.094, blue: 0.153, alpha: 1)),
                (124, 46, NSColor(srgbRed: 0.322, green: 0.322, blue: 0.357, alpha: 1)),
                (146, 30, NSColor(srgbRed: 0.631, green: 0.631, blue: 0.667, alpha: 1))
            ]
            for (y, w, c) in bars {
                let bar = CGPath(roundedRect: CGRect(x: 94, y: y, width: w, height: 10), cornerWidth: 5, cornerHeight: 5, transform: nil)
                ctx.addPath(bar)
                ctx.setFillColor(c.cgColor)
                ctx.fillPath()
            }

            let lensRect = CGRect(x: 137, y: 135, width: 54, height: 54)
            ctx.setFillColor(NSColor.white.cgColor)
            ctx.fillEllipse(in: lensRect)
            ctx.setStrokeColor(brandBlue)
            ctx.setLineWidth(isSmall ? 13.0 : 10.5)
            ctx.strokeEllipse(in: lensRect)

            ctx.beginPath()
            ctx.move(to: CGPoint(x: 183, y: 181))
            ctx.addLine(to: CGPoint(x: 201, y: 199))
            ctx.setStrokeColor(brandDark)
            ctx.setLineWidth(isSmall ? 15.0 : 12.5)
            ctx.strokePath()

            ctx.restoreGState()
            return true
        }
        if isSmall { cachedSmall = image } else { cachedLarge = image }
        return image
    }
}
