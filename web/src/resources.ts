import { onScopeDispose, ref, shallowRef, watch } from 'vue'
import { api, message } from './api'
import { revision } from './state'

/** Invalidate outstanding reads on navigation or a more recent snapshot. */
export function useResource<T>(path: string) {
  const data = shallowRef<T>()
  const failure = ref('')
  let generation = 0
  async function reload() {
    const current = ++generation
    try {
      const result = await api<T>(path)
      if (current === generation) {
        data.value = result
        failure.value = ''
      }
    } catch (e) {
      if (current === generation) failure.value = message(e)
    }
  }
  watch(revision, reload, { immediate: true })
  onScopeDispose(() => { generation++ })
  return { data, failure, reload }
}
