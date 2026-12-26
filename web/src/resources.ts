import { onScopeDispose, ref, shallowRef, toValue, watch, type MaybeRefOrGetter } from 'vue'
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
