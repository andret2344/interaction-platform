<script setup lang="ts">
import { t } from '../localization'
import { member, stopFeedback } from '../state'

defineProps<{ embedded?: boolean }>()
</script>

<template>
  <p v-if="stopFeedback === 'unconfirmed'" class="stop-feedback stop-failed" role="alert">
    {{ t('Stop is unconfirmed. Use Emergency stop on the receiving desktop now.',
      'Brak potwierdzenia. Użyj przycisku Zatrzymaj wszystko na komputerze odbiorcy.') }}
  </p>
  <p v-else-if="stopFeedback === 'pending'" class="stop-feedback" role="status">
    {{ t('Waiting for Stop confirmation. You can stop locally on the desktop.', 'Czekamy na potwierdzenie. Możesz zatrzymać wszystko lokalnie na komputerze.') }}
  </p>
  <p v-else-if="embedded && member?.paused && member.linksSuspended" class="stop-feedback" role="status">
    {{ t('Interactions paused. Open Links are off.', 'Interakcje wstrzymane. Otwarte linki są wyłączone.') }}
  </p>
</template>
