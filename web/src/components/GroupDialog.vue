<script setup lang="ts">
import { ref } from 'vue'
import { UsersRound } from '@lucide/vue'
import { api, useTask } from '../api'
import type { Contact, Group } from '../connections'
import { t } from '../localization'
import { notify } from '../state'
import Modal from './Modal.vue'

const props = defineProps<{ friends: Contact[], group?: Group }>()
const emit = defineEmits<{ close: [], changed: [] }>()
const { busy, error, run } = useTask()
const label = ref(props.group?.label ?? '')
const selected = ref(props.group?.connectionIds.slice() ?? [])
function save() {
  void run(async () => {
    const group = props.group
    await api('/groups' + (group ? '/' + group.id : ''), group ? 'PUT' : 'POST',
      { label: label.value, connectionIds: selected.value })
    notify(t('Group saved.', 'Grupa zapisana.'))
    emit('changed')
  })
}
</script>
<template>
  <Modal :title="group ? t('Edit group', 'Edytuj grupę') : t('New group', 'Nowa grupa')" @close="emit('close')">
    <form class="form-stack" @submit.prevent="save">
      <p>{{ t('Groups are private. Each person still grants access separately.', 'Grupy są prywatne. Każda osoba udziela dostępu osobno.') }}</p>
      <label class="field">{{ t('Group name', 'Nazwa grupy') }}<input v-model.trim="label" maxlength="60" required /></label>
      <fieldset>
        <legend>{{ t('Choose up to 5 friends', 'Wybierz do 5 osób') }}</legend>
        <div class="stack">
          <label v-for="friend in friends" :key="friend.id" class="checkbox">
            <input v-model="selected" type="checkbox" :value="friend.id" :disabled="selected.length >= 5 && !selected.includes(friend.id)" />
            {{ friend.displayName }} <small>@{{ friend.handle }}</small>
          </label>
        </div>
      </fieldset>
      <p v-if="error" role="alert" class="error">{{ error }}</p>
      <button class="primary" :disabled="busy || !selected.length"><UsersRound />{{ t('Save group', 'Zapisz grupę') }}</button>
    </form>
  </Modal>
</template>
