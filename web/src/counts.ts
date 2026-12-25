import type { Locale } from './models'

// Integer phrases use English one/other and Polish one/few/many. Keep each noun with its modifiers.
const nouns = {
  session: ['browser session', 'browser sessions', 'sesja przeglądarki', 'sesje przeglądarki', 'sesji przeglądarki'],
  desktop: ['desktop', 'desktops', 'komputer', 'komputery', 'komputerów'],
  activeLink: ['active', 'active', 'aktywny', 'aktywne', 'aktywnych'],
  guest: ['guest', 'guests', 'gość', 'goście', 'gości'],
  request: ['request', 'requests', 'prośba', 'prośby', 'próśb'],
  node: ['node', 'nodes', 'węzeł', 'węzły', 'węzłów'],
  step: ['step', 'steps', 'krok', 'kroki', 'kroków'],
  point: ['point', 'points', 'punkt', 'punkty', 'punktów'],
} as const satisfies Record<string, readonly [string,string,string,string,string]>
export type CountUnit = keyof typeof nouns

const rules = { en: new Intl.PluralRules('en'), pl: new Intl.PluralRules('pl') }
export function formatCount(locale: Locale, amount: number, unit: CountUnit) {
  const form = rules[locale].select(amount)
  const index = locale === 'en' ? (form === 'one' ? 0 : 1)
    : form === 'one' ? 2 : form === 'few' ? 3 : 4
  return amount + ' ' + nouns[unit][index]
}
