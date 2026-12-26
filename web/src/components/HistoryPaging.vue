<script setup lang="ts">
import { ChevronLeft, ChevronRight, ChevronsLeft } from '@lucide/vue'
import { t } from '../localization'
import type { PageDirection } from '../resources'

defineProps<{ page: number, next?: string | null }>()
defineEmits<{ move: [direction: PageDirection] }>()
</script>

<template>
  <nav v-if="page > 1 || next" class="history-paging" :aria-label="t('History pages', 'Strony historii')">
    <button v-if="page > 1" class="outline compact" @click="$emit('move', 'newer')">
      <ChevronLeft aria-hidden="true" />{{ t('Newer', 'Nowsze') }}
    </button>
    <button v-if="page > 2" class="text-button compact" @click="$emit('move', 'latest')">
      <ChevronsLeft aria-hidden="true" />{{ t('Latest', 'Najnowsze') }}
    </button>
    <button v-if="next" class="outline compact older" @click="$emit('move', 'older')">
      {{ t('Older', 'Starsze') }}<ChevronRight aria-hidden="true" />
    </button>
  </nav>
</template>

<style scoped>
.history-paging { display:flex; flex-wrap:wrap; align-items:center; gap:8px; border-top:1px solid var(--line); margin-top:20px; padding-top:16px }
.history-paging .older { margin-left:auto }
</style>
