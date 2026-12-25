import { createHash } from 'node:crypto'
import { readdir, readFile, writeFile } from 'node:fs/promises'

// The worker can serve only this build's public assets. Never add personalized pages or API responses.
const paths = ['/index.html', '/third-party-notices.txt', '/mark.svg', '/moments.svg', '/manifest.webmanifest', '/icon-192.png', '/icon-512.png']
for (const name of (await readdir('dist/assets')).sort()) {
  if (/^[A-Za-z0-9._-]+\.(?:css|js|woff2|svg)$/.test(name)) paths.push('/assets/' + name)
}
const source = await readFile('scripts/worker.js', 'utf8')
const hash = createHash('sha256').update(source)
for (const path of paths) hash.update(path).update(await readFile('dist' + path))
await writeFile('dist/sw.js', 'const cacheName = "ip-shell-' + hash.digest('hex').slice(0,20) +
  '"\nconst assets = ' + JSON.stringify(paths) + '\n' + source)
