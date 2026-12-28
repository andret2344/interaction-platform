<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { api, ApiError, useClock, useTask } from '../api'
import { date, errorText, t } from '../localization'
import { member, notify, refresh, reset } from '../state'
import Modal from './Modal.vue'

const emit = defineEmits<{ close: [] }>()
const router = useRouter()
const { busy, error, run } = useTask()
const current = ref('')
const next = ref('')
const again = ref('')
const now = useClock()
const desktops = computed(() => member.value?.devices.filter(d => d.expiresAt > now.value) ?? [])
const keep = ref(false)
// A live profile refresh must never extend an earlier choice to a new device.
watch(() => JSON.stringify(desktops.value.map(d => [d.id, d.label])), () => {
  if (!keep.value || busy.value) return
  keep.value = false
  error.value = errorText('devices_changed')
}, { flush: 'sync' })

function clear() {
  current.value = next.value = again.value = ''
}
function close() {
  if (busy.value) return
  clear()
  emit('close')
}
function submit() {
  if (next.value !== again.value) {
    error.value = t('The new passwords do not match.', 'Nowe hasła nie są takie same.')
    return
  }
  void run(async () => {
    try {
      await api('/me/password', 'PATCH', {
        password: current.value, newPassword: next.value,
        ...(keep.value ? { keepDesktops: true, expectedDeviceIds: desktops.value.map(d => d.id) } : {}),
      })
    } catch (e) {
      current.value = ''
      keep.value = false
      if (e instanceof ApiError && e.code === 'devices_changed') await refresh()
      if (e instanceof ApiError && e.code === 'invalid_credentials') {
        error.value = t('The current password is incorrect.', 'Obecne hasło jest nieprawidłowe.')
        return
      }
      throw e
    }
    clear()
    reset()
    await router.replace('/login')
    notify(t('Password changed. Sign in with your new password.', 'Hasło zmienione. Zaloguj się nowym hasłem.'))
  })
}
</script>

<template>
  <Modal :title="t('Change password', 'Zmień hasło')" @close="close">
    <form class="form-stack" @submit.prevent="submit">
      <p>{{ t('All browsers will sign out. By default, all computers also sign out, interactions stop and your grants, Open Links and invitations are revoked.',
        'Wylogujesz się ze wszystkich przeglądarek. Domyślnie wylogujemy też wszystkie komputery, zatrzymamy interakcje i cofniemy Twoje uprawnienia, otwarte linki oraz zaproszenia.') }}</p>
      <input type="text" name="username" autocomplete="username" :value="member?.handle" hidden />
      <label class="field">{{ t('Current password', 'Obecne hasło') }}
        <input v-model="current" type="password" name="current-password" maxlength="128" autocomplete="current-password" required />
      </label>
      <label class="field">{{ t('New password', 'Nowe hasło') }}
        <input v-model="next" type="password" name="new-password" minlength="12" maxlength="128" autocomplete="new-password" required
          :placeholder="t('At least 12 characters', 'Co najmniej 12 znaków')" />
      </label>
      <label class="field">{{ t('Confirm new password', 'Powtórz nowe hasło') }}
        <input v-model="again" type="password" name="confirm-password" minlength="12" maxlength="128" autocomplete="new-password" required />
      </label>
      <div class="stack">
        <label class="checkbox"><input v-model="keep" type="checkbox" :disabled="busy" aria-describedby="keep-warning" />
          {{ t('Keep computers signed in and preserve sharing', 'Pozostaw komputery zalogowane i zachowaj udostępnienia') }}
        </label>
        <p id="keep-warning" :class="{ warning: keep }">{{ t(
          'Each computer you keep retains full account access, even if it is offline now. Leave this unchecked if anyone else may know your password.',
          'Każdy pozostawiony komputer zachowa pełny dostęp do konta, nawet jeśli jest teraz offline. Jeśli ktoś mógł poznać Twoje hasło, pozostaw to pole puste.') }}</p>
        <template v-if="desktops.length">
          <strong>{{ t('Computers that would keep access', 'Komputery, które zachowałyby dostęp') }}</strong>
          <ul>
            <li v-for="d in desktops" :key="d.id"><bdi>{{ d.label }}</bdi> · {{ t('Added', 'Dodano') }} {{ date(d.createdAt, true) }}</li>
          </ul>
        </template>
        <small v-else>{{ t('No signed-in computers.', 'Brak zalogowanych komputerów.') }}</small>
      </div>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="modal-actions">
        <button type="button" class="outline" :disabled="busy" @click="close">{{ t('Cancel', 'Anuluj') }}</button>
        <button class="primary" :disabled="busy">{{ t('Change and sign out', 'Zmień i wyloguj') }}</button>
      </div>
    </form>
  </Modal>
</template>
