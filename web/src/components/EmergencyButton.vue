<script setup lang="ts">
import { OctagonAlert } from '@lucide/vue'
import { t } from '../localization'
import { safety } from '../state'

defineProps<{ compact?: boolean }>()
</script>

<template>
  <button type="button" class="danger stop-button" :class="{ 'compact-stop': compact }"
    :aria-label="compact ? t('Emergency stop', 'Stop · Zatrzymaj wszystko') : undefined"
    :title="t('Emergency stop', 'Zatrzymaj wszystko')" @click="safety('emergency_stop')">
    <OctagonAlert /><span class="stop-long">{{ t('Emergency stop', 'Zatrzymaj wszystko') }}</span><span class="stop-short">Stop</span>
  </button>
</template>
