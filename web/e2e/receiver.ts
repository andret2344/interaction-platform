import { connect, createServer, type Socket } from 'node:net'
import { once } from 'node:events'
import { origin } from './origin'

// An opaque loopback relay lets the test cut only the real receiver's network, without changing the backend.
export async function deviceNetwork() {
  const clients = new Set<Socket>()
  let offline = false
  const server = createServer(client => {
    if (offline) { client.destroy(); return }
    const backend = connect(5173, '127.0.0.1')
    clients.add(client)
    client.on('close', () => { clients.delete(client); backend.destroy() })
    client.on('error', () => client.destroy())
    backend.on('error', () => backend.destroy())
    backend.on('close', () => client.destroy())
    client.pipe(backend).pipe(client)
  })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  const address = server.address()
  if (!address || typeof address === 'string') throw new Error('Loopback relay unavailable')
  const cut = () => {
    offline = true
    for (const client of clients) client.destroy()
  }
  return {
    origin: new URL(origin).protocol + '//127.0.0.1:' + address.port,
    cut, restore: () => { offline = false },
    close: () => { cut(); server.close() },
  }
}
