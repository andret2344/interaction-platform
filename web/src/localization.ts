import { ref, watchEffect } from 'vue'
import type { Accent, Locale, RequestSummary } from './models'

export const brand = 'Interaction Platform'
const chosen = localStorage.getItem('ip.language')
export const language = ref<Locale>(chosen === 'pl' || (!chosen && navigator.language.startsWith('pl')) ? 'pl' : 'en')
export const dark = ref(localStorage.getItem('ip.theme') === 'dark')
export const accent = ref<Accent>(['ocean', 'forest'].includes(localStorage.getItem('ip.accent') ?? '')
  ? localStorage.getItem('ip.accent') as Accent : 'violet')

watchEffect(() => {
  document.documentElement.lang = language.value
  document.documentElement.dataset.theme = dark.value ? 'dark' : 'light'
  document.documentElement.dataset.accent = accent.value
  localStorage.setItem('ip.language', language.value)
  localStorage.setItem('ip.theme', dark.value ? 'dark' : 'light')
  localStorage.setItem('ip.accent', accent.value)
})

export const t = (en: string, pl: string) => language.value === 'pl' ? pl : en
export const date = (seconds: number, full = false) => new Date(seconds * 1000).toLocaleString(language.value, {
  day: 'numeric', month: 'short', year: full ? 'numeric' : undefined, hour: '2-digit', minute: '2-digit',
})
export const duration = (seconds: number) => seconds >= 60 && seconds % 60 === 0 ? seconds / 60 + ' min' : seconds + ' s'
export const statusLabel = (status: RequestSummary['status']) => ({
  requested: t('Awaiting approval', 'Czeka na zgodę'), accepted: t('Accepted', 'Przyjęto'),
  executing: t('In progress', 'W toku'), completed: t('Completed', 'Ukończono'),
  cancelled: t('Cancelled', 'Anulowano'), rejected: t('Declined', 'Odrzucono'), expired: t('Expired', 'Wygasło'),
})[status]

export function errorText(code: string): string {
  const errors: Record<string, [string, string]> = {
    invalid_input: ['Check the highlighted values and try again.', 'Sprawdź wprowadzone dane i spróbuj ponownie.'],
    invalid_credentials: ['Check your handle and password.', 'Sprawdź nazwę użytkownika i hasło.'],
    unauthorized: ['Your session has ended. Sign in again.', 'Sesja się zakończyła. Zaloguj się ponownie.'],
    contact_unavailable: ['That account is unavailable. Check the handle.', 'To konto jest niedostępne. Sprawdź nazwę.'],
    connection_limit: ['Connection limit reached. Review your invitations.', 'Osiągnięto limit znajomości. Sprawdź zaproszenia.'],
    group_changed: ['The group has changed. Check the recipients and try again.', 'Skład grupy się zmienił. Sprawdź odbiorców i spróbuj ponownie.'],
    group_limit: ['You already have 30 groups.', 'Masz już 30 grup.'],
    link_limit: ['Revoke an old link before creating another.', 'Unieważnij stary link przed utworzeniem kolejnego.'],
    state_changed: ['That request has already changed.', 'Stan tej prośby już się zmienił.'],
    rewards_disabled: ['Turn on rewards in Settings first.', 'Najpierw włącz nagrody w ustawieniach.'],
    reward_changed: ['The reward changed. Reopen it to review the latest terms.', 'Warunki nagrody zmieniły się. Otwórz ją ponownie, aby sprawdzić szczegóły.'],
    insufficient_points: ['You need more points for this reward.', 'Potrzebujesz więcej punktów na tę nagrodę.'],
    already_claimed: ['You already claimed this achievement.', 'To osiągnięcie już zostało odebrane.'],
    reward_limit: ['You already have 100 reward definitions.', 'Masz już 100 zdefiniowanych nagród.'],
    conflict: ['That entry already exists.', 'Taki wpis już istnieje.'],
    forbidden: ['You don’t have access to this action.', 'Nie masz dostępu do tej operacji.'],
    random_pool_required: ['For Surprise, also allow two of Message, Sound, Overlay and Reaction.', 'Dla niespodzianki wybierz też co najmniej dwie opcje spośród wiadomości, dźwięku, nakładki i reakcji.'],
    permission_denied: ['Permission is missing or has changed.', 'Brakuje uprawnień lub zostały zmienione.'],
    permission_expired: ['This permission has expired.', 'Uprawnienie wygasło.'],
    invalid_link: ['This link is incomplete or invalid. Ask for a new link.', 'Ten link jest niepełny lub nieprawidłowy. Poproś o nowy.'],
    link_used: ['This single-use link has already been used.', 'Ten jednorazowy link został już użyty.'],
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
