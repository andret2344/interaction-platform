import { computed, ref, watchEffect } from 'vue'
import { formatCount, type CountUnit } from './counts'
import { preferences } from './storage'
import type { Accent, Availability, Locale, RequestSummary } from './models'

export const brand = 'Yours Remotely'
// Use public section names only. Browser history and tab previews may persist them.
export function usePageTitle(section: () => string | undefined) {
  watchEffect(() => {
    const title = section()
    document.title = title ? title + ' · ' + brand : brand
  })
}

const chosen = preferences.get('yr.language')
export const language = ref<Locale>(chosen === 'pl' || (!chosen && navigator.language.startsWith('pl')) ? 'pl' : 'en')
const savedTheme = preferences.get('yr.theme')
export const theme = ref<'system' | 'light' | 'dark'>(savedTheme === 'light' || savedTheme === 'dark' ? savedTheme : 'system')
const media = globalThis.matchMedia?.('(prefers-color-scheme: dark)')
const systemDark = ref(media?.matches ?? false)
media?.addEventListener('change', event => { systemDark.value = event.matches })
export const dark = computed({
  get: () => theme.value === 'system' ? systemDark.value : theme.value === 'dark',
  set: (value: boolean) => { theme.value = value ? 'dark' : 'light' },
})
export const accent = ref<Accent>(['ocean', 'forest'].includes(preferences.get('yr.accent') ?? '')
  ? preferences.get('yr.accent') as Accent : 'violet')

watchEffect(() => {
  document.documentElement.lang = language.value
  document.documentElement.dataset.theme = dark.value ? 'dark' : 'light'
  document.documentElement.dataset.accent = accent.value
  preferences.set('yr.language', language.value)
  preferences.set('yr.theme', theme.value)
  preferences.set('yr.accent', accent.value)
})

export const t = (en: string, pl: string) => language.value === 'pl' ? pl : en
export const availability = (state: Availability) => ({
  online: 'Online', away: t('Away','Zaraz wracam'), dnd: t('Do not disturb','Nie przeszkadzać'), offline: 'Offline',
})[state]
export const count = (amount: number, unit: CountUnit) => formatCount(language.value, amount, unit)
export const date = (seconds: number, full = false) => new Date(seconds * 1000).toLocaleString(language.value, {
  day: 'numeric', month: 'short', year: full ? 'numeric' : undefined, hour: '2-digit', minute: '2-digit',
})
export const duration = (seconds: number) => seconds >= 60 && seconds % 60 === 0 ? seconds / 60 + ' min' : seconds + ' s'
export const statusLabel = (status: RequestSummary['status']) => ({
  requested: t('Delivering', 'Dostarczanie'), accepted: t('Received', 'Odebrano'),
  executing: t('In progress', 'W toku'), completed: t('Completed', 'Ukończono'),
  cancelled: t('Cancelled', 'Anulowano'), rejected: t('Blocked', 'Zablokowano'), expired: t('Expired', 'Wygasło'),
})[status]

export function reasonLabel(reason: string | null) {
  if (!reason) return ''
  switch (reason) {
    case 'local_policy': return t('Blocked by the receiving device.', 'Zablokowano na urządzeniu odbiorcy.')
    case 'dismissed': return t('The recipient closed the interaction.', 'Odbiorca zamknął interakcję.')
    case 'withdrawn': return t('The request was withdrawn.', 'Prośba została wycofana.')
    case 'guest_left': return t('The guest left the session.', 'Gość opuścił sesję.')
    case 'guest_removed': return t('The owner ended this guest session.', 'Właściciel zakończył tę sesję gościa.')
    case 'link_narrowed': return t('The link no longer allows this request.', 'Link nie pozwala już na tę prośbę.')
    case 'link_moved': return t('This link now opens a different computer.', 'Ten link prowadzi teraz do innego komputera.')
    case 'link_disabled': return t('The link was disabled.', 'Link został wyłączony.')
    case 'link_revoked': return t('Access through the link was revoked.', 'Cofnięto dostęp przez link.')
    case 'link_expired': return t('The link expired.', 'Link wygasł.')
    case 'suspend_links':
    case 'link_suspended': return t('Guest access was suspended.', 'Wstrzymano dostęp dla gości.')
    case 'emergency_stop': return t('Emergency stop ended the request.', 'Zatrzymanie awaryjne zakończyło prośbę.')
    case 'pause':
    case 'paused': return t('Interactions were paused.', 'Interakcje zostały wstrzymane.')
    case 'connection_ended': return t('The connection between the accounts ended.', 'Zakończono znajomość.')
    case 'device_updated': return t('Desktop permissions changed.', 'Zmieniono uprawnienia komputera.')
    case 'device_revoked': return t('The desktop was removed.', 'Usunięto komputer.')
    case 'session_revoked': return t('The sender’s session ended.', 'Sesja nadawcy się zakończyła.')
    case 'reconnected': return t('The desktop reconnected. Interrupted requests stay closed.', 'Komputer połączył się ponownie. Przerwane prośby pozostają zamknięte.')
    case 'disconnected':
    case 'device_unavailable': return t('The desktop went offline.', 'Komputer utracił połączenie.')
    case 'service_restored': return t('The service was restored from a backup. Interrupted requests stay closed.',
      'Usługę przywrócono z kopii zapasowej. Przerwane prośby pozostaną zamknięte.')
    case 'deadline':
    case 'expired': return t('The time limit was reached.', 'Upłynął wyznaczony czas.')
    case 'permission_expired': return t('The permission expired.', 'Uprawnienie wygasło.')
    case 'permission_revoked':
    case 'permission_denied': return t('The required permission is no longer available.', 'Wymagane uprawnienie nie jest już dostępne.')
    case 'rewards_disabled': return t('The recipient turned off rewards.', 'Odbiorca wyłączył nagrody.')
    case 'flow_ended': return t('The flow ended.', 'Scenariusz się zakończył.')
    default: return t('The request could not continue.', 'Nie można było kontynuować prośby.')
  }
}

export function errorText(code: string): string {
  const errors: Record<string, [string, string]> = {
    invalid_input: ['Check the highlighted values and try again.', 'Sprawdź wprowadzone dane i spróbuj ponownie.'],
    desktop_required: ['A desktop permission changed. Reopen this form. Only the desktop can add types.', 'Zmieniono uprawnienia komputera. Otwórz formularz ponownie. Typy możesz dodać tylko na komputerze.'],
    device_name_taken: ['Another computer already uses that name. Choose a different one.', 'Inny komputer ma już taką nazwę. Wybierz inną.'],
    devices_changed: ['The computer list changed. Review it again.', 'Lista komputerów się zmieniła. Sprawdź ją ponownie.'],
    safety_changed: ['Safety settings changed. Review the current permissions and try again.', 'Ustawienia bezpieczeństwa się zmieniły. Sprawdź aktualne uprawnienia i spróbuj ponownie.'],
    session_changed: ['Another tab switched accounts. Sign in again.', 'Konto zmieniono w innej karcie. Zaloguj się ponownie.'],
    invalid_snapshot: ['This session could not be verified. Reconnect before sending.', 'Nie udało się potwierdzić sesji. Połącz się ponownie przed wysłaniem prośby.'],
    same_password: ['Choose a different new password.', 'Wybierz inne nowe hasło.'],
    invalid_code: ['Check the code or request a new one.', 'Sprawdź kod lub poproś o nowy.'],
    invalid_credentials: ['Check your handle and password.', 'Sprawdź nazwę użytkownika i hasło.'],
    unauthorized: ['Your session has ended. Sign in again.', 'Sesja się zakończyła. Zaloguj się ponownie.'],
    contact_unavailable: ['That account is unavailable. Check the handle.', 'To konto jest niedostępne. Sprawdź nazwę.'],
    connection_limit: ['Connection limit reached. Review your invitations.', 'Osiągnięto limit znajomości. Sprawdź zaproszenia.'],
    group_changed: ['The group has changed. Check the recipients and try again.', 'Skład grupy się zmienił. Sprawdź odbiorców i spróbuj ponownie.'],
    preset_changed: ['This preset changed. Close it and review the current version.', 'Zestaw uległ zmianie. Zamknij edytor i sprawdź aktualną wersję.'],
    preset_limit: ['Remove a preset before adding another.', 'Usuń zestaw, aby dodać kolejny.'],
    group_limit: ['You’ve reached the group limit.', 'Osiągnięto limit grup.'],
    group_full: ['This group is full.', 'W tej grupie nie ma już miejsca.'],
    own_invitation: ['You created this invitation.', 'To Twoje własne zaproszenie.'],
    link_invalid: ['This link is invalid.', 'Ten link jest nieprawidłowy.'],
    link_limit: ['Revoke an old link before creating another.', 'Unieważnij stary link przed utworzeniem kolejnego.'],
    state_changed: ['That request has already changed.', 'Stan tej prośby już się zmienił.'],
    rewards_disabled: ['Turn on rewards in Settings first.', 'Najpierw włącz nagrody w ustawieniach.'],
    reward_changed: ['The reward changed. Reopen it to review the latest terms.', 'Warunki nagrody zmieniły się. Otwórz ją ponownie, aby sprawdzić szczegóły.'],
    insufficient_points: ['You need more points for this reward.', 'Potrzebujesz więcej punktów na tę nagrodę.'],
    already_claimed: ['You already claimed this achievement.', 'To osiągnięcie już zostało odebrane.'],
    reward_limit: ['You already have 100 reward definitions.', 'Masz już 100 zdefiniowanych nagród.'],
    invalid_node: ['Check the node types and required fields.', 'Sprawdź typy węzłów i wymagane pola.'],
    duplicate_node: ['Each node needs its own ID.', 'Każdy węzeł wymaga własnego identyfikatora.'],
    invalid_trigger: ['Use exactly one start trigger.', 'Użyj dokładnie jednego wyzwalacza startowego.'],
    action_limit: ['Include 1–12 interaction actions.', 'Użyj od 1 do 12 akcji interakcji.'],
    unreachable_node: ['Connect every node to a path from the start.', 'Połącz każdy węzeł ze ścieżką od początku.'],
    flow_too_long: ['The longest path must fit within two hours.', 'Najdłuższa ścieżka musi się zmieścić w dwóch godzinach.'],
    invalid_branch: ['Use two different branches after a compatible quiz or decision. Check the option number.', 'Użyj dwóch różnych gałęzi po odpowiednim quizie lub wyborze. Sprawdź numer opcji.'],
    cycle: ['A flow cannot loop back to an earlier step.', 'Scenariusz nie może wracać do wcześniejszego kroku.'],
    missing_node: ['An output points to a missing step.', 'Wyjście prowadzi do brakującego kroku.'],
    flow_limit: ['You already have 40 flows.', 'Masz już 40 scenariuszy.'],
    flow_changed: ['The saved flow changed. Reopen it before running or editing.', 'Zapisany scenariusz zmienił się. Otwórz go ponownie przed uruchomieniem lub edycją.'],
    active_flow: ['Stop all runs of this flow before deleting it.', 'Zatrzymaj wszystkie uruchomienia przed usunięciem scenariusza.'],
    invalid_file: ['Choose a valid v1 flow JSON file.', 'Wybierz prawidłowy plik JSON scenariusza w wersji 1.'],
    too_large: ['This definition is too large.', 'Ta definicja jest zbyt duża.'],
    unknown_field: ['Remove unsupported fields and try again.', 'Usuń nieobsługiwane pola i spróbuj ponownie.'],
    conflict: ['That entry already exists.', 'Taki wpis już istnieje.'],
    forbidden: ['You don’t have access to this action.', 'Nie masz dostępu do tej operacji.'],
    random_pool_required: ['For Surprise, also allow two of Message, Sound, Overlay and Reaction.', 'Dla niespodzianki wybierz też co najmniej dwie opcje spośród wiadomości, dźwięku, nakładki i reakcji.'],
    permission_denied: ['Permission is missing or has changed.', 'Brakuje uprawnień lub zostały zmienione.'],
    permission_expired: ['This permission has expired.', 'Uprawnienie wygasło.'],
    invalid_link: ['This link is incomplete or invalid. Ask for a new link.', 'Ten link jest niepełny lub nieprawidłowy. Poproś o nowy.'],
    link_used: ['This link has reached its usage limit.', 'Wyczerpano limit użyć linku.'],
    link_revoked: ['The owner ended access. This session is closed.', 'Właściciel cofnął dostęp. Sesja została zamknięta.'],
    link_expired: ['This link or guest session has expired.', 'Link lub sesja gościa wygasły.'],
    link_suspended: ['The owner has paused access.', 'Właściciel wstrzymał dostęp.'],
    guest_limit: ['All guest places are taken. Try again later.', 'Wszystkie miejsca są zajęte. Spróbuj później.'],
    invalid_pin: ['Incorrect PIN. Check with the person who shared the link.', 'Nieprawidłowy PIN. Skontaktuj się z osobą, która wysłała link.'],
    rate_limited: ['Too many attempts. Please wait before trying again.', 'Zbyt wiele prób. Odczekaj przed kolejną próbą.'],
    busy: ['The receiver is busy. Wait until an interaction ends.', 'Odbiorca jest zajęty. Poczekaj na zakończenie interakcji.'],
    device_unavailable: ['The receiving desktop is offline.', 'Komputer odbiorcy jest offline.'],
    duplicate_request: ['This request was already received.', 'To żądanie zostało już odebrane.'],
    paused: ['Interactions are paused.', 'Interakcje są wstrzymane.'],
    not_found: ['This item is unavailable.', 'Ten element jest niedostępny.'],
    offline: ['Check your internet connection and try again.', 'Sprawdź połączenie z internetem i spróbuj ponownie.'],
    insecure: ['Open this panel over a secure connection.', 'Otwórz panel przez bezpieczne połączenie.'],
    clipboard: ['Copy the selected text manually.', 'Skopiuj zaznaczony tekst ręcznie.'],
  }
  return errors[code] ? t(...errors[code]) :
    t('Unable to complete that action right now. Please try again.', 'Nie udało się teraz wykonać tej czynności. Spróbuj ponownie.')
}

export const optionLabel = (key: string) => ({
  heart: t('Heart', 'Serce'), star: t('Star', 'Gwiazda'), clap: t('Applause', 'Oklaski'),
  sparkles: t('Sparkles', 'Iskry'), chime: t('Chime', 'Dzwonki'), pop: t('Pop', 'Pyknięcie'),
  bell: t('Bell', 'Dzwonek'), mint: t('Mint', 'Mięta'), sky: t('Sky', 'Niebo'), sunset: t('Sunset', 'Zachód słońca'),
} as Record<string, string>)[key] ?? key
