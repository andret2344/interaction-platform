import { describe, expect, it, vi } from 'vitest'
import { latestRead, readPool } from './reads'

function gate<T>() {
  let release!: (value: T) => void
  const promise = new Promise<T>(resolve => { release = resolve })
  return { promise, release }
}

describe('background profile and resource reads', () => {
  it('coalesces a burst and discards a result superseded while in flight', async () => {
    const first = gate<string>()
    const load = vi.fn(async () => 'current').mockReturnValueOnce(first.promise)
    const apply = vi.fn()
    const reload = latestRead(load, apply, () => true)
    const a = reload()
    expect(reload()).toBe(a)
    await Promise.resolve()
    expect(load).toHaveBeenCalledTimes(1)
    for (let i = 0; i < 12; i++) expect(reload()).toBe(a)
    first.release('superseded')
    await a
    expect(load).toHaveBeenCalledTimes(2)
    expect(apply).toHaveBeenCalledExactlyOnceWith('current')
  })

  it('reports the final error and supports a later retry', async () => {
    const load = vi.fn(async () => 2).mockRejectedValueOnce(new Error('offline'))
    const apply = vi.fn()
    const reload = latestRead(load, apply, () => true)
    await expect(reload()).rejects.toThrow('offline')
    await reload()
    expect(apply).toHaveBeenCalledExactlyOnceWith(2)
  })

  it('bounds simultaneous reads and starts queued work with the latest settings', async () => {
    const pool = readPool(2)
    const first = gate<string>()
    const second = gate<string>()
    const load = vi.fn(async () => 'latest')
    const third = latestRead(load, vi.fn(), () => true, pool)
    const a = latestRead(() => first.promise, vi.fn(), () => true, pool)()
    const b = latestRead(() => second.promise, vi.fn(), () => true, pool)()
    const c = third()
    await Promise.resolve()
    expect(load).not.toHaveBeenCalled()
    expect(third()).toBe(c)
    second.release('second')
    await Promise.all([b,c])
    expect(load).toHaveBeenCalledTimes(1)
    first.release('first')
    await a
  })

  it('ignores a late response and drops queued requests on navigation or session replacement', async () => {
    const pool = readPool(1)
    const first = gate<string>()
    const apply = vi.fn()
    const queued = vi.fn(async () => 'unreachable')
    let session = 'one'
    const active = () => session === 'one'
    const old = latestRead(() => first.promise, apply, active, pool)
    const next = latestRead(queued, apply, active, pool)
    const a = old()
    const b = next()
    await Promise.resolve()
    session = 'two'
    first.release('old')
    await Promise.all([a,b])
    await old()
    expect(queued).not.toHaveBeenCalled()
    expect(apply).not.toHaveBeenCalled()
  })
})
