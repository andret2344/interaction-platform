<script setup lang="ts">
import { computed, ref } from 'vue'
import { Link2, Plus, Send, ShieldCheck, UsersRound } from '@lucide/vue'
import { api, useTask } from '../api'
import { useResource } from '../resources'
import { date, t } from '../localization'
import type { Participant, SharedGroups, SharedGroup } from '../invitations'
import { notify } from '../state'
import Modal from './Modal.vue'
import LoadState from './LoadState.vue'
import InviteDialog from './InviteDialog.vue'
import GrantDialog from './GrantDialog.vue'
import ScopeSummary from './ScopeSummary.vue'

const { data, failure, reload } = useResource<SharedGroups>('/shared-groups')
const { busy, error, run } = useTask()
const creating = ref(false)
const label = ref('')
const inviting = ref<SharedGroup>()
const permission = ref<{ group: SharedGroup, revision: number }>()
const confirmation = ref<{ title: string, operation: () => Promise<unknown> }>()
const roles = computed(() => ({ owner: t('Owner','Właściciel'), admin: t('Administrator','Administrator'), member: t('Member','Członek') }))
function close() {
  if (busy.value) return
  confirmation.value = inviting.value = permission.value = undefined
  creating.value = false
  error.value = label.value = ''
}
function save(operation: () => Promise<unknown>) {
  void run(async () => {
    await operation()
    confirmation.value = undefined
    creating.value = false
    label.value = ''
    await reload()
    notify(t('Group updated.', 'Zaktualizowano grupę.'))
  })
}
function manage(group: SharedGroup, person: Participant, action: 'admin' | 'member' | 'remove') {
  const title = action === 'admin' ? t('Allow invitation management?', 'Zezwolić na zarządzanie zaproszeniami?') :
    action === 'member' ? t('Remove invitation rights and revoke their links?', 'Odebrać prawo zapraszania i cofnąć linki tej osoby?') :
    person.self ? t('Leave this group?', 'Opuścić grupę?') : t('Remove this member?', 'Usunąć członka?')
  confirmation.value = { title: title + ' · @' + person.handle, operation: () =>
    api('/shared-groups/' + group.id, 'PATCH', { memberId: person.id, action }) }
}
function remove(group: SharedGroup) {
  confirmation.value = { title: t('Delete group and end access?', 'Usunąć grupę i cofnąć dostęp?') + ' · ' + group.label,
    operation: () => api('/shared-groups/' + group.id, 'DELETE') }
}
</script>
<template>
  <div class="page-stack">
    <div class="split toolbar">
      <div class="stack"><h2>{{ t('Shared groups','Wspólne grupy') }}</h2>
        <p>{{ t('Invite up to nine other people. Each member manages their own permissions.', 'Zaproś do dziewięciu osób. Każdy członek sam nadaje uprawnienia.') }}</p></div>
      <button class="primary" @click="creating = true"><Plus />{{ t('Create shared group','Utwórz wspólną grupę') }}</button>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="!creating && !confirmation && error" class="error" role="alert">{{ error }}</p>
    <article v-for="group in data?.groups" :key="group.id" class="panel form-stack">
      <div class="split">
        <div class="inline"><UsersRound /><h3>{{ group.label }}</h3><span class="badge">{{ roles[group.role] }}</span></div>
        <div class="actions">
          <button v-if="group.role !== 'member'" class="tinted compact" @click="inviting = group"><Link2 />{{ t('Group Link','Link do grupy') }}</button>
          <button v-if="group.members.some(m => m.eligible)" class="outline compact" @click="permission = { group, revision: data!.safetyRevision }">
            <ShieldCheck />{{ t('Group permissions','Uprawnienia grupy') }}
          </button>
        </div>
      </div>
      <div v-for="person in group.members" :key="person.id" class="stack">
        <div class="split setting-row">
          <div class="stack"><strong>{{ person.displayName }} · @{{ person.handle }}</strong>
            <small>{{ roles[person.role] }} {{ person.self ? t('(you)','(Ty)') : person.eligible ? '' : t('· Unavailable','· Niedostępny') }}</small></div>
          <div v-if="group.role === 'owner' && !person.self" class="actions">
            <button type="button" class="outline compact" @click="manage(group, person, person.role === 'admin' ? 'member' : 'admin')">
              {{ person.role === 'admin' ? t('Remove admin','Odbierz rolę') : t('Make admin','Nadaj rolę administratora') }}
            </button>
            <button class="danger compact" @click="manage(group, person, 'remove')">{{ t('Remove','Usuń') }}</button>
          </div>
          <button v-if="person.self && group.role !== 'owner'" class="ghost compact" @click="manage(group, person, 'remove')">{{ t('Leave group','Opuść grupę') }}</button>
        </div>
        <div v-for="grant in group.grants.filter(g => g.memberId === person.id)" :key="grant.id" class="split">
          <div class="stack">
            <strong>{{ grant.direction === 'send' ? t('Send to','Wyślij na') : t('Receive on','Odbieraj na') }} · {{ grant.label }}</strong>
            <ScopeSummary :permissions="grant.allowed" />
            <small>{{ date(grant.expiresAt,true) }} · {{ grant.available ? t('Ready','Gotowy') : t('Unavailable','Niedostępny') }}</small>
          </div>
          <div class="actions">
            <RouterLink v-if="grant.direction === 'send'" :to="{ path:'/interactions', query:{ grant:grant.id } }" class="button compact tinted"><Send />{{ t('Send','Wyślij') }}</RouterLink>
            <button class="danger compact" :disabled="busy" @click="save(() => api('/group-permissions/' + grant.id, 'DELETE'))">{{ t('Revoke access','Cofnij dostęp') }}</button>
          </div>
        </div>
      </div>
      <div class="actions" v-if="group.role === 'owner'"><button class="text-button small" @click="remove(group)">{{ t('Delete shared group','Usuń wspólną grupę') }}</button></div>
    </article>
    <Modal v-if="creating" :title="t('Create shared group','Utwórz wspólną grupę')" @close="close">
      <form class="form-stack" @submit.prevent="save(() => api('/shared-groups', 'POST', { label }))">
        <label class="field">{{ t('Group name','Nazwa grupy') }}<input v-model.trim="label" required maxlength="60" /></label>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button class="primary" :disabled="!label || busy">{{ t('Create group','Utwórz grupę') }}</button>
      </form>
    </Modal>
    <Modal v-if="confirmation" :title="confirmation.title" @close="close">
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="modal-actions"><button class="outline" type="button" @click="close">{{ t('Cancel','Anuluj') }}</button>
        <button class="primary" :disabled="busy" @click="save(confirmation.operation)">{{ t('Confirm','Potwierdź') }}</button></div>
    </Modal>
    <InviteDialog v-if="inviting" :group="inviting" @close="close" />
    <GrantDialog v-if="permission" :group="permission.group" :safety-revision="permission.revision" @close="close" @changed="close(); reload()" />
  </div>
</template>
