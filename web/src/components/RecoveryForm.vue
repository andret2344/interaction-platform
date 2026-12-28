<script setup lang="ts">
import { ref } from 'vue'
import { api, useTask } from '../api'
import { t } from '../localization'
import { notify } from '../state'

const emit = defineEmits<{ close: [] }>()
const { busy, error, run } = useTask()
const email = ref('')
const code = ref('')
const password = ref('')
const requested = ref(false)

function recover() {
  void run(async () => {
    if (!requested.value) {
      await api('/auth/recover', 'POST', { email: email.value })
      requested.value = true
      return
    }
    await api('/auth/reset', 'POST', { email: email.value, code: code.value, newPassword: password.value })
    code.value = password.value = email.value = ''
    notify(t('Password updated. Sign in with your new password.', 'Hasło zmienione. Zaloguj się nowym hasłem.'))
    emit('close')
  })
}
</script>
<template>
  <form @submit.prevent="recover">
    <p class="lead" role="status">{{ requested
      ? t('If this address is verified, check your email for a 20-character code. It lasts up to 15 minutes. A repeat request keeps the same code and expiry.',
        'Jeśli adres jest potwierdzony, sprawdź pocztę. Kod ma 20 znaków i jest ważny do 15 minut. Ponowna prośba nie zmienia kodu ani terminu ważności.')
      : t('Enter the recovery address you verified in your account.', 'Podaj adres e-mail potwierdzony na Twoim koncie.') }}</p>
    <label class="field">{{ t('Email address', 'Adres e-mail') }}
      <input v-model.trim="email" type="email" autocomplete="email" required maxlength="254" :readonly="requested || busy" />
    </label>
    <template v-if="requested">
      <label class="field">{{ t('Recovery code', 'Kod odzyskiwania') }}
        <input v-model.trim="code" autocomplete="one-time-code" spellcheck="false" maxlength="20" required pattern="[0-9A-Fa-f]{20}" />
      </label>
      <label class="field">{{ t('New password', 'Nowe hasło') }}
        <input v-model="password" type="password" autocomplete="new-password" required minlength="12" maxlength="128"
          :placeholder="t('At least 12 characters', 'Co najmniej 12 znaków')" />
      </label>
      <p class="warning">{{ t('Resetting your password signs out all devices and cancels existing access and links.',
        'Zmiana hasła wyloguje wszystkie urządzenia oraz cofnie dostęp i linki.') }}</p>
    </template>
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <button class="primary large" :disabled="busy">{{ requested ? t('Reset password', 'Zmień hasło') : t('Send recovery code', 'Wyślij kod') }}</button>
    <button v-if="requested" type="button" class="outline" :disabled="busy" @click="requested = false; error = code = password = ''">{{ t('Start again', 'Zacznij od nowa') }}</button>
    <button type="button" class="outline" :disabled="busy" @click="emit('close')">{{ t('Back to sign in', 'Wróć do logowania') }}</button>
  </form>
</template>
