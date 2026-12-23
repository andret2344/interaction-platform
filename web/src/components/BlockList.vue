<script setup lang="ts">
import { ref } from 'vue'
import { UserRoundX } from '@lucide/vue'
import { api, useTask } from '../api'
import { type Contacts } from '../connections'
import { t } from '../localization'
import { notify } from '../state'

defineProps<{ blocked: Contacts['blocked'] }>()
const emit = defineEmits<{ changed: [] }>()
const handle = ref('')
const { busy, error, run } = useTask()
function block() {
  void run(async () => {
    await api('/blocks', 'POST', { handle: handle.value.trim().replace(/^@/,'') })
    handle.value = ''
    emit('changed')
    notify(t('User blocked. All mutual access has ended.', 'Zablokowano użytkownika i zakończono wzajemny dostęp.'))
  })
}
function unblock(id: string) {
  void run(async () => {
    await api('/blocks/' + id, 'DELETE')
    emit('changed')
    notify(t('Unblocked. Previous permissions stay revoked.', 'Odblokowano. Poprzednie uprawnienia pozostają cofnięte.'))
  })
}
</script>
<template>
  <section class="panel form-stack">
    <h2>{{ t('Blocked users', 'Zablokowani użytkownicy') }}</h2>
    <p>{{ t('Blocking ends the connection, requests and flows in both directions. Revoke public links separately to prevent anonymous access.',
      'Blokada kończy znajomość, prośby i scenariusze w obu kierunkach. Aby zapobiec anonimowemu dostępowi, osobno unieważnij publiczne linki.') }}</p>
    <form class="inline field-action" @submit.prevent="block">
      <label class="field">{{ t('Handle to block', 'Nazwa do zablokowania') }}
        <input v-model.trim="handle" pattern="@?[a-zA-Z0-9_]{3,32}" required placeholder="@alex" autocapitalize="off" autocomplete="off" />
      </label>
      <button class="danger" :disabled="busy"><UserRoundX />{{ t('Block user', 'Zablokuj') }}</button>
    </form>
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <ul v-if="blocked.length" class="item-list">
      <li v-for="person in blocked" :key="person.id" class="record">
        <strong class="record-title">@{{ person.handle }}</strong>
        <button class="outline compact" :disabled="busy" @click="unblock(person.id)">{{ t('Unblock', 'Odblokuj') }}</button>
      </li>
    </ul>
    <small v-else>{{ t('You haven’t blocked anyone.', 'Lista blokad jest pusta.') }}</small>
  </section>
</template>
