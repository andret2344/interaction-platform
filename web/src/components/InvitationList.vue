<script setup lang="ts">
import { computed } from 'vue'
import { api, useClock, useTask } from '../api'
import { useResource } from '../resources'
import { date, t } from '../localization'
import type { Invitation } from '../invitations'
import LoadState from './LoadState.vue'

const now = useClock(5)
const { data, failure, reload } = useResource<{ invitations: Invitation[] }>('/invitations')
const { busy, error, run } = useTask()
const states = computed(() => ({
  active: t('Active', 'Aktywny'), used: t('Used up','Wykorzystany'), expired: t('Expired','Wygasł'), revoked: t('Revoked','Cofnięty'),
}))
function status(link: Invitation) {
  return link.state === 'active' && link.expiresAt && link.expiresAt <= now.value ? 'expired' : link.state
}
function revoke(link: Invitation) {
  void run(async () => {
    await api('/invitations/' + link.id, 'DELETE')
    await reload()
  })
}
</script>
<template>
  <section class="panel form-stack">
    <h2>{{ t('Invitation links', 'Linki z zaproszeniami') }}</h2>
    <p>{{ t('Revoking a link prevents new joins. Existing friendships and memberships stay in place.',
      'Unieważnienie linku uniemożliwi dołączanie kolejnym osobom. Obecne znajomości i członkostwa pozostaną bez zmian.') }}</p>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <p v-if="data && !data.invitations.length" class="empty">{{ t('You have no invitations yet.', 'Nie masz jeszcze zaproszeń.') }}</p>
    <article v-for="link in data?.invitations" :key="link.id" class="split setting-row">
      <div class="stack">
        <strong>{{ link.label }}</strong>
        <small>{{ link.group || t('Friend Link', 'Link do znajomych') }} · @{{ link.handle }} · {{ date(link.createdAt,true) }}</small>
        <small>{{ t('Uses', 'Użycia') }} {{ link.uses }} / {{ link.maxUses ?? '∞' }} ·
          {{ link.expiresAt ? date(link.expiresAt,true) : t('No expiry', 'Bez daty ważności') }}</small>
      </div>
      <span class="badge" :class="{ ok: status(link) === 'active' }">{{ states[status(link)] }}</span>
      <button v-if="status(link) === 'active'" class="danger compact" :disabled="busy" @click="revoke(link)">{{ t('Revoke link', 'Unieważnij link') }}</button>
    </article>
  </section>
</template>
