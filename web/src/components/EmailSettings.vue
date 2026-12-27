<script setup lang="ts">
import { ref } from 'vue'
import { MailCheck } from '@lucide/vue'
import { api, useTask } from '../api'
import { useResource } from '../resources'
import { t } from '../localization'
import { notify } from '../state'
import LoadState from './LoadState.vue'

const { data, failure, reload } = useResource<{ verified: boolean, pending: boolean }>('/me/email')
const { busy, error, run } = useTask()
const editing = ref(false)
const email = ref('')
const code = ref('')
const password = ref('')
function toggle() {
  editing.value = !editing.value
  email.value = code.value = password.value = error.value = ''
}
function save() {
  void run(async () => {
    if (editing.value) {
      try { await api('/me/email', 'POST', { email: email.value, password: password.value }) }
      finally { password.value = '' }
      toggle()
    } else {
      await api('/me/email/verify', 'POST', { code: code.value })
      code.value = ''
      notify(t('Recovery email verified.', 'Adres do odzyskiwania konta potwierdzony.'))
    }
    await reload()
  })
}
</script>
<template>
  <section class="panel form-stack">
    <div class="inline"><MailCheck /><h2>{{ t('Recovery email', 'E-mail do odzyskiwania konta') }}</h2></div>
    <LoadState v-if="!data" :failure="failure" :loaded="false" @retry="reload" />
    <template v-else>
      <p v-if="data.verified" class="badge ok">{{ t('Email verified', 'Adres potwierdzony') }}</p>
      <p v-else-if="!data.pending">{{ t('Verify an email so you can get back in if you forget your password.', 'Potwierdź adres, aby odzyskać dostęp, gdy zapomnisz hasła.') }}</p>
      <form v-if="editing || data.pending" class="form-stack" @submit.prevent="save">
        <template v-if="editing">
          <label class="field">{{ t('Email address', 'Adres e-mail') }}<input v-model.trim="email" type="email" autocomplete="email" required maxlength="254" /></label>
          <label class="field">{{ t('Current password', 'Obecne hasło') }}<input v-model="password" type="password" required autocomplete="current-password" maxlength="128" /></label>
        </template>
        <template v-else>
          <p>{{ t('Check your email for a 16-character code. It expires in 15 minutes.', 'Sprawdź pocztę. Kod ma 16 znaków i jest ważny przez 15 minut.') }}</p>
          <label class="field">{{ t('Verification code', 'Kod weryfikacyjny') }}<input v-model.trim="code" autocomplete="one-time-code" spellcheck="false" maxlength="16" required pattern="[0-9A-Fa-f]{16}" /></label>
        </template>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button type="submit" class="primary" :disabled="busy">{{ editing ? t('Send code', 'Wyślij kod') : t('Verify email', 'Potwierdź adres') }}</button>
      </form>
      <div class="actions"><button class="outline compact" :disabled="busy" @click="toggle">{{ editing ? t('Cancel', 'Anuluj') :
        data.pending ? t('Change address or resend', 'Zmień adres lub wyślij ponownie') :
        data.verified ? t('Change email', 'Zmień adres') : t('Add email', 'Dodaj e-mail') }}</button></div>
    </template>
  </section>
</template>
