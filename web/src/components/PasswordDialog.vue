<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, ApiError, useTask } from '../api'
import { t } from '../localization'
import { member, notify, reset } from '../state'
import Modal from './Modal.vue'

const emit = defineEmits<{ close: [] }>()
const router = useRouter()
const { busy, error, run } = useTask()
const current = ref('')
const next = ref('')
const again = ref('')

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
      await api('/me/password', 'PATCH', { password: current.value, newPassword: next.value })
    } catch (e) {
      current.value = ''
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
      <p>{{ t('This signs you out of every browser, including this one. Your desktops and Open Links keep their current access.',
        'Wylogujesz się ze wszystkich przeglądarek, także z tej. Uprawnienia komputerów i linków pozostaną bez zmian.') }}</p>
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
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="modal-actions">
        <button type="button" class="outline" :disabled="busy" @click="close">{{ t('Cancel', 'Anuluj') }}</button>
        <button class="primary" :disabled="busy">{{ t('Change and sign out', 'Zmień i wyloguj') }}</button>
      </div>
    </form>
  </Modal>
</template>
