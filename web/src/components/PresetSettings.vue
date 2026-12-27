<script setup lang="ts">
import { ref } from 'vue'
import { Plus } from '@lucide/vue'
import { api, useTask } from '../api'
import { t } from '../localization'
import { kinds, validScope } from '../models'
import type { Preset } from '../presets'
import { useResource } from '../resources'
import { notify } from '../state'
import LoadState from './LoadState.vue'
import Modal from './Modal.vue'
import PermissionPicker from './PermissionPicker.vue'
import ScopeSummary from './ScopeSummary.vue'

const { data, failure, reload } = useResource<{ presets: Preset[] }>('/presets')
const { busy, error, run } = useTask()
const draft = ref<Preset>()
const removing = ref(false)
function open(item?: Preset, remove = false) {
  error.value = ''
  removing.value = remove
  draft.value = item ? { ...item, permissions: [...item.permissions] } : { id: '', label: '', revision: 0, permissions: [] }
}
function submit() {
  const entry = draft.value
  if (!entry || (!removing.value && (!entry.label || !entry.permissions.length || !validScope(entry.permissions)))) return
  const { id, label, permissions, revision } = entry
  const remove = removing.value
  void run(async () => {
    if (remove) await api('/presets/' + id, 'DELETE')
    else if (id) await api('/presets/' + id, 'PUT', { label, permissions, revision })
    else await api('/presets', 'POST', { label, permissions })
    if (draft.value === entry) draft.value = undefined
    notify(remove ? t('Preset removed.', 'Usunięto zestaw.') : t('Preset saved.', 'Zapisano zestaw.'))
    await reload()
  })
}
</script>
<template>
  <section class="panel form-stack">
    <div class="split">
      <h2>{{ t('Permission presets', 'Zestawy uprawnień') }}</h2>
      <button class="tinted compact" :disabled="busy || (data?.presets.length ?? 0) >= 24" @click="open()"><Plus />{{ t('New preset', 'Nowy zestaw') }}</button>
    </div>
    <p>{{ t('Reuse a selection for a friend, a group or an Open Link. Editing a preset leaves existing access unchanged.',
      'Użyj tego samego zestawu dla znajomego, grupy lub otwartego linku. Zmiany zestawu nie wpływają na przyznany dostęp.') }}</p>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <div v-for="entry in data?.presets" :key="entry.id" class="split">
      <div class="stack"><strong>{{ entry.label }}</strong><ScopeSummary :permissions="entry.permissions" /></div>
      <div class="actions">
        <button class="outline compact" :disabled="busy" @click="open(entry)">{{ t('Edit preset','Edytuj zestaw') }}</button>
        <button class="danger compact" :disabled="busy" @click="open(entry, true)">{{ t('Delete preset','Usuń zestaw') }}</button>
      </div>
    </div>
    <Modal v-if="draft" wide :title="removing ? t('Delete preset?', 'Usunąć zestaw?') : t('Permission preset','Zestaw uprawnień')" @close="draft = undefined">
      <form class="form-stack" @submit.prevent="submit">
        <p v-if="removing">{{ draft.label }} · {{ t('Existing permissions will stay in place.', 'Przyznane uprawnienia pozostaną bez zmian.') }}</p>
        <template v-else>
          <label class="field">{{ t('Preset name', 'Nazwa zestawu') }}<input v-model.trim="draft.label" required maxlength="60" /></label>
          <PermissionPicker v-model="draft.permissions" :available="kinds" />
          <small>{{ t('Saving a preset gives nobody access.', 'Zapisanie zestawu nie przyznaje nikomu dostępu.') }}</small>
        </template>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <div class="modal-actions">
          <button v-if="removing" class="danger" :disabled="busy">{{ t('Confirm deletion','Potwierdź usunięcie') }}</button>
          <button v-else class="primary" :disabled="busy || !draft.label || !draft.permissions.length || !validScope(draft.permissions)">{{ t('Save preset','Zapisz zestaw') }}</button>
        </div>
      </form>
    </Modal>
  </section>
</template>
