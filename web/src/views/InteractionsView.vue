<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ArrowRight, Send, UsersRound } from '@lucide/vue'
import { api, useTask } from '../api'
import { availability, date, t } from '../localization'
import { member, notify } from '../state'
import { newId, type History, type Interaction } from '../models'
import { intersection, useContacts, type Target } from '../connections'
import type { SharedGroups } from '../invitations'
import { useResource } from '../resources'
import RequestList from '../components/RequestList.vue'
import RequestComposer from '../components/RequestComposer.vue'
import LoadState from '../components/LoadState.vue'

const route = useRoute()
const { data, failure, friends, targets, now, reload } = useContacts()
const shared = useResource<SharedGroups>('/shared-groups')
const groupTargets = computed(() => shared.data.value?.groups.flatMap(entry =>
  entry.grants.filter(g => g.direction === 'send' && g.expiresAt > now.value).flatMap(grant => {
    const contact = entry.members.find(m => m.id === grant.memberId)
    return contact ? [{ ...grant, contact, groupName: entry.label }] : []
  })) ?? [])
const history = useResource<History>('/activity')
const { busy, error, run } = useTask()
const selected = ref('')
const choices = ref<Record<string,string>>({})
watch(() => route.query, query => {
  selected.value = typeof query.grant === 'string' ? query.grant : typeof query.group === 'string' ? query.group : ''
}, { immediate: true })
watch(selected, () => { error.value = ''; choices.value = {} })
const outgoing = computed(() => history.data.value?.interactions.filter(r => r.direction === 'outgoing').slice(0,12))
const group = computed(() => data.value?.groups.find(entry => entry.id === selected.value))
const person = (id: string) => friends.value.find(c => c.id === id)
const options = (id: string) => targets.value.filter(target => target.contact.id === id)
const recipients = computed(() => group.value ?
  group.value.connectionIds.map(id => options(id).find(g => g.id === choices.value[id])).filter((g): g is Target => !!g)
  : [...targets.value, ...groupTargets.value].filter(g => g.id === selected.value))
const complete = computed(() => !!recipients.value.length && (!group.value || recipients.value.length === group.value.connectionIds.length))
const allowed = computed(() => complete.value ? intersection(recipients.value) : [])
const available = computed(() => complete.value && !member.value?.paused && recipients.value.every(g => g.available))
const selectionKey = computed(() => recipients.value.map(g => g.id).join('/'))
function send(input: Interaction) {
  if (!available.value) return
  const to = recipients.value
  const groupId = group.value?.id
  void run(async () => {
    const payload = { ...input, requestId: newId() }
    if (groupId) {
      await api('/groups/' + groupId + '/requests', 'POST', { ...payload, grantIds: to.map(g => g.id) })
      notify(t('Group requests sent.', 'Prośby wysłane do grupy.'))
    } else {
      await api('/requests', 'POST', { ...payload, grantId: to[0].id })
      notify(t('Request sent to @', 'Prośba wysłana do @') + to[0].contact.handle)
    }
    await history.reload()
  })
}
</script>
<template>
  <div class="page-stack">
    <div class="stack">
      <h1>{{ t('Send an interaction', 'Wyślij interakcję') }}</h1>
      <p>{{ t('Choose a friend’s desktop or a private group. Everyone decides for themselves.', 'Wybierz komputer znajomego lub prywatną grupę. Każdy decyduje za siebie.') }}</p>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <LoadState :loaded="!!shared.data.value" :failure="shared.failure.value" @retry="shared.reload" />
    <section v-if="data && !targets.length && !data.groups.length && !groupTargets.length" class="panel empty hero-empty">
      <span class="tile-icon"><Send /></span>
      <h2>{{ t('Waiting for permission', 'Oczekiwanie na zgodę') }}</h2>
      <p>{{ t('Ask a friend to choose Allow requests on your connection. Their desktop will appear here.', 'Poproś znajomego o wybór opcji Zezwól na prośby przy Waszej znajomości. Jego komputer pojawi się tutaj.') }}</p>
      <RouterLink class="inline" to="/connections">{{ t('View connections', 'Zobacz znajomości') }}<ArrowRight /></RouterLink>
    </section>
    <section v-else-if="data" class="panel form-stack">
      <label class="field">{{ t('Send to', 'Wyślij do') }}
        <select v-model="selected">
          <option value="">{{ t('Choose a recipient', 'Wybierz odbiorcę') }}</option>
          <optgroup v-if="targets.length" :label="t('Friends','Znajomi')">
            <option v-for="target in targets" :key="target.id" :value="target.id">
              @{{ target.contact.handle }} · {{ target.label }} · {{ target.availability === 'dnd' || target.availability === 'away' && target.available ? availability(target.availability) : target.available ? t('Ready', 'Gotowy') : t('Unavailable', 'Niedostępny') }}
            </option>
          </optgroup>
          <optgroup v-if="groupTargets.length" :label="t('Shared groups','Wspólne grupy')">
            <option v-for="target in groupTargets" :key="target.id" :value="target.id">
              {{ target.groupName }} · @{{ target.contact.handle }} · {{ target.label }} · {{ target.availability === 'dnd' || target.availability === 'away' && target.available ? availability(target.availability) : target.available ? t('Ready', 'Gotowy') : t('Unavailable', 'Niedostępny') }}
            </option>
          </optgroup>
          <optgroup v-if="data.groups.length" :label="t('Private lists','Prywatne listy')">
            <option v-for="entry in data.groups" :key="entry.id" :value="entry.id">{{ entry.label }} ({{ entry.connectionIds.length }})</option>
          </optgroup>
        </select>
      </label>
      <template v-if="group">
        <p class="inline small"><UsersRound />{{ t('Pick one desktop for each friend. All must be available. Up to 3 group sends per minute.', 'Wybierz jeden komputer każdej osoby. Wszystkie muszą być dostępne. Do 3 wysyłek grupowych na minutę.') }}</p>
        <div class="field-row">
          <label v-for="id in group.connectionIds" :key="id" class="field">@{{ person(id)?.handle }}
            <select v-model="choices[id]">
              <option :value="undefined">{{ options(id).length ? t('Select desktop', 'Wybierz komputer') : t('No permission', 'Brak uprawnień') }}</option>
              <option v-for="target in options(id)" :key="target.id" :value="target.id">
                {{ target.label }} · {{ target.available ? t('Ready', 'Gotowy') : t('Unavailable','Niedostępny') }}
              </option>
            </select>
          </label>
        </div>
        <p v-if="!group.connectionIds.length" class="warning">{{ t('Add a friend to this group first.', 'Najpierw dodaj kogoś do grupy.') }}</p>
      </template>
      <p v-else-if="selected && !complete" role="status" class="warning">{{ t('That permission is no longer available.', 'Te uprawnienia nie są już dostępne.') }}</p>
      <div v-if="complete" class="stack">
        <small v-for="target in recipients" :key="target.id">@{{ target.contact.handle }} · {{ target.label }} · {{ t('Permission expires', 'Uprawnienia wygasają') }} {{ date(target.expiresAt, true) }}</small>
        <p v-if="!available" class="warning">{{ t('Sending is unavailable. Check desktop connections and pauses.', 'Wysyłanie niedostępne. Sprawdź połączenie z komputerami i stan wstrzymania.') }}</p>
        <p v-else-if="!allowed.length" class="warning">{{ t('The selected permissions have no interactions in common.', 'Wybrane uprawnienia nie mają wspólnych interakcji.') }}</p>
      </div>
    </section>
    <RequestComposer v-if="allowed.length" :key="selectionKey" :allowed="allowed" :disabled="!available" :busy="busy" :error="error" @submit="send" />
    <p v-else-if="error" role="alert" class="error">{{ error }}</p>
    <section class="panel">
      <h2>{{ t('Outgoing requests','Wysłane prośby') }}</h2>
      <LoadState :loaded="!!outgoing" :failure="history.failure.value" @retry="history.reload" />
      <RequestList v-if="outgoing" :items="outgoing" @changed="history.reload" />
    </section>
  </div>
</template>
