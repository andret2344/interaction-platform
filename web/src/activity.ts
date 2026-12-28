import events from '../../contracts/activity-events.v1.json'
import type { Locale } from './models'

export function eventLabel(event: string, language: Locale) {
  if (Object.hasOwn(events, event)) return events[event as keyof typeof events][language]
  return language === 'pl' ? 'Aktywność na koncie' : 'Account activity'
}
