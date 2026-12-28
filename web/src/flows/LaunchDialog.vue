<script setup lang="ts">
import { computed, ref } from 'vue'
import { Play } from '@lucide/vue'
import { api, useTask } from '../api'
import { date, t } from '../localization'
import { member, notify } from '../state'
import { useContacts } from '../connections'
import { newId } from '../models'
import { taskNote } from './labels'
import type { Flow } from './graph'
import Modal from '../components/Modal.vue'
import LoadState from '../components/LoadState.vue'
import ScopeSummary from '../components/ScopeSummary.vue'

const props = defineProps<{ flow: Flow }>()
const emit = defineEmits<{ close: [], started: [] }>()
const { data, targets, failure, reload } = useContacts()
const { busy, error, run } = useTask()
const permission = ref('')
const compatible = computed(() => targets.value.filter(g => g.allowFlows && props.flow.required.every(k => g.allowed.includes(k))))
const current = computed(() => compatible.value.find(g => g.id === permission.value))
const requestId = newId()
function launch() {
  if (!current.value?.available || member.value?.paused) return
  void run(async () => {
    await api('/flows/' + props.flow.id + '/run', 'POST',
      { grantId: permission.value, revision:props.flow.revision, requestId })
    notify(props.flow.trigger === 'manual' ? t('Flow started.', 'Scenariusz uruchomiony.') : t('Waiting for a new task.', 'Oczekiwanie na nowe zadanie.'))
    emit('started')
  })
}
</script>
<template>
  <Modal :title="t('Run flow', 'Uruchom scenariusz')" @close="emit('close')">
    <form class="form-stack" @submit.prevent="launch">
      <h3>{{ flow.label }}</h3>
      <ScopeSummary :permissions="flow.required" />
      <p v-if="flow.trigger === 'task_completed'" class="notice">{{ taskNote() }}</p>
      <p>{{ t('Authorized interactions start automatically. Either of you can stop this flow in Safety Center. Signing out here also stops it.', 'Dozwolone interakcje uruchamiają się automatycznie. Każdy z Was może zatrzymać scenariusz w sekcji Bezpieczeństwo. Wylogowanie z tej sesji też go zatrzyma.') }}</p>
      <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
      <div v-if="data && !compatible.length" class="stack">
        <p class="warning">{{ t('No matching permission. A friend needs to enable Allow flows and every interaction above on one desktop.', 'Brak zgodnych uprawnień. Znajomy musi zezwolić na scenariusze i wszystkie powyższe interakcje na jednym komputerze.') }}</p>
        <RouterLink to="/connections">{{ t('View connections','Zobacz znajomości') }}</RouterLink>
      </div>
      <label v-else-if="data" class="field">{{ t('Receiving desktop','Komputer odbiorcy') }}
        <select v-model="permission" required>
          <option value="">{{ t('Choose a desktop', 'Wybierz komputer') }}</option>
          <option v-for="target in compatible" :key="target.id" :value="target.id">
            @{{ target.contact.handle }} · {{ target.label }} · {{ target.available ? t('Ready','Gotowy') : t('Unavailable','Niedostępny') }}
          </option>
        </select>
        <small v-if="current">{{ t('Permission expires', 'Uprawnienia wygasają') }} {{ date(current.expiresAt, true) }}</small>
      </label>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <button class="primary" :disabled="busy || !current?.available || member?.paused"><Play />{{ flow.trigger === 'manual' ? t('Start flow', 'Rozpocznij') : t('Wait for a task', 'Czekaj na zadanie') }}</button>
    </form>
  </Modal>
</template>
