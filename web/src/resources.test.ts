import { effectScope, ref } from 'vue'
import { expect, it, vi } from 'vitest'
import { usePages, useResource } from './resources'
import { api } from './api'
import { revision } from './state'

vi.mock('./api', () => ({ api: vi.fn(), message: () => 'Unavailable' }))
vi.mock('./state', async () => {
  const { ref } = await import('vue')
  return { member: ref({ sessionId: 'current' }), revision: ref(0) }
})

it('keeps cursors within their filter and clears a previous history on a scope change', async () => {
  const scope = effectScope()
  const path = ref('/links?view=all')
  const load = vi.mocked(api).mockReset()
  const result = scope.run(() => usePages<{ links: string[] }>(path))!
  const first = { links: ['first'], next: 'a+b' }
  const second = { links: ['second'], next: 'c' }
  const third = { links: ['third'], next: null }
  try {
    load.mockResolvedValueOnce(first)
    await result.reload()
    async function move(to: 'older' | 'newer' | 'latest', response: typeof first | typeof third, expected: string) {
      load.mockResolvedValueOnce(response)
      const moved = result.move(to)
      expect(result.data.value).toBeUndefined()
      await Promise.all([moved, result.reload()])
      expect(load).toHaveBeenLastCalledWith(expected)
      expect(result.data.value).toEqual(response)
    }
    await move('older', second, '/links?view=all&before=a%2Bb')
    await move('older', third, '/links?view=all&before=c')
    await result.move('older')
    expect(result.page.value).toBe(3)
    expect(load).toHaveBeenCalledTimes(3)
    await move('newer', second, '/links?view=all&before=a%2Bb')
    await move('latest', first, path.value)
    await move('older', second, '/links?view=all&before=a%2Bb')
    load.mockResolvedValueOnce({ links: [] })
    path.value = '/links?view=current'
    expect(result.data.value).toBeUndefined()
    expect(result.page.value).toBe(1)
    await result.reload()
    expect(load).toHaveBeenLastCalledWith(path.value)
    expect(load).toHaveBeenCalledTimes(7)
  } finally { scope.stop() }
})

it('clears the last page on navigation and ignores a late refresh from a previous page', async () => {
  const scope = effectScope()
  const path = ref('/first')
  const load = vi.mocked(api).mockReset()
  load.mockResolvedValueOnce('page one')
  const result = scope.run(() => useResource<string>(path))!
  try {
    await result.reload()
    expect(result.data.value).toBe('page one')
    let reject!: () => void
    load.mockImplementationOnce(() => new Promise((_, no) => { reject = () => no(new Error()) }))
    revision.value++
    await Promise.resolve()
    expect(result.data.value).toBe('page one')
    path.value = '/second'
    expect(result.data.value).toBeUndefined()
    load.mockResolvedValueOnce('page two')
    reject()
    await result.reload()
    expect(load).toHaveBeenLastCalledWith('/second')
    expect(result.data.value).toBe('page two')
    expect(result.failure.value).toBe('')
    load.mockRejectedValueOnce(new Error())
    await result.reload()
    expect(result.failure.value).toBe('Unavailable')
    expect(result.data.value).toBe('page two')
    path.value = '/first'
    expect(result.data.value).toBeUndefined()
    expect(result.failure.value).toBe('')
  } finally { scope.stop() }
  await Promise.resolve()
  expect(load).toHaveBeenCalledTimes(4)
})

it('does not briefly show an older response after navigating twice', async () => {
  const scope = effectScope()
  const path = ref('/latest')
  const load = vi.mocked(api).mockReset()
  let release!: () => void
  load.mockImplementationOnce(() => new Promise(resolve => { release = () => resolve('stale') }))
  const result = scope.run(() => useResource<string>(path))!
  try {
    await Promise.resolve()
    path.value = '/next'
    path.value = '/latest'
    load.mockImplementationOnce(async () => {
      expect(result.data.value).toBeUndefined()
      return 'fresh'
    })
    release()
    await result.reload()
    expect(result.data.value).toBe('fresh')
    expect(load).toHaveBeenCalledTimes(2)
    expect(load).toHaveBeenLastCalledWith('/latest')
  } finally { scope.stop() }
})
