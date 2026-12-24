<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ShieldCheck } from '@lucide/vue'
import { api, ApiError, useTask, useClock } from '../api'
import type { Contact } from '../connections'
import { t } from '../localization'
import { selectable, validScope, type Kind } from '../models'
import { member, notify } from '../state'
import Modal from './Modal.vue'
import PermissionPicker from './PermissionPicker.vue'
import ExpiryField from './ExpiryField.vue'
import DeviceGuide from './DeviceGuide.vue'

const props = defineProps<{ contact: Contact, safetyRevision: number, device?: string }>()
const emit = defineEmits<{ close: [], changed: [] }>()
const { busy, error, run } = useTask()
const now = useClock(5)
const devices = computed(() => member.value?.devices.filter(d => d.expiresAt > now.value) ?? [])
const deviceId = ref(props.device ?? devices.value.find(d => d.online)?.id ?? devices.value[0]?.id ?? '')
const permissions = ref<Kind[]>([])
const allowFlows = ref(false)
const expiresIn = ref(3600)
const allowed = computed(() => selectable(devices.value.find(d => d.id === deviceId.value)?.permissions ?? [], !!member.value?.rewardsEnabled))
const existing = computed(() => props.contact.grants.find(g => g.direction === 'receive' && g.deviceId === deviceId.value && g.expiresAt > now.value))
watch(deviceId, () => {
  permissions.value = existing.value?.allowed.slice() ?? []
  allowFlows.value = existing.value?.allowFlows ?? false
}, { immediate: true })
watch(allowed, kinds => { permissions.value = permissions.value.filter(k => kinds.includes(k)) })
function save() {
  void run(async () => {
    try {
      await api('/connections/' + props.contact.id + '/permission', 'PUT', {
        deviceId: deviceId.value, permissions: permissions.value, expiresIn: expiresIn.value, allowFlows: allowFlows.value,
        safetyRevision: props.safetyRevision,
      })
    } catch (e) {
      if (!(e instanceof ApiError) || e.code !== 'safety_changed') throw e
      emit('changed')
      notify(t('Permissions changed. Review the current list before granting access.',
        'Uprawnienia się zmieniły. Przed przyznaniem dostępu sprawdź aktualną listę.'), true)
      return
    }
    notify(t('Permissions saved.', 'Uprawnienia zapisane.'))
    emit('changed')
  })
}
</script>
<template>
  <Modal wide :title="t('Allow requests from ', 'Zezwól na prośby od ') + '@' + contact.handle" @close="emit('close')">
    <DeviceGuide v-if="!devices.length" />
    <form v-else class="form-stack" @submit.prevent="save">
      <p>{{ t('This friend will see the device name. You can still decline every request on your desktop.', 'Ta osoba zobaczy nazwę urządzenia. Każdą prośbę nadal możesz odrzucić na komputerze.') }}</p>
      <div class="field-row">
        <label class="field">{{ t('Desktop', 'Komputer') }}
          <select v-model="deviceId" required>
            <option v-for="d in devices" :key="d.id" :value="d.id">{{ d.label }} · {{ d.online ? 'Online' : 'Offline' }}</option>
          </select>
        </label>
        <ExpiryField v-model="expiresIn" />
      </div>
      <PermissionPicker v-model="permissions" :available="allowed" />
      <div class="stack">
        <label class="checkbox"><input v-model="allowFlows" type="checkbox" />{{ t('Allow flows', 'Zezwól na scenariusze') }}</label>
        <small>{{ t('Allow a sequence of these requests, including after a task is completed. You approve each step separately.', 'Zezwól na serię tych próśb, także po wykonaniu zadania. Każdy krok potwierdzasz oddzielnie.') }}</small>
      </div>
      <p v-if="existing" class="warning">{{ t('This replaces the current permission and stops its active requests and flows.', 'Zmiana zastąpi obecne uprawnienia i zatrzyma powiązane prośby oraz scenariusze.') }}</p>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="modal-actions">
        <button class="primary" :disabled="busy || !permissions.length || !validScope(permissions)"><ShieldCheck />{{ t('Save permission', 'Zapisz uprawnienia') }}</button>
      </div>
    </form>
  </Modal>
</template>
