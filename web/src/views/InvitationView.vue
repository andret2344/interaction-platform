<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { ShieldCheck, UserRoundPlus, UsersRound } from '@lucide/vue'
import { api, message, useTask } from '../api'
import { date, t, usePageTitle } from '../localization'
import { member, notify } from '../state'
import { invitationRevision, invitationToken, forgetInvitation, type Preview } from '../invitations'
import Brand from '../components/Brand.vue'
import Preferences from '../components/Preferences.vue'
import DesktopOffer from '../components/DesktopOffer.vue'

const router = useRouter()
const preview = ref<Preview>()
const failure = ref('')
const { busy, error, run } = useTask()
const group = computed(() => preview.value?.kind === 'group')
const own = computed(() => !!member.value && member.value.handle.toLowerCase() === preview.value?.handle.toLowerCase())
usePageTitle(() => t('Invitation', 'Zaproszenie'))
watch(invitationRevision, async (revision, _, cleanup) => {
  let active = true
  cleanup(() => { active = false })
  preview.value = undefined
  failure.value = error.value = ''
  const token = invitationToken()
  if (!token) {
    failure.value = t('Open the complete invitation link again.', 'Otwórz ponownie pełny link z zaproszeniem.')
    return
  }
  try {
    const data = await api<Preview>('/invitations/preview', 'POST', { token })
    if (active && revision === invitationRevision.value) preview.value = data
  } catch (e) {
    if (active) failure.value = message(e)
  }
}, { immediate: true })
const prepareDesktop = () => api('/invitations/handoff', 'POST', { token: invitationToken() })
function accept() {
  const token = invitationToken()
  const current = preview.value
  if (!current || !member.value || !token || own.value) return
  void run(async () => {
    const result = await api<{ joined: boolean }>('/invitations/accept', 'POST', { token })
    if (invitationToken() !== token) return
    forgetInvitation()
    await router.replace({ path: '/connections', query: current.kind === 'group' ? { tab: 'groups' } : {} })
    notify(!result.joined ? t('You’re already connected.', 'Jesteście już połączeni.') :
      current.kind === 'group' ? t('You joined the group.', 'Dołączono do grupy.') : t('You’re now friends.', 'Jesteście teraz znajomymi.'))
  })
}
function close() {
  forgetInvitation()
  void router.replace(member.value ? '/connections' : '/login')
}
</script>
<template>
  <div :class="member ? 'page-stack' : 'centered-page'">
    <div v-if="!member" class="inline"><Brand /><Preferences /></div>
    <section class="panel form-stack invite-landing">
      <template v-if="preview">
        <span class="tile-icon"><UsersRound v-if="group" /><UserRoundPlus v-else /></span>
        <h1>{{ group ? t('Group invitation', 'Zaproszenie do grupy') : t('Friend invitation', 'Zaproszenie do znajomych') }}</h1>
        <p v-if="own" role="status">{{ t('This is your invitation. Share the original link with someone else.',
          'To Twoje zaproszenie. Udostępnij oryginalny link innej osobie.') }}</p>
        <p v-else><strong>{{ preview.displayName }}</strong> @{{ preview.handle }}
          {{ group ? t('invites you to join', 'zaprasza Cię do grupy') : t('would like to be your friend.', 'chce dodać Cię do znajomych.') }}
          <strong v-if="group">{{ preview.group }}</strong>
        </p>
        <p>{{ preview.label }}</p>
        <small v-if="preview.expiresAt">{{ t('Expires', 'Wygasa') }} {{ date(preview.expiresAt,true) }}</small>
        <p v-if="!own" class="notice"><ShieldCheck />{{ group ?
          t('Members will see your name and handle. Joining grants no interaction permissions.', 'Członkowie zobaczą Twoje imię i nazwę użytkownika. Dołączenie nie przyznaje uprawnień do interakcji.') :
          t('Friends see your availability. You choose separately what they may send.', 'Znajomi widzą Twoją dostępność. Osobno wybierasz, co mogą wysyłać.') }}</p>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <template v-if="member">
          <small>{{ t('Signed in as', 'Zalogowano jako') }} @{{ member.handle }}</small>
          <button v-if="!own" class="primary" :disabled="busy" @click="accept">{{ group ? t('Join group', 'Dołącz do grupy') : t('Accept invitation', 'Przyjmij zaproszenie') }}</button>
        </template>
        <div v-else class="actions">
          <RouterLink class="button primary" :to="{ path:'/login', query:{ next:'/invite' } }">{{ t('Sign in', 'Zaloguj się') }}</RouterLink>
          <RouterLink class="button outline" :to="{ path:'/register', query:{ next:'/invite' } }">{{ t('Create an account', 'Utwórz konto') }}</RouterLink>
        </div>
        <DesktopOffer :key="invitationRevision" :prepare="prepareDesktop" />
      </template>
      <template v-else-if="failure">
        <h1>{{ t('Invitation unavailable', 'Zaproszenie niedostępne') }}</h1>
        <p class="error" role="alert">{{ failure }}</p>
      </template>
      <p v-else role="status">{{ t('Checking invitation…', 'Sprawdzanie zaproszenia…') }}</p>
      <button class="outline" :disabled="busy" @click="close">{{ t('Dismiss', 'Zamknij') }}</button>
    </section>
  </div>
</template>
<style scoped>
.invite-landing { width: min(100%, 32rem); margin-inline: auto; overflow-wrap: anywhere; text-align: start; }
</style>
