<script setup lang="ts" generic="T">
import { t } from '../localization'
import { usePages } from '../resources'
import HistoryPaging from './HistoryPaging.vue'
import LoadState from './LoadState.vue'

const props = defineProps<{ title: string, path: string, embedded?: boolean }>()
defineSlots<{ default(props: { items: T[], reload: () => Promise<void> }): unknown }>()
const { data, failure, reload, heading, page, move } = usePages<{ entries: T[] }>(() => props.path)
</script>

<template>
  <section :class="{ panel: !embedded }">
    <component :is="embedded ? 'h3' : 'h2'" ref="heading" class="history-head" tabindex="-1">
      {{ title }}<template v-if="page > 1"> · {{ t('Page', 'Strona') }} {{ page }}</template>
    </component>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <template v-if="data">
      <p v-if="!data.entries.length && page > 1" class="empty">{{ t('No older entries remain.', 'Nie ma już starszych wpisów.') }}</p>
      <slot v-else :items="data.entries" :reload="reload" />
    </template>
    <HistoryPaging :page="page" :next="data?.next" @move="move" />
  </section>
</template>

<style scoped>
.history-head { scroll-margin-top:100px }
</style>
