import AppKit
import Foundation

// Full-detail pure-white icon (>= 64px), zero blue-gray wash
let svgLarge = """
<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 240 240">
<defs>
  <linearGradient id="brand" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0" stop-color="#0A84FF"/>
    <stop offset="0.6" stop-color="#0078D4"/>
    <stop offset="1" stop-color="#005A9E"/>
  </linearGradient>
</defs>
<rect x="20" y="20" width="200" height="200" rx="44" fill="#FFFFFF" stroke="#000000" stroke-opacity="0.12" stroke-width="2.5"/>
<g transform="translate(-18, -18)">
  <path d="M76 102 V86 A8 8 0 0 1 84 78 H100 M176 78 H192 A8 8 0 0 1 200 86 V102 M76 174 V190 A8 8 0 0 0 84 198 H100" fill="none" stroke="url(#brand)" stroke-width="9.5" stroke-linecap="round" stroke-linejoin="round"/>
  <rect x="94" y="102" width="68" height="10" rx="5" fill="#111827"/>
  <rect x="94" y="124" width="46" height="10" rx="5" fill="#52525B"/>
  <rect x="94" y="146" width="30" height="10" rx="5" fill="#A1A1AA"/>
  <circle cx="164" cy="162" r="27" fill="#FFFFFF" stroke="url(#brand)" stroke-width="10.5"/>
  <path d="M183 181 L201 199" fill="none" stroke="#005A9E" stroke-width="12.5" stroke-linecap="round"/>
</g>
</svg>
"""

// Optically simplified pure-white icon for 16x16 and 32x32 (Activity Monitor / System Settings list)
let svgSmall = """
<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" viewBox="0 0 240 240">
<rect x="12" y="12" width="216" height="216" rx="48" fill="#FFFFFF" stroke="#000000" stroke-opacity="0.18" stroke-width="5"/>
<g transform="translate(-16, -16)">
  <path d="M68 96 V76 A10 10 0 0 1 78 66 H98 M174 66 H194 A10 10 0 0 1 204 76 V96 M68 176 V196 A10 10 0 0 0 78 206 H98" fill="none" stroke="#0078D4" stroke-width="12" stroke-linecap="round" stroke-linejoin="round"/>
  <rect x="92" y="96" width="68" height="14" rx="7" fill="#111827"/>
  <rect x="92" y="126" width="44" height="14" rx="7" fill="#52525B"/>
  <circle cx="164" cy="164" r="28" fill="#FFFFFF" stroke="#0078D4" stroke-width="13"/>
  <path d="M185 185 L204 204" fill="none" stroke="#005A9E" stroke-width="15" stroke-linecap="round"/>
</g>
</svg>
"""

guard
    let largeData = svgLarge.data(using: .utf8), let largeImage = NSImage(data: largeData),
    let smallData = svgSmall.data(using: .utf8), let smallImage = NSImage(data: smallData)
else {
    fputs("cannot render svg\n", stderr)
    exit(1)
}

let output = CommandLine.arguments.count > 1 ? CommandLine.arguments[1] : "AppIcon.iconset"
let fm = FileManager.default
try? fm.removeItem(atPath: output)
try fm.createDirectory(atPath: output, withIntermediateDirectories: true)

let variants: [(String, Int)] = [
    ("icon_16x16.png", 16),
    ("icon_16x16@2x.png", 32),
    ("icon_32x32.png", 32),
    ("icon_32x32@2x.png", 64),
    ("icon_128x128.png", 128),
    ("icon_128x128@2x.png", 256),
    ("icon_256x256.png", 256),
    ("icon_256x256@2x.png", 512),
    ("icon_512x512.png", 512),
    ("icon_512x512@2x.png", 1024)
]

for (name, size) in variants {
    guard let rep = NSBitmapImageRep(
        bitmapDataPlanes: nil,
        pixelsWide: size,
        pixelsHigh: size,
        bitsPerSample: 8,
        samplesPerPixel: 4,
        hasAlpha: true,
        isPlanar: false,
        colorSpaceName: .deviceRGB,
        bytesPerRow: 0,
        bitsPerPixel: 0
    ) else { continue }
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    NSGraphicsContext.current?.imageInterpolation = .high
    NSColor.clear.setFill()
    NSRect(x: 0, y: 0, width: size, height: size).fill()
    let source = size <= 32 ? smallImage : largeImage
    source.draw(in: NSRect(x: 0, y: 0, width: size, height: size), from: .zero, operation: .sourceOver, fraction: 1)
    NSGraphicsContext.restoreGraphicsState()
    if let png = rep.representation(using: .png, properties: [:]) {
        try png.write(to: URL(fileURLWithPath: output).appendingPathComponent(name))
    }
}
print("icon set written to \(output)")
