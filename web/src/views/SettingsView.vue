<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRouter } from 'vue-router'
import { BadgeCheck, Monitor, Moon, Palette, Plus, Sun, Trash2, UserRound } from '@lucide/vue'
import { api, ApiError, useTask, useClock } from '../api'
import { accent, availability, date, language, t, theme } from '../localization'
import { validScope, type Device, type Kind, type Profile, type Session } from '../models'
import { member, refresh, reset, notify } from '../state'
import Modal from '../components/Modal.vue'
import PasswordDialog from '../components/PasswordDialog.vue'
import PermissionPicker from '../components/PermissionPicker.vue'
import ScopeSummary from '../components/ScopeSummary.vue'
import DeviceGuide from '../components/DeviceGuide.vue'
import PresetSettings from '../components/PresetSettings.vue'
import EmailSettings from '../components/EmailSettings.vue'

const includesNotices = import.meta.env.PROD
const router = useRouter()
const now = useClock(10)
const fields = ref({ displayName: member.value!.displayName, locale: member.value!.locale })
// Only an explicit checkbox change can affect participation. Freeze the version at the time of that choice.
const rewardsChange = ref<{ rewardsEnabled: boolean, safetyRevision?: number }>()
const rewardsEnabled = computed({
  get: () => rewardsChange.value?.rewardsEnabled ?? member.value?.rewardsEnabled ?? false,
  set: (enabled: boolean) => {
    rewardsChange.value = enabled === member.value?.rewardsEnabled ? undefined
      : enabled ? { rewardsEnabled: true, safetyRevision: member.value!.safetyRevision } : { rewardsEnabled: false }
  },
})
const device = ref<Device>()
const available = ref<Kind[]>([])
const prompt = ref<'device' | 'session' | 'delete' | 'guide' | 'edit' | 'password' | 'logoutAll' | ''>('')
const session = ref<Session>()
const password = ref('')
const { busy, error, run } = useTask()
function close() {
  if (busy.value) return
  prompt.value = ''
  password.value = ''
  error.value = ''
}
function save() {
  void run(async () => {
    try {
      const profile = await api<Profile>('/me', 'PATCH', { ...fields.value, ...rewardsChange.value })
      if (profile.sessionId !== member.value?.sessionId) return
      language.value = profile.locale
      await refresh()
      rewardsChange.value = undefined
      notify(t('Profile saved.', 'Profil zapisany.'))
    } catch (e) {
      if (e instanceof ApiError && e.code === 'safety_changed') {
        rewardsChange.value = undefined
        await refresh()
      }
      throw e
    }
  })
}
function select(d: Device, edit: boolean) {
  available.value = [...d.permissions]
  device.value = { ...d, permissions: [...d.permissions] }
  prompt.value = edit ? 'edit' : 'device'
  error.value = ''
}
function confirm() {
  void run(async () => {
    if (prompt.value === 'logoutAll') {
      try { await api('/auth/logout-all', 'POST', { password: password.value }) }
      finally { password.value = '' }
      reset()
      await router.replace('/login')
      notify(t('Signed out everywhere.', 'Wylogowano ze wszystkich urządzeń.'))
      return
    }
    if (prompt.value === 'delete') {
      await api('/me', 'DELETE', { password: password.value })
      password.value = ''
      reset()
      await router.replace('/login')
      notify(t('Your account has been deleted.', 'Twoje konto zostało usunięte.'))
      return
    }
    if (prompt.value === 'session') await api('/sessions/' + session.value!.id, 'DELETE')
    if (prompt.value === 'device') await api('/devices/' + device.value!.id, 'DELETE')
    if (prompt.value === 'edit' && device.value)
      await api('/devices/' + device.value.id, 'PATCH', { label: device.value.label, permissions: device.value.permissions })
    prompt.value = ''
    await refresh()
    notify(t('Changes saved.', 'Zapisano zmiany.'))
  })
}
</script>
<template>
  <div v-if="member" class="page-stack">
    <h1>{{ t('Account settings', 'Ustawienia konta') }}</h1>
    <EmailSettings />
    <div class="card-grid">
      <form class="panel form-stack" @submit.prevent="save">
        <div class="inline"><UserRound /><h2>{{ t('Profile', 'Profil') }}</h2></div>
        <p>@{{ member.handle }}</p>
        <label class="field">{{ t('Display name', 'Wyświetlana nazwa') }}<input v-model.trim="fields.displayName" required maxlength="60" autocomplete="nickname" /></label>
        <label class="field">{{ t('Language', 'Język') }}
          <select v-model="fields.locale"><option value="en">English</option><option value="pl">Polski</option></select>
        </label>
        <label class="checkbox"><input v-model="rewardsEnabled" type="checkbox" :disabled="busy" />{{ t('Participate in points and rewards', 'Korzystaj z punktów i nagród') }}</label>
        <small v-if="member.rewardsEnabled && !rewardsEnabled" class="warning">{{ t('Opting out also removes points from existing grants and links.', 'Rezygnacja usuwa też punkty z istniejących uprawnień i linków.') }}</small>
        <p v-if="!prompt && error" class="error" role="alert">{{ error }}</p>
        <button type="submit" class="primary" :disabled="busy">{{ t('Save profile', 'Zapisz profil') }}</button>
      </form>
      <section class="panel form-stack">
        <div class="inline"><Palette /><h2>{{ t('Appearance', 'Wygląd') }}</h2></div>
        <p>{{ t('These preferences apply to this browser.', 'Te ustawienia działają w tej przeglądarce.') }}</p>
        <fieldset>
          <legend>{{ t('Theme', 'Motyw') }}</legend>
          <div class="segments">
            <button :aria-pressed="theme === 'system'" @click="theme = 'system'">{{ t('System', 'Systemowy') }}</button>
            <button :aria-pressed="theme === 'light'" @click="theme = 'light'"><Sun />{{ t('Light', 'Jasny') }}</button>
            <button :aria-pressed="theme === 'dark'" @click="theme = 'dark'"><Moon />{{ t('Dark', 'Ciemny') }}</button>
          </div>
        </fieldset>
        <fieldset>
          <legend>{{ t('Accent color', 'Kolor akcentu') }}</legend>
          <div class="actions">
            <button v-for="(label,key) in { violet: t('Violet','Fiolet'), ocean: t('Ocean','Ocean'), forest: t('Forest','Las') }" :key="key"
              class="outline" :aria-pressed="accent === key" @click="accent = key"><span :class="['swatch',key]"></span>{{ label }}<BadgeCheck v-if="accent === key" /></button>
          </div>
        </fieldset>
      </section>
    </div>
    <PresetSettings />
    <section class="panel">
      <div class="split toolbar">
        <h2>{{ t('Your desktops', 'Twoje komputery') }}</h2>
        <button class="tinted compact" @click="prompt = 'guide'"><Plus />{{ t('Connect desktop', 'Połącz komputer') }}</button>
      </div>
      <p v-if="!member.devices.length" class="empty">{{ t('No desktop is connected yet.', 'Nie połączono jeszcze komputera.') }}</p>
      <div v-for="d in member.devices" :key="d.id" class="split setting-row">
        <div class="stack">
          <div class="actions"><Monitor /><strong>{{ d.label }}</strong>
            <span class="badge" :class="{ ok: d.online && !d.stopped && d.availability !== 'dnd' }">{{ d.expiresAt <= now ? t('Expired','Wygasło') : availability(d.availability) }}</span>
          </div>
          <small v-if="d.stopped">{{ t('Stopped. Resume on this computer to receive interactions.',
            'Zatrzymano interakcje. Wznów je na tym komputerze, by znów je odbierać.') }}</small>
          <small v-if="d.linksBlocked">{{ t('Open Links suspended. Enable them on this computer.',
            'Otwarte linki są wstrzymane. Możesz je włączyć na tym komputerze.') }}</small>
          <small>{{ t('Expires', 'Wygasa') }} {{ date(d.expiresAt, true) }}</small>
          <ScopeSummary :permissions="d.permissions" />
        </div>
        <div class="actions">
          <button v-if="d.expiresAt > now" class="outline compact" @click="select(d,true)">{{ t('Edit', 'Edytuj') }}</button>
          <button class="danger compact" @click="select(d,false)">{{ t('Remove', 'Usuń') }}</button>
        </div>
      </div>
    </section>
    <section class="panel">
      <div class="split setting-row">
        <div class="stack">
          <h2>{{ t('Browser sessions', 'Sesje przeglądarki') }}</h2>
          <small>{{ t('Sessions last seven days. A new sign-in beyond 24 sessions ends the oldest one.',
            'Sesje trwają siedem dni. Powyżej 24 sesji nowe logowanie kończy najstarszą sesję.') }}</small>
        </div>
        <button class="outline compact" :disabled="busy" @click="prompt = 'password'; error = ''">{{ t('Change password', 'Zmień hasło') }}</button>
      </div>
      <div v-for="s in member.sessions" :key="s.id" class="split setting-row">
        <div class="stack">
          <strong>{{ s.label === 'Browser' ? t('Browser', 'Przeglądarka') : s.label }} #{{ s.id.slice(-6) }}</strong>
          <small>{{ date(s.createdAt, true) }} – {{ date(s.expiresAt, true) }}</small>
        </div>
        <span v-if="s.id === member.sessionId" class="badge ok">{{ t('Current session', 'Bieżąca sesja') }}</span>
        <button v-else class="outline compact" @click="prompt = 'session'; session = s; error = ''">{{ t('End session', 'Zakończ sesję') }}</button>
      </div>
      <button class="outline" @click="prompt = 'logoutAll'; error = ''">{{ t('Sign out everywhere', 'Wyloguj ze wszystkich urządzeń') }}</button>
    </section>
    <section class="panel split setting-row">
      <div class="stack"><h2>{{ t('Delete account', 'Usuń konto') }}</h2>
        <p>{{ t('Permanently remove your account, sessions, connections and data from the service.', 'Trwale usuń konto, sesje, znajomości i dane z serwisu.') }}</p>
      </div>
      <button class="danger" @click="prompt = 'delete'; error = ''"><Trash2 />{{ t('Delete account', 'Usuń konto') }}</button>
    </section>
    <small v-if="includesNotices">
      <a href="/third-party-notices.txt" download>{{ t('Download third-party notices (TXT)', 'Pobierz licencje użytych bibliotek i czcionek (TXT)') }}</a>
    </small>
    <Modal v-if="prompt === 'guide'" :title="t('Connect a desktop', 'Połącz komputer')" @close="close"><DeviceGuide /></Modal>
    <PasswordDialog v-else-if="prompt === 'password'" @close="close" />
    <Modal v-else-if="prompt === 'edit' && device" wide :title="t('Edit desktop', 'Edytuj komputer')" @close="close">
      <form class="form-stack" @submit.prevent="confirm">
        <label class="field">{{ t('Desktop name', 'Nazwa komputera') }}<input v-model.trim="device.label" required maxlength="60" /></label>
        <PermissionPicker v-if="available.length" v-model="device.permissions" :available="available" />
        <p class="warning">{{ t('Changing permissions ends active requests and flows. Unchecking a type removes it from existing links and friend permissions. To add types, open Permissions on the desktop.', 'Zmiana uprawnień kończy bieżące prośby i scenariusze. Odznaczone typy znikną z linków i uprawnień znajomych. Dodawaj typy w sekcji Uprawnienia na komputerze.') }}</p>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button class="primary" :disabled="busy || !validScope(device.permissions)">{{ t('Save desktop', 'Zapisz komputer') }}</button>
      </form>
    </Modal>
    <Modal v-else-if="prompt" :title="prompt === 'logoutAll' ? t('Sign out everywhere', 'Wyloguj ze wszystkich urządzeń') : t('Confirm removal', 'Potwierdź usunięcie')" @close="close">
      <form class="form-stack" @submit.prevent="confirm">
        <p v-if="prompt === 'session'">{{ t('End the browser session', 'Zakończyć sesję przeglądarki') }} #{{ session?.id.slice(-6) }}?</p>
        <p v-else-if="prompt === 'device'">{{ device?.label }} · {{ t('This removes the device, its Open Links and permissions. You will need to connect it again.', 'Usuniesz urządzenie, jego linki i uprawnienia. Konieczne będzie ponowne połączenie.') }}</p>
        <template v-else>
          <p v-if="prompt === 'logoutAll'" class="warning">{{ t('This stops interactions, signs out every browser and computer, and revokes existing links and permissions.', 'Zatrzymasz interakcje, wylogujesz wszystkie przeglądarki i komputery oraz cofniesz linki i uprawnienia.') }}</p>
          <p v-else class="warning">{{ t('This action is permanent. Enter your password to delete your account and personal data.', 'Tej operacji nie można cofnąć. Podaj hasło, aby usunąć konto i dane osobowe.') }}</p>
          <label class="field">{{ t('Password', 'Hasło') }}<input v-model="password" type="password" required autocomplete="current-password" maxlength="128" /></label>
        </template>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <div class="modal-actions">
          <button type="button" class="outline" @click="close">{{ t('Cancel','Anuluj') }}</button>
          <button class="danger-fill" :disabled="busy">{{ prompt === 'delete' ? t('Delete my account', 'Usuń moje konto') : t('Confirm', 'Potwierdź') }}</button>
        </div>
      </form>
    </Modal>
  </div>
</template>
