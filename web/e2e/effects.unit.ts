import { describe, expect, it } from 'vitest'
import cases from '../../tests/effect-inputs.json'
import { encodePixels, rasterSize, readWatermark, validDestination } from '../src/effects'
import { example, modules } from '../src/models'

describe('effect input', () => {
  it('accepts only narrow HTTPS destinations and starts external actions blank', () => {
    for (const url of cases.allowedUrls) expect(validDestination(url)).toBe(true)
    for (const url of cases.rejectedUrls) expect(validDestination(url), url).toBe(false)
    expect(validDestination('https://example.org/' + 'a'.repeat(500))).toBe(false)
    expect(example('open_tab','en').config.url).toBe('')
    expect(example('image_overlay','pl').config.image).toBe('')
  })

  it('shares the bounded raw image format and rejects malformed payloads', async () => {
    const sample = await readWatermark(String(modules.image_overlay.examples.en.image))
    expect([sample.width,sample.height]).toEqual([8,6])
    expect(sample.pixels).toHaveLength(8*6*4)
    const data = await encodePixels(8,6,sample.pixels)
    expect(await readWatermark(data!)).toEqual(sample)
    for (const rejected of cases.rejectedImages) await expect(readWatermark(rejected)).rejects.toThrow()
    await expect(encodePixels(1025,1,new Uint8ClampedArray(4100))).rejects.toThrow()
    const noisy = crypto.getRandomValues(new Uint8ClampedArray(65536))
    expect(await encodePixels(128,128,noisy)).toBeNull()
  })

  it('accepts bounded local PNG and JPEG frames, never URL, SVG or oversized input', () => {
    const png = new DataView(new ArrayBuffer(60))
    png.setUint32(0,0x89504e47)
    png.setUint32(4,0x0d0a1a0a)
    png.setUint32(8,13)
    png.setUint32(12,0x49484452)
    png.setUint32(16,2048)
    png.setUint32(20,2048)
    png.setUint32(37,0x49444154)
    expect(rasterSize(png)).toEqual([2048,2048])
    png.setUint32(20,16384)
    expect(() => rasterSize(png)).toThrow()
    png.setUint32(20,2048)
    png.setUint32(37,0x6163544c)
    expect(() => rasterSize(png)).toThrow()
    const jpeg = new Uint8Array([255,216,255,192,0,17,8,0,5,0,6,3])
    expect(rasterSize(new DataView(jpeg.buffer))).toEqual([6,5])
    expect(() => rasterSize(new DataView(new TextEncoder().encode('<svg>example</svg>').buffer))).toThrow()
  })
})
