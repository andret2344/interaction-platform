import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { live } from './api'

vi.mock('./localization', () => ({ errorText: (key: string) => key }))

// Deliberately never finish the close handshake. The browser can wait for the
// peer long after the application must stop trusting its old connection.
class DelayedSocket {
  static all: DelayedSocket[] = []
  onopen?: () => void
  onmessage?: (event: { data: unknown }) => void
  onclose?: () => void
  onerror?: () => void
  close = vi.fn()
  send = vi.fn()
  constructor() { DelayedSocket.all.push(this) }
  state(seq = 1, extra = {}) {
    this.onmessage?.({ data: JSON.stringify({
      v: 1, type: 'state', seq, serverTime: Math.floor(Date.now() / 1000), data: { role: 'guest' }, ...extra,
    }) })
  }
}
let events: EventTarget
const receive = vi.fn()
const terminal = vi.fn()
let stream: ReturnType<typeof live>
async function open() {
  stream = live('guest', receive, 'test', terminal)
  await vi.advanceTimersByTimeAsync(0)
  const first = DelayedSocket.all[0]
  first.onopen?.()
  first.state()
  expect(stream.connected.value).toBe(true)
  expect(receive).toHaveBeenCalledOnce()
  return first
}

describe('browser snapshot lifetime', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    events = new EventTarget()
    vi.stubGlobal('window', Object.assign(events, { setTimeout, clearTimeout }))
    vi.stubGlobal('document', events)
    vi.stubGlobal('location', { host: '127.0.0.1:5173', protocol: 'http:' })
    vi.stubGlobal('WebSocket', DelayedSocket)
    vi.stubGlobal('fetch', vi.fn(async () => ({
      ok: true, json: async () => ({ ticket: 't_' + 'a'.repeat(43), expiresIn: 15, version: 1 }),
    })))
  })
  afterEach(() => {
    stream?.close()
    DelayedSocket.all = []
    vi.useRealTimers()
    vi.unstubAllGlobals()
    vi.clearAllMocks()
  })

  it('invalidates an unresponsive connection before the network close completes', async () => {
    const first = await open()
    const oldData = first.onmessage
    const oldClose = first.onclose
    await vi.advanceTimersByTimeAsync(6500)
    expect(stream.connected.value).toBe(false)
    expect(first.close).toHaveBeenCalledOnce()
    await vi.advanceTimersByTimeAsync(710)
    const second = DelayedSocket.all[1]
    second.onopen?.()
    second.state()
    expect(stream.connected.value).toBe(true)
    oldClose?.()
    oldData?.({ data: JSON.stringify({ v: 1, type: 'error', error: 'link_revoked' }) })
    await vi.advanceTimersByTimeAsync(1000)
    expect(fetch).toHaveBeenCalledTimes(2)
    expect(receive).toHaveBeenCalledTimes(2)
    expect(terminal).not.toHaveBeenCalled()
    expect(stream.connected.value).toBe(true)
  })

  it('rejects a buffered state after sleep even before timers run', async () => {
    const first = await open()
    vi.setSystemTime(Date.now() + 7000)
    first.state(2)
    expect(receive).toHaveBeenCalledOnce()
    expect(stream.connected.value).toBe(false)
  })

  it('rechecks freshness on a user action and on page restoration without waiting for the timer', async () => {
    await open()
    vi.setSystemTime(Date.now() + 7000)
    expect(stream.current()).toBe(false)
    await vi.advanceTimersByTimeAsync(710)
    const second = DelayedSocket.all[1]
    second.onopen?.()
    second.state()
    expect(stream.current()).toBe(true)
    vi.setSystemTime(Date.now() - 15000)
    events.dispatchEvent(new Event('pageshow'))
    expect(stream.connected.value).toBe(false)
    expect(second.close).toHaveBeenCalledOnce()
  })

  it('rejects a frame over the byte limit even when its JavaScript string is shorter', async () => {
    const first = await open()
    first.state(2, { extra: 'ą'.repeat(65536) })
    expect(stream.connected.value).toBe(false)
    expect(receive).toHaveBeenCalledOnce()
  })

  it('does not open a new socket if the session ended while a ticket was pending', async () => {
    stream = live('guest', receive, 'test', terminal)
    stream.close()
    await vi.advanceTimersByTimeAsync(8000)
    expect(DelayedSocket.all).toHaveLength(0)
    expect(vi.getTimerCount()).toBe(0)
  })

  it('does not pass the wrong credential type into a socket', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(new Response(JSON.stringify({ ticket: 'invalid', version: 1 })))
    stream = live('guest', receive, 'test', terminal)
    await vi.advanceTimersByTimeAsync(5)
    expect(DelayedSocket.all).toHaveLength(0)
    expect(stream.connected.value).toBe(false)
  })

  it('loses live presence on an offline event and cancels recovery on local exit', async () => {
    const first = await open()
    events.dispatchEvent(new Event('offline'))
    expect(stream.connected.value).toBe(false)
    stream.close()
    await vi.advanceTimersByTimeAsync(16000)
    expect(first.close).toHaveBeenCalledOnce()
    expect(fetch).toHaveBeenCalledOnce()
    expect(vi.getTimerCount()).toBe(0)
  })

  it.each([
    { seq: 1 }, { seq: 3 }, { v: 2 }, { data: { role: 'member' } }, { serverTime: 0 },
  ])('disconnects on invalid state %j with no ACK', async frame => {
    const first = await open()
    first.state(2, frame)
    expect(stream.connected.value).toBe(false)
    expect(first.send).toHaveBeenCalledTimes(2) // auth and the original ACK
    expect(receive).toHaveBeenCalledOnce()
  })

  it('never retries a revoked visit or accepts a late frame', async () => {
    const first = await open()
    first.onmessage?.({ data: JSON.stringify({ v: 1, type: 'error', error: 'link_revoked' }) })
    first.state(2)
    await vi.advanceTimersByTimeAsync(16000)
    expect(stream.connected.value).toBe(false)
    expect(terminal).toHaveBeenCalledExactlyOnceWith('link_revoked')
    expect(fetch).toHaveBeenCalledOnce()
    expect(receive).toHaveBeenCalledOnce()
  })
})
