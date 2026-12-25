import { describe, expect, it } from 'vitest'
import { parseFlowFile } from './file'

const parse = (input: string) => parseFlowFile(new TextEncoder().encode(input).buffer)

describe('flow file decoding', () => {
  it('keeps independent properties, escaped text, non-ASCII and empty objects', () => {
    const node = { 'a:b':'a:b "quoted": \\":: 🚀', options:['Łyk wody',':'], config:{} }
    const original = { version:1, nodes:[node,node] }
    expect(parse(JSON.stringify(original, null, 2))).toEqual(original)
    expect(parse('{"\\u003a":"\\u003a"}')).toEqual({ ':':':' })
  })

  it('rejects repeated names and escaped aliases even if the resulting object looks valid', () => {
    for (const input of [
      '{"version":0,"version":1}',
      '{"version":0,"\\u0076ersion":1}',
      '{"nodes":[{"id":"a","\\u0069d":"b"}]}',
      '{"x":{"name":1},"x":{}}',
      '{"a:b":1,"a\\u003ab":2}',
    ]) expect(() => parse(input)).toThrow('Duplicate flow property')
  })

  it('rejects malformed UTF-8 before a replacement character can change the input', () => {
    expect(() => parseFlowFile(new Uint8Array([34, 0xff, 34]).buffer)).toThrow()
    expect(() => parse('{"nodes":')).toThrow()
  })
})
