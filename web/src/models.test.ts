import { describe, expect, it } from 'vitest'
import { example, icons, isLive, kinds, modules, newId, permitsDraft, type Kind, selectable, validScope, type RequestSummary } from './models'

describe('catalog and client restrictions', () => {
  it('ignores retired capabilities and rejects invalid grants', () => {
    const stale = ['message', 'random', 'points'] as unknown as Kind[]
    expect(selectable([])).toEqual([])
    expect(selectable(stale)).toEqual(['message'])
    expect(validScope(stale)).toBe(false)
    expect(validScope(['message','message'])).toBe(false)
    expect(validScope(['message','reaction'])).toBe(true)
  })

  it('keeps only drafts whose entire selection is still permitted', () => {
    expect(permitsDraft(example('reaction', 'pl'), ['message'])).toBe(false)
    expect(permitsDraft(example('message', 'pl'), ['message'])).toBe(true)
  })

  it('offers typed defaults for both languages without mutating the shared definition', () => {
    expect(kinds).toHaveLength(11)
    for (const kind of kinds) {
      expect(icons[kind]).toBeTruthy()
      for (const locale of ['en', 'pl'] as const) {
        const sample = example(kind, locale)
        const schema = modules[kind]
        expect(Object.keys(sample.config).sort()).toEqual(Object.keys(schema.fields).filter(k => !schema.fields[k].optional).sort())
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
