import { describe, expect, it } from 'vitest'
import { formatCount } from './counts'

describe('localized counts', () => {
  it('distinguishes one session, one desktop and one point in English', () => {
    expect(formatCount('en', 1, 'session')).toBe('1 browser session')
    expect(formatCount('en', 1, 'desktop')).toBe('1 desktop')
    expect(formatCount('en', 0, 'request')).toBe('0 requests')
    expect(formatCount('en', 1, 'point')).toBe('1 point')
    expect(formatCount('en', 21, 'point')).toBe('21 points')
  })
  it('handles Polish teens, compound numbers and noun phrases', () => {
    expect([0,1,3,12,21,24,112].map(n => formatCount('pl', n, 'request'))).toEqual([
      '0 próśb', '1 prośba', '3 prośby', '12 próśb', '21 próśb', '24 prośby', '112 próśb',
    ])
    expect(formatCount('pl', 1, 'activeLink')).toBe('1 aktywny')
    expect(formatCount('pl', 2, 'activeLink')).toBe('2 aktywne')
    expect(formatCount('pl', 5, 'activeLink')).toBe('5 aktywnych')
    expect(formatCount('pl', 2, 'session')).toBe('2 sesje przeglądarki')
    expect(formatCount('pl', 22, 'point')).toBe('22 punkty')
  })
})
