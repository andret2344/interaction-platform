<script setup lang="ts" generic="T">
import { computed, nextTick, ref } from 'vue'
import { ChevronLeft, ChevronRight, ChevronsLeft } from '@lucide/vue'
import { t } from '../localization'
import { useResource } from '../resources'
import LoadState from './LoadState.vue'

const props = defineProps<{ title: string, path: string, embedded?: boolean }>()
defineSlots<{ default(props: { items: T[], reload: () => Promise<void> }): unknown }>()
const trail = ref<string[]>([])
const heading = ref<HTMLElement>()
const url = computed(() => {
  const before = trail.value.at(-1)
  const separator = props.path.includes('?') ? '&' : '?'
  return before ? props.path + separator + 'before=' + encodeURIComponent(before) : props.path
})
const { data, failure, reload } = useResource<{ entries: T[], next: string | null }>(url)
async function move(to: 'latest' | 'newer' | 'older') {
  if (to === 'latest') trail.value = []
  else if (to === 'newer') trail.value.pop()
  else if (data.value?.next) trail.value.push(data.value.next)
  await nextTick()
  heading.value?.focus({ preventScroll: true })
  heading.value?.scrollIntoView({ block: 'start' })
}
</script>

<template>
  <section :class="{ panel: !embedded }">
    <div class="history-head">
      <component :is="embedded ? 'h3' : 'h2'" ref="heading" tabindex="-1">
        {{ title }}<template v-if="trail.length"> · {{ t('Page', 'Strona') }} {{ trail.length + 1 }}</template>
      </component>
      <button v-if="trail.length > 1" class="text-button" @click="move('latest')">
        <ChevronsLeft aria-hidden="true" />{{ t('Latest', 'Najnowsze') }}
      </button>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <template v-if="data">
      <p v-if="!data.entries.length && trail.length" class="empty">{{ t('No older entries remain.', 'Nie ma już starszych wpisów.') }}</p>
      <slot v-else :items="data.entries" :reload="reload" />
    </template>
    <nav v-if="trail.length || data?.next" class="history-paging" :aria-label="t('History pages', 'Strony historii')">
      <button v-if="trail.length" class="outline compact" @click="move('newer')">
        <ChevronLeft aria-hidden="true" />{{ t('Newer', 'Nowsze') }}
      </button>
      <button v-if="data?.next" class="outline compact older" @click="move('older')">
        {{ t('Older', 'Starsze') }}<ChevronRight aria-hidden="true" />
      </button>
    </nav>
  </section>
</template>

<style scoped>
.history-head,.history-paging { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:8px }
.history-head :is(h2,h3) { scroll-margin-top:100px }
.history-paging { border-top:1px solid var(--line); margin-top:20px; padding-top:16px }
.history-paging .older { margin-left:auto }
</style>
