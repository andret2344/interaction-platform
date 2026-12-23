<script setup lang="ts">
import { RefreshCw } from '@lucide/vue'
import { t } from '../localization'
defineProps<{ failure: string, loaded: boolean }>()
defineEmits<{ retry: [] }>()
</script>

<template>
  <div v-if="failure" class="error split" role="alert">
    <span>{{ failure }} {{ loaded ? t('Showing the last update.', 'Wyświetlono ostatnią aktualizację.') : '' }}</span>
    <button class="outline compact" @click="$emit('retry')"><RefreshCw />{{ t('Retry', 'Ponów') }}</button>
  </div>
  <p v-else-if="!loaded" class="empty inline" role="status"><span class="spinner"></span>{{ t('Loading…', 'Wczytywanie…') }}</p>
</template>
