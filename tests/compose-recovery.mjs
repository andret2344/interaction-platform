import assert from 'node:assert/strict'
import { execFile } from 'node:child_process'
import { test } from 'node:test'
import { promisify } from 'node:util'
import { verifyRecovery } from './recovery.mjs'

test('withdrawal with Redis offline and recovery from a gateway interruption', { timeout: 90000 }, async t => {
  // Never interrupt the ordinary development stack. Require explicit selection and a matching listener.
  const project = process.env.COMPOSE_PROJECT_NAME ?? ''
  assert.ok(process.env.IP_DISPOSABLE_STACK === '1' && /^ip-recovery-[a-z0-9-]+$/.test(project),
    'Use a fresh disposable recovery project. See docs/TESTING.md.')
  const compose = (...args) => promisify(execFile)('docker', ['compose', '-p', project, ...args], { timeout: 20000 })
  const { stdout } = await compose('port', 'web', '80')
  assert.equal(stdout.trim(), '127.0.0.1:5173')
  await verifyRecovery(t, {
    stopCache: () => compose('stop', 'cache'),
    startCache: () => compose('start', 'cache'),
    restartGateway: () => compose('restart', '--no-deps', '--timeout', '0', 'realtime'),
  })
})
