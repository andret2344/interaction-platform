<script setup lang="ts">
import { ref } from 'vue'
import { Link2 } from '@lucide/vue'
import { api, ApiError, useTask } from '../api'
import { t } from '../localization'
import { validInvitation, type SharedGroup } from '../invitations'
import Modal from './Modal.vue'
import CopyValue from './CopyValue.vue'
import LinkLifetime from './LinkLifetime.vue'

const props = defineProps<{ group?: SharedGroup }>()
const emit = defineEmits<{ close: [] }>()
const { busy, error, run } = useTask()
const label = ref(props.group?.label ?? t('Let’s be friends', 'Zostańmy znajomymi'))
const url = ref('')
const expires = ref<number | null>(null)
const uses = ref<number | null>(null)
function create() {
  void run(async () => {
    const group = props.group
    const receipt = await api<{ url: string }>('/invitations', 'POST', {
      kind: group ? 'group' : 'friend', groupId: group?.id, label: label.value,
      expiresIn: expires.value, maxUses: uses.value,
    })
    const prefix = location.origin + '/invite#'
    if (!receipt.url.startsWith(prefix + (group ? 'j_' : 'f_')) || !validInvitation(receipt.url.slice(prefix.length)))
      throw new ApiError('invalid_snapshot')
    url.value = receipt.url
  })
}
</script>
<template>
  <Modal :title="group ? t('Group Link', 'Link do grupy') : t('Friend Link', 'Link do znajomych')" @close="!busy && emit('close')">
    <div v-if="url" class="form-stack">
      <p>{{ t('Copy this private link now. You can revoke it later in Connections.', 'Skopiuj teraz ten prywatny link. Możesz go później unieważnić w sekcji Znajomi.') }}</p>
      <CopyValue :value="url" :label="t('Invitation link', 'Link z zaproszeniem')" share />
      <button class="primary" @click="emit('close')">{{ t('Done', 'Gotowe') }}</button>
    </div>
    <form v-else class="form-stack" @submit.prevent="create">
      <p>{{ group ? t('Anyone with the link can join', 'Każdy z linkiem może dołączyć do grupy') :
        t('Anyone with the link can become your friend.', 'Każdy z linkiem może zostać Twoim znajomym.') }} <strong v-if="group">{{ group.label }}</strong></p>
      <p class="notice">{{ t('No interaction permissions are shared.', 'Nie przyznajesz uprawnień do interakcji.') }}</p>
      <label class="field">{{ t('Invitation label', 'Nazwa zaproszenia') }}<input v-model.trim="label" maxlength="60" required /></label>
      <LinkLifetime v-model:expires="expires" v-model:uses="uses" />
      <button class="primary" :disabled="busy || !label"><Link2 />{{ t('Create link', 'Utwórz link') }}</button>
      <p v-if="error" role="alert" class="error">{{ error }}</p>
    </form>
  </Modal>
</template>
