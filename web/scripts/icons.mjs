import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { Resvg } from '@resvg/resvg-js'

const root = new URL('../public/', import.meta.url)
const desktop = new URL('../../desktop/YoursRemotely.Desktop/Assets/', import.meta.url)
mkdirSync(desktop, { recursive: true })
const source = readFileSync(new URL('mark.svg', root), 'utf8')
function png(svg, width) {
  return new Resvg(svg, { fitTo: { mode: 'width', value: width } }).render().asPng()
}

function ico(svg) {
  const sizes = [16, 20, 24, 32, 48, 64, 128, 256]
  const header = Buffer.alloc(6 + 16 * sizes.length)
  header.writeUInt16LE(1, 2)
  header.writeUInt16LE(sizes.length, 4)
  let offset = header.length
  const frames = sizes.map((size, index) => {
    const bytes = png(svg, size)
    const start = 6 + 16 * index
    header[start] = header[start + 1] = size % 256
    header.writeUInt16LE(1, start + 4)
    header.writeUInt16LE(32, start + 6)
    header.writeUInt32LE(bytes.length, start + 8)
    header.writeUInt32LE(offset, start + 12)
    offset += bytes.length
    return bytes
  })
  return Buffer.concat([header, ...frames])
}

for (const size of [192, 512]) writeFileSync(new URL('icon-' + size + '.png', root), png(source, size))
for (const [state, color] of Object.entries({
  app: '', offline: '#9098ad', ready: '#30d692', paused: '#ffb338', active: '#fc6689',
})) {
  const badge = '<circle cx="51" cy="51" r="11" fill="' + color + '" stroke="#fff" stroke-width="4"/>'
  const svg = color ? source.replace('</svg>', badge + '</svg>') : source
  writeFileSync(new URL(state + '.ico', desktop), ico(svg))
  writeFileSync(new URL(state + '.png', desktop), png(svg, 64))
}
