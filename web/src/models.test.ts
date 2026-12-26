import { describe, expect, it } from 'vitest'
import { example, icons, isLive, kinds, modules, newId, permitsDraft, poolOptions, selectable, validScope, type RequestSummary } from './models'

describe('catalog and client restrictions', () => {
  it('starts empty and intersects random and reward choices', () => {
    expect(selectable([], false)).toEqual([])
    expect(selectable(['message', 'random', 'points'], false)).toEqual(['message'])
    expect(selectable(['message', 'random', 'points'], true)).toEqual(['message','points'])
    expect(validScope(['message', 'random'])).toBe(false)
    expect(validScope(['message', 'random', 'reaction'])).toBe(true)
    expect(example('random', 'pl', ['message', 'reaction', 'random']).config.pool).toEqual(['reaction', 'message'])
    expect(example('random', 'en').config.pool).toEqual(poolOptions)
  })

  it('keeps only drafts whose entire selection is still permitted', () => {
    const surprise = example('random', 'en', ['reaction', 'message', 'random'])
    expect(permitsDraft(surprise, ['reaction', 'message', 'random', 'sound'])).toBe(true)
    expect(permitsDraft(surprise, ['sound', 'message', 'random'])).toBe(false)
    expect(permitsDraft(surprise, ['reaction', 'message'])).toBe(false)
    expect(permitsDraft(example('reaction', 'pl'), ['message'])).toBe(false)
    expect(permitsDraft(example('message', 'pl'), ['message'])).toBe(true)
  })

  it('offers typed defaults for both languages without mutating the shared definition', () => {
    expect(kinds).toHaveLength(13)
    for (const kind of kinds) {
      expect(icons[kind]).toBeTruthy()
      for (const locale of ['en', 'pl'] as const) {
        const sample = example(kind, locale)
        const schema = modules[kind]
        expect(Object.keys(sample.config).sort()).toEqual(Object.keys(schema.fields).sort())
        expect(sample.duration).toBeGreaterThanOrEqual(schema.duration.min)
        expect(sample.duration).toBeLessThanOrEqual(schema.duration.max)
        expect(schema.title[locale]).toBeTruthy()
        expect(schema.description[locale]).toBeTruthy()
        expect(sample.config).not.toBe(schema.examples[locale])
      }
    }
  })

  it('distinguishes live requests from final outcomes and creates distinct request IDs', () => {
    const status = ['requested', 'accepted', 'executing', 'completed', 'rejected', 'cancelled', 'expired']
    expect(status.filter(s => isLive({ status: s } as RequestSummary))).toEqual(status.slice(0, 3))
    expect(newId()).toMatch(/^[a-f0-9]{32}$/)
    expect(newId()).not.toBe(newId())
  })
})
