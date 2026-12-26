<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api, useTask } from '../api'
import { t } from '../localization'
import { validScope, type Kind, type OpenLink } from '../models'
import { notify } from '../state'
import Modal from './Modal.vue'
import PermissionPicker from './PermissionPicker.vue'
import ScopeSummary from './ScopeSummary.vue'

const props = defineProps<{ link: OpenLink }>()
const emit = defineEmits<{ close: [], changed: [] }>()
const { busy, error, run } = useTask()
const keep = ref<Kind[]>([...props.link.permissions])
const removed = computed(() => props.link.permissions.filter(kind => !keep.value.includes(kind)))
// Follow other signed-in devices. Refreshing the list must never reselect a user's unchecked types.
watch(() => props.link.permissions, allowed => {
  keep.value = keep.value.filter(kind => allowed.includes(kind))
})
function save() {
  if (!removed.value.length || !keep.value.length || !validScope(keep.value)) return
  void run(async () => {
    const updated = await api<OpenLink>('/links/' + props.link.id, 'PATCH', { removePermissions: removed.value })
    notify(updated.state === 'revoked'
      ? t('No permissions remain. The link was revoked.', 'Nie zostały żadne uprawnienia. Dostęp przez link został cofnięty.')
      : t('Link permissions reduced.', 'Ograniczono uprawnienia linku.'))
    emit('changed')
  })
}
</script>

<template>
  <Modal wide :title="t('Limit access', 'Ogranicz dostęp')" @close="!busy && emit('close')">
    <form class="form-stack" @submit.prevent="save">
      <strong>{{ link.label }}</strong>
      <p>{{ t('Uncheck what you want to remove. Those requests will stop for all guests on this link. Other requests can continue.',
        'Odznacz interakcje, które chcesz usunąć. Te prośby zostaną zatrzymane u wszystkich gości tego linku. Pozostałe mogą trwać dalej.') }}</p>
      <PermissionPicker v-model="keep" :available="link.permissions" :title="t('Keep available', 'Pozostaw dostępne')" />
      <div role="status" class="stack">
        <p v-if="!keep.length" class="warning">{{ t('Keep at least one type or close this dialog and revoke the link.',
          'Zostaw co najmniej jeden typ lub zamknij to okno i cofnij dostęp do linku.') }}</p>
        <template v-else-if="removed.length">
          <strong>{{ t('To remove permanently', 'Do trwałego usunięcia') }}</strong>
          <ScopeSummary :permissions="removed" />
        </template>
      </div>
      <small>{{ t('Adding permissions requires a new link. If no types remain after another change, this link will be revoked.',
        'Aby dodać uprawnienia, utwórz nowy link. Jeśli po innej zmianie nie zostanie żaden typ, ten link straci ważność.') }}</small>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="modal-actions">
        <button type="button" class="ghost" :disabled="busy" @click="emit('close')">{{ t('Cancel', 'Anuluj') }}</button>
        <button class="primary" :disabled="busy || !removed.length || !keep.length || !validScope(keep)">
          {{ t('Remove permissions', 'Usuń uprawnienia') }}
        </button>
      </div>
    </form>
  </Modal>
</template>
