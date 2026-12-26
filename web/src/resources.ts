import { computed, nextTick, onScopeDispose, ref, shallowRef, toValue, watch, type MaybeRefOrGetter } from 'vue'
import { api, message } from './api'
import { member, revision } from './state'
import { latestRead, readPool } from './reads'

const background = readPool(2)

export function useResource<T>(path: MaybeRefOrGetter<string>) {
  const data = shallowRef<T>()
  const failure = ref('')
  const sessionId = member.value?.sessionId
  let disposed = false
  const active = () => !disposed && !!sessionId && member.value?.sessionId === sessionId
  const read = latestRead(() => api<T>(toValue(path)), result => {
    data.value = result
    failure.value = ''
  }, active, background)
  async function reload() {
    const url = toValue(path)
    try { await read() }
    catch (e) { if (active() && url === toValue(path)) failure.value = message(e) }
  }
  watch([revision, () => toValue(path)], ([, url], [, previous]) => {
    // Keep a background refresh visible, but never show results from a different page.
    if (url !== previous) {
      data.value = undefined
      failure.value = ''
    }
    void reload()
  }, { immediate: true, flush: 'sync' })
  onScopeDispose(() => { disposed = true })
  return { data, failure, reload }
}

export type PageDirection = 'latest' | 'newer' | 'older'

/** Reuse only the cursors issued for this view. A filter change always starts at the top. */
export function usePages<T>(path: MaybeRefOrGetter<string>) {
  const trail = ref<string[]>([])
  const heading = ref<HTMLElement>()
  const page = computed(() => trail.value.length + 1)
  watch(() => toValue(path), () => { trail.value = [] }, { flush: 'sync' })
  const url = computed(() => {
    const base = toValue(path)
    const before = trail.value.at(-1)
    if (!before) return base
    return base + (base.includes('?') ? '&' : '?') + 'before=' + encodeURIComponent(before)
  })
  const resource = useResource<T & { next?: string | null }>(url)
  async function move(to: PageDirection) {
    if (to === 'latest') trail.value = []
    else if (to === 'newer') trail.value.pop()
    else if (resource.data.value?.next) trail.value.push(resource.data.value.next)
    else return
    await nextTick()
    heading.value?.focus({ preventScroll: true })
    heading.value?.scrollIntoView({ block: 'start' })
  }
  return { ...resource, heading, page, move }
}
