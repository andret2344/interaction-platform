import { onScopeDispose, ref, shallowRef, watch } from 'vue'
import { api, message } from './api'
import { member, revision } from './state'
import { latestRead, readPool } from './reads'

const background = readPool(2)

export function useResource<T>(path: string) {
  const data = shallowRef<T>()
  const failure = ref('')
  const sessionId = member.value?.sessionId
  let disposed = false
  const active = () => !disposed && !!sessionId && member.value?.sessionId === sessionId
  const read = latestRead(() => api<T>(path), result => {
    data.value = result
    failure.value = ''
  }, active, background)
  async function reload() {
    try { await read() }
    catch (e) { if (active()) failure.value = message(e) }
  }
  watch(revision, reload, { immediate: true })
  onScopeDispose(() => { disposed = true })
  return { data, failure, reload }
}
