<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRoute } from 'vue-router'
import { ArrowDownLeft, ArrowUpRight, AtSign, Ban, Check, Plus, Send, ShieldCheck, UserRoundPlus, UsersRound, X } from '@lucide/vue'
import { api, useTask } from '../api'
import { date, t } from '../localization'
import { notify } from '../state'
import { useContacts, type Contact, type Group } from '../connections'
import Modal from '../components/Modal.vue'
import LoadState from '../components/LoadState.vue'
import GrantDialog from '../components/GrantDialog.vue'
import GroupDialog from '../components/GroupDialog.vue'
import ScopeSummary from '../components/ScopeSummary.vue'
import BlockList from '../components/BlockList.vue'
import SharedGroupsPanel from '../components/SharedGroupsPanel.vue'
import InviteDialog from '../components/InviteDialog.vue'
import InvitationList from '../components/InvitationList.vue'

const { data, contacts, friends, now, failure, reload } = useContacts()
const { busy, error, run } = useTask()
const handle = ref('')
const tab = ref<'people' | 'groups' | 'invitations' | 'blocked'>(useRoute().query.tab === 'groups' ? 'groups' : 'people')
const modal = ref<'invite' | 'permission' | 'group' | 'confirm' | 'link' | ''>('')
const selected = ref<{ contact: Contact, revision: number }>()
const device = ref<string>()
const editing = ref<Group>()
const pending = computed(() => contacts.value.filter(c => c.status !== 'friends'))
const titles = computed(() => ({
  people: t('People', 'Osoby'), groups: t('Groups', 'Grupy'), invitations: t('Invitation links', 'Zaproszenia'), blocked: t('Blocked', 'Zablokowani'),
}))
const contact = (id: string) => friends.value.find(f => f.id === id)
const confirmation = ref<{ title: string, detail: string, perform: () => Promise<unknown> }>()
function ask(title: string, detail: string, perform: () => Promise<unknown>) {
  error.value = ''
  confirmation.value = { title, detail, perform }
  modal.value = 'confirm'
}
function close() {
  error.value = ''
  handle.value = ''
  modal.value = ''
  confirmation.value = undefined
}
function changed() {
  close()
  void reload()
}
function submit(work: () => Promise<unknown>, text = '') {
  void run(async () => {
    await work()
    changed()
    if (text) notify(text)
  })
}
function invite() {
  submit(() => api('/connections', 'POST', { handle: handle.value.trim().replace(/^@/,'') }),
    t('Invitation sent.', 'Zaproszenie wysłane.'))
}
function permission(person: Contact, deviceId?: string) {
  if (!data.value) return
  selected.value = { contact: person, revision: data.value.safetyRevision }
  device.value = deviceId
  modal.value = 'permission'
}
function group(entry?: Group) {
  editing.value = entry
  modal.value = 'group'
}
function block(person: Contact) {
  ask(t('Block @', 'Zablokować @') + person.handle + '?',
    t('This immediately ends the connection and permissions in both directions. Revoke any shared Open Links separately.',
      'Znajomość i uprawnienia w obu kierunkach natychmiast wygasną. Udostępnione linki unieważnij osobno.'),
    () => api('/blocks', 'POST', { handle: person.handle }))
}
</script>
<template>
  <div class="page-stack">
    <div class="split toolbar">
      <div class="stack">
        <h1>{{ t('Your connections', 'Twoje znajomości') }}</h1>
        <p>{{ t('Accepting an invitation shares desktop presence. Permissions start empty.', 'Przyjęcie zaproszenia udostępnia stan online komputera. Na początku nie ma uprawnień.') }}</p>
      </div>
      <div v-if="tab === 'people' || tab === 'invitations'" class="actions">
        <button class="primary" @click="modal = 'link'"><UserRoundPlus />{{ t('Friend Link','Link do znajomych') }}</button>
        <button v-if="tab === 'people'" class="outline" @click="modal = 'invite'; error = ''"><AtSign />{{ t('Invite a friend','Zaproś znajomego') }}</button>
      </div>
    </div>
    <div class="segments">
      <button v-for="(label,key) in titles" :key="key" :aria-pressed="tab === key" @click="tab = key">{{ label }}</button>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="!modal && error" class="error" role="alert">{{ error }}</p>
    <template v-if="data && tab === 'people'">
      <section v-if="pending.length" class="panel">
        <h2>{{ t('Invitations', 'Zaproszenia') }}</h2>
        <div v-for="person in pending" :key="person.id" class="split setting-row">
          <div class="inline">
            <div class="avatar">{{ person.displayName.slice(0,1).toUpperCase() }}</div>
            <div class="record-title">
              <strong>{{ person.displayName }}</strong>
              <small>@{{ person.handle }} · {{ person.status === 'sent' ? t('Sent', 'Wysłano') : t('Received', 'Otrzymano') }} {{ date(person.createdAt) }}</small>
            </div>
          </div>
          <div class="actions">
            <template v-if="person.status === 'received'">
              <button class="primary compact" :disabled="busy" @click="submit(() => api('/connections/' + person.id, 'PATCH', { accept: true }))"><Check />{{ t('Accept','Przyjmij') }}</button>
              <button class="outline compact" :disabled="busy" @click="submit(() => api('/connections/' + person.id, 'PATCH', { accept: false }))"><X />{{ t('Decline','Odrzuć') }}</button>
              <button class="danger compact" @click="block(person)">{{ t('Block','Zablokuj') }}</button>
            </template>
            <button v-else class="outline compact" :disabled="busy" @click="submit(() => api('/connections/' + person.id, 'DELETE'))">{{ t('Withdraw invitation', 'Wycofaj zaproszenie') }}</button>
          </div>
        </div>
      </section>
      <section v-if="!contacts.length" class="panel empty hero-empty">
        <span class="tile-icon"><UsersRound /></span>
        <h2>{{ t('Start with a handle', 'Zacznij od nazwy') }}</h2>
        <p>{{ t('Invite someone you know. Once you’re connected, you can share a few interactions on a desktop of your choice.', 'Zaproś kogoś, kogo znasz. Po połączeniu możecie udostępnić wybrane interakcje na swoich komputerach.') }}</p>
      </section>
      <div class="card-grid">
        <article v-for="person in friends" :key="person.id" class="panel form-stack person-card">
          <div class="split">
            <div class="inline">
              <span class="avatar">{{ person.displayName.slice(0,1).toUpperCase() }}</span>
              <div><h2>{{ person.displayName }}</h2><small>@{{ person.handle }}</small></div>
            </div>
            <span class="badge" :class="{ ok: person.online }"><span class="dot"></span>{{ person.online ? t('Desktop online','Online') : 'Offline' }}</span>
          </div>
          <p v-if="!person.grants.some(g => g.expiresAt > now)" class="small">{{ t('No active permissions. Each person chooses what to allow.', 'Brak aktywnych uprawnień. Każda osoba sama decyduje, na co pozwolić.') }}</p>
          <div v-for="grant in person.grants.filter(g => g.expiresAt > now)" :key="grant.id" class="scope-detail stack">
            <div class="split">
              <strong class="inline small">
                <ArrowDownLeft v-if="grant.direction === 'receive'" /><ArrowUpRight v-else />
                {{ grant.direction === 'receive' ? t('Receive on', 'Odbieraj na') : t('Send to', 'Wyślij do') }} {{ grant.label }}
              </strong>
              <small>{{ date(grant.expiresAt) }}</small>
            </div>
            <ScopeSummary :permissions="grant.allowed" />
            <small v-if="grant.allowFlows">{{ t('Flows allowed','Scenariusze dozwolone') }}</small>
            <small v-if="grant.permissions.length !== grant.allowed.length">{{ t('Some permissions are unavailable on this desktop.', 'Część uprawnień jest niedostępna na tym komputerze.') }}</small>
            <div class="actions">
              <button v-if="grant.direction === 'receive'" class="text-button small" @click="permission(person, grant.deviceId)">{{ t('Edit', 'Edytuj') }}</button>
              <RouterLink v-else class="inline small" :to="{ path: '/interactions', query: { grant: grant.id } }"><Send />{{ t('Send request', 'Wyślij prośbę') }}</RouterLink>
              <button class="text-button small" :disabled="busy" @click="submit(() => api('/permissions/' + grant.id, 'DELETE'), t('Permission revoked.', 'Cofnięto uprawnienia.'))">
                {{ t('Revoke permission', 'Cofnij uprawnienia') }}
              </button>
            </div>
          </div>
          <footer class="actions">
            <button class="tinted compact" @click="permission(person)"><ShieldCheck />{{ t('Allow requests', 'Zezwól na prośby') }}</button>
            <button class="ghost compact" @click="ask(t('Remove friend?', 'Usunąć znajomość?'), '@' + person.handle + ' · ' + t('All mutual permissions and requests will end.', 'Obustronne uprawnienia i prośby zostaną zakończone.'), () => api('/connections/' + person.id, 'DELETE'))">{{ t('Remove','Usuń') }}</button>
            <button class="danger compact" @click="block(person)"><Ban />{{ t('Block', 'Zablokuj') }}</button>
          </footer>
        </article>
      </div>
    </template>
    <template v-else-if="data && tab === 'groups'">
      <SharedGroupsPanel />
      <div class="split toolbar">
        <h2>{{ t('Private lists','Prywatne listy') }}</h2>
        <button v-if="friends.length" class="outline" @click="group()"><Plus />{{ t('New private list','Nowa lista prywatna') }}</button>
      </div>
      <section v-if="!data.groups.length" class="panel empty hero-empty">
        <span class="tile-icon"><UsersRound /></span>
        <h2>{{ t('Bring friends together', 'Zbierz znajomych') }}</h2>
        <p>{{ t('Send to up to five friends together. Each person grants permission separately.', 'Wyślij interakcję wspólnie do pięciu znajomych. Każda osoba nadaje uprawnienia osobno.') }}</p>
      </section>
      <div class="card-grid">
        <article v-for="entry in data.groups" :key="entry.id" class="panel form-stack person-card">
          <div class="inline"><span class="tile-icon"><UsersRound /></span><h2>{{ entry.label }}</h2></div>
          <div v-if="entry.connectionIds.length" class="chips">
            <span v-for="id in entry.connectionIds" :key="id">@{{ contact(id)?.handle }}</span>
          </div>
          <p v-else>{{ t('No members in this group.', 'W tej grupie nie ma osób.') }}</p>
          <footer class="actions">
            <RouterLink v-if="entry.connectionIds.length" class="button compact tinted" :to="{ path: '/interactions', query: { group: entry.id } }"><Send />{{ t('Send to group','Wyślij grupie') }}</RouterLink>
            <button v-if="friends.length" class="outline compact" @click="group(entry)">{{ t('Edit','Edytuj') }}</button>
            <button class="danger compact" @click="ask(t('Delete group?', 'Usunąć grupę?'), entry.label, () => api('/groups/' + entry.id, 'DELETE'))">{{ t('Delete','Usuń') }}</button>
          </footer>
        </article>
      </div>
    </template>
    <InvitationList v-else-if="data && tab === 'invitations'" />
    <BlockList v-else-if="data" :blocked="data.blocked" @changed="reload" />
    <InviteDialog v-if="modal === 'link'" @close="close" />
    <Modal v-if="modal === 'invite'" :title="t('Invite a friend', 'Zaproś znajomego')" @close="close">
      <form class="form-stack" @submit.prevent="invite">
        <label class="field">{{ t('Friend’s handle', 'Nazwa znajomego') }}
          <span class="input-with-icon"><AtSign /><input v-model.trim="handle" pattern="@?[a-zA-Z0-9_]{3,32}" required autocomplete="off" autocapitalize="off" placeholder="alex" /></span>
        </label>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button class="primary" :disabled="busy">{{ t('Send invitation', 'Wyślij zaproszenie') }}</button>
      </form>
    </Modal>
    <GrantDialog v-if="modal === 'permission' && selected" :contact="selected.contact" :safety-revision="selected.revision" :device="device" @close="close" @changed="changed" />
    <GroupDialog v-if="modal === 'group'" :friends="friends" :group="editing" @close="close" @changed="changed" />
    <Modal v-if="modal === 'confirm' && confirmation" :title="confirmation.title" @close="close">
      <div class="form-stack">
        <p>{{ confirmation.detail }}</p>
        <p v-if="error" role="alert" class="error">{{ error }}</p>
        <div class="modal-actions">
          <button class="outline" @click="close">{{ t('Cancel','Anuluj') }}</button>
          <button class="danger-fill" :disabled="busy" @click="submit(confirmation.perform)">{{ t('Confirm', 'Potwierdź') }}</button>
        </div>
      </div>
    </Modal>
  </div>
</template>
