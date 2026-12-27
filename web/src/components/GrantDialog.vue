<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ShieldCheck } from '@lucide/vue'
import { api, ApiError, useTask, useClock } from '../api'
import type { Contact } from '../connections'
import type { SharedGroup } from '../invitations'
import { t } from '../localization'
import { selectable, validScope, type Kind } from '../models'
import { member, notify } from '../state'
import Modal from './Modal.vue'
import ApplyPreset from './ApplyPreset.vue'
import PermissionPicker from './PermissionPicker.vue'
import ExpiryField from './ExpiryField.vue'
import DeviceGuide from './DeviceGuide.vue'

const props = defineProps<{ contact?: Contact, group?: SharedGroup, safetyRevision: number, device?: string }>()
const emit = defineEmits<{ close: [], changed: [] }>()
const { busy, error, run } = useTask()
const now = useClock(5)
const devices = computed(() => member.value?.devices.filter(d => d.expiresAt > now.value) ?? [])
const deviceId = ref(props.device ?? devices.value.find(d => d.online)?.id ?? devices.value[0]?.id ?? '')
const revision = props.safetyRevision
const permissions = ref<Kind[]>([])
const allowFlows = ref(false)
const expiresIn = ref(3600)
const allowed = computed(() => selectable(devices.value.find(d => d.id === deviceId.value)?.permissions ?? [], !!member.value?.rewardsEnabled))
const existing = computed(() => (props.contact ?? props.group)?.grants.find(g => g.direction === 'receive' && g.deviceId === deviceId.value && g.expiresAt > now.value))
const eligible = props.group?.members.filter(m => m.eligible) ?? []
const memberIds = ref<string[]>([])
watch(deviceId, () => {
  memberIds.value = props.group?.grants.filter(g => g.deviceId === deviceId.value && g.direction === 'receive' &&
    g.expiresAt > now.value).map(g => g.memberId) ?? []
  permissions.value = existing.value?.allowed.slice() ?? []
  allowFlows.value = existing.value?.allowFlows ?? false
}, { immediate: true })
watch(allowed, kinds => { permissions.value = permissions.value.filter(k => kinds.includes(k)) })
function save() {
  void run(async () => {
    try {
      const path = props.group ? '/shared-groups/' + props.group.id : '/connections/' + props.contact!.id
      await api(path + '/permission', 'PUT', {
        deviceId: deviceId.value, permissions: permissions.value, expiresIn: expiresIn.value,
        ...(props.group ? { memberIds: memberIds.value } : { allowFlows: allowFlows.value }),
        delivery: 'automatic', safetyRevision: revision,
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
  <Modal wide :title="t('Allow requests from ', 'Zezwól na prośby od ') + (group?.label ?? '@' + contact?.handle)" @close="emit('close')">
    <DeviceGuide v-if="!devices.length" />
    <form v-else class="form-stack" @submit.prevent="save">
      <p>{{ t('The people you select will see this computer’s name. Saving lets them start only the interactions you select, automatically and without another prompt.', 'Wybrane osoby zobaczą nazwę komputera. Zapisując zmiany, zezwalasz im na automatyczne uruchamianie wybranych interakcji bez dodatkowego pytania.') }}</p>
      <fieldset v-if="group">
        <legend>{{ t('Who can send interactions?', 'Kto może wysyłać interakcje?') }}</legend>
        <button type="button" class="text-button small" @click="memberIds = eligible.map(m => m.id)">{{ t('Select everyone here now', 'Wybierz wszystkich obecnych członków') }}</button>
        <label v-for="person in eligible" :key="person.id" class="checkbox"><input v-model="memberIds" type="checkbox" :value="person.id" />@{{ person.handle }}</label>
        <small>{{ t('New members won’t inherit these permissions.', 'Nowi członkowie nie otrzymają tych uprawnień.') }}</small>
      </fieldset>
      <div class="field-row">
        <label class="field">{{ t('Desktop', 'Komputer') }}
          <select v-model="deviceId" required>
            <option v-for="d in devices" :key="d.id" :value="d.id">{{ d.label }} · {{ d.online ? 'Online' : 'Offline' }}</option>
          </select>
        </label>
        <ExpiryField v-model="expiresIn" />
      </div>
      <ApplyPreset v-model="permissions" :available="allowed" />
      <PermissionPicker v-model="permissions" :available="allowed" />
      <div v-if="!group" class="stack">
        <label class="checkbox"><input v-model="allowFlows" type="checkbox" />{{ t('Allow flows', 'Zezwól na scenariusze') }}</label>
        <small>{{ t('Allow a sequence of these requests, including after a task is completed. Authorized steps run automatically.', 'Zezwól na serię tych próśb, także po wykonaniu zadania. Dozwolone kroki wykonują się automatycznie.') }}</small>
      </div>
      <p v-if="existing" class="warning">{{ t('This replaces the current permission and stops its active requests and flows.', 'Zmiana zastąpi obecne uprawnienia i zatrzyma powiązane prośby oraz scenariusze.') }}</p>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="modal-actions">
        <button class="primary" :disabled="busy || !permissions.length || !validScope(permissions) || (!!group && !memberIds.length)"><ShieldCheck />{{ t('Save permission', 'Zapisz uprawnienia') }}</button>
      </div>
    </form>
  </Modal>
</template>
