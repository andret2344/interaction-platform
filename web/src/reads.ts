type Read = () => Promise<void>

/** Keep background reads from occupying every browser or PHP connection. Writes never use this queue. */
export function readPool(limit: number) {
  let running = 0
  const queue: Array<() => void> = []
  return async (read: Read) => {
    if (running < limit) running++
    else await new Promise<void>(start => queue.push(start))
    try {
      await read()
    } finally {
      const next = queue.shift()
      if (next) next()
      else running--
    }
  }
}

/**
 * A burst before a read starts needs one fetch. A change during a fetch needs one more.
 * Keep results and errors out of views that have been replaced, including after logout.
 */
export function latestRead<T>(read: () => Promise<T>, apply: (data: T) => void, active: () => boolean,
    schedule: (read: Read) => Promise<void> = read => read()) {
  let pending: Promise<void> | undefined
  let dirty = false
  async function load() {
    dirty = false
    if (!active()) return
    try {
      const result = await read()
      if (active() && !dirty) apply(result)
    } catch (e) {
      if (active() && !dirty) throw e
    }
  }
  async function drain() {
    // Defer one microtask so simultaneous invalidations share the same promise.
    await Promise.resolve()
    try {
      while (active() && dirty) await schedule(load)
    } finally {
      pending = undefined
    }
  }
  return () => {
    dirty = true
    return pending ??= drain()
  }
}
