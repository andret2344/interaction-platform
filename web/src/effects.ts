// Match the narrow destination grammar on the service and receiving desktop.
// The editor never fetches a preview or does a DNS lookup.
export function validDestination(value: string) {
  if (value.length < 12 || value.length > 512 || !value.startsWith('https://') || /%(?:[01][\da-f]|7f)/i.test(value)) return false
  const match = /^https:\/\/((?:[a-z\d](?:[a-z\d-]{0,61}[a-z\d])?\.)+[a-z]{2,63})(?:[/?#](?:[a-z\d_.~:/?#@!$&()*+,;=-]|%[a-f\d]{2})*)?$/i.exec(value)
  return !!match && match[1].length <= 253 && !/\.(?:localhost|local|internal|home|lan|arpa|onion|invalid|test|example)$/i.test(match[1])
}

const maxBytes = 16384
const maxSide = 1024
const failure = () => new Error('Invalid image')

// Check dimensions before handing any local raster to the browser. No SVG, remote URL or animations.
export function rasterSize(data: DataView): [number, number] {
  const byte = (offset: number) => data.getUint8(offset)
  const word = (offset: number) => data.getUint16(offset)
  const dword = (offset: number) => data.getUint32(offset)
  const valid = (w: number, h: number): [number, number] => {
    if (!w || !h || w > 8192 || h > 8192 || w * h > 16_777_216) throw failure()
    return [w,h]
  }
  if (dword(0) === 0x89504e47 && dword(4) === 0x0d0a1a0a && dword(8) === 13 && dword(12) === 0x49484452) {
    for (let i = 33; i + 12 <= data.byteLength; i += dword(i) + 12) {
      if (dword(i + 4) === 0x6163544c) throw failure()
      if (dword(i + 4) === 0x49444154) return valid(dword(16), dword(20))
    }
  }
  if (word(0) === 0xffd8) {
    let i = 2
    while (i + 9 <= data.byteLength && byte(i) === 255) {
      if (byte(i + 1) === 255) { i++; continue }
      const marker = byte(i + 1)
      if (marker === 0xc0 || marker === 0xc1 || marker === 0xc2) return valid(word(i + 7), word(i + 5))
      if (marker === 0xda || marker === 0xd9 || word(i + 2) < 2) break
      i += 2 + word(i + 2)
    }
  }
  throw failure()
}

export async function encodePixels(width: number, height: number, pixels: Uint8ClampedArray<ArrayBuffer>) {
  if (width < 1 || height < 1 || width > maxSide || height > maxSide || pixels.length !== width * height * 4) throw failure()
  const stream = new Blob([pixels]).stream().pipeThrough(new CompressionStream('deflate'))
  const compressed = new Uint8Array(await new Response(stream).arrayBuffer())
  if (compressed.length > maxBytes) return null
  return width + 'x' + height + ':' + btoa(String.fromCharCode(...compressed))
}

export async function prepareWatermark(file: File) {
  if (file.size > 8 * 1024 * 1024 || file.size < 12) throw failure()
  const bytes = await file.arrayBuffer()
  const header = new DataView(bytes)
  rasterSize(header)
  const bitmap = await createImageBitmap(new Blob([bytes], { type: header.getUint8(0) === 137 ? 'image/png' : 'image/jpeg' }))
  try {
    const canvas = document.createElement('canvas')
    const ctx = canvas.getContext('2d', { willReadFrequently:true })
    if (!ctx) throw failure()
    const longest = Math.max(bitmap.width, bitmap.height)
    for (let side = Math.min(maxSide, longest); side > 0; side = Math.floor(side * 0.72)) {
      canvas.width = Math.max(1, Math.round(bitmap.width * side / longest))
      canvas.height = Math.max(1, Math.round(bitmap.height * side / longest))
      ctx.imageSmoothingQuality = 'high'
      ctx.drawImage(bitmap, 0, 0, canvas.width, canvas.height)
      const image = ctx.getImageData(0,0,canvas.width,canvas.height)
      const encoded = await encodePixels(canvas.width, canvas.height, image.data)
      if (encoded) return encoded
    }
    throw failure()
  } finally { bitmap.close() }
}

export async function readWatermark(value: string) {
  const match = value.length <= 21858 && /^([1-9]\d{0,3})x([1-9]\d{0,3}):([A-Za-z0-9+/]+={0,2})$/.exec(value)
  if (!match) throw failure()
  const width = Number(match[1]), height = Number(match[2])
  const binary = atob(match[3])
  if (width > maxSide || height > maxSide || binary.length > maxBytes || btoa(binary) !== match[3]) throw failure()
  const bytes = Uint8Array.from(binary, c => c.charCodeAt(0))
  const reader = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('deflate')).getReader()
  const pixels = new Uint8ClampedArray(width * height * 4)
  let written = 0
  for (;;) {
    const chunk = await reader.read()
    if (chunk.done) break
    if (written + chunk.value.length > pixels.length) {
      await reader.cancel()
      throw failure()
    }
    pixels.set(chunk.value, written)
    written += chunk.value.length
  }
  if (written !== pixels.length) throw failure()
  return { width, height, pixels }
}
