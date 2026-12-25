import { describe, expect, it } from 'vitest'
import { template } from './graph'
import { inFile, onCanvas, preferVertical } from './layout'

describe('flow layout', () => {
  it('chooses a legible direction for the available canvas and preserves short rows', () => {
    const quiz = template('quiz', 'en').nodes
    expect(preferVertical(quiz,730,590)).toBe(true)
    expect(preferVertical(quiz,336,490)).toBe(true)
    expect(preferVertical(quiz,1320,565)).toBe(false)
    expect(preferVertical(template('blank','en').nodes,730,590)).toBe(false)
    expect(preferVertical([{ x:0,y:-800 },{ x:0,y:800 }],600,580)).toBe(false)
  })
  it('round-trips saved positions in either view and clips deliberate moves', () => {
    for (const vertical of [true,false]) {
      for (const { x,y } of [...template('quiz','pl').nodes, { x:-875,y:10000 }]) {
        expect(inFile(onCanvas({ x,y },vertical),vertical)).toEqual({ x,y })
      }
    }
    expect(inFile({ x:-100000, y:9000 },true)).toEqual({ x:10000,y:-10000 })
  })
})
