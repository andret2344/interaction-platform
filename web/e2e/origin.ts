// Never send synthetic credentials to a configurable remote host.
export const origin = process.env.IP_TEST_ORIGIN ?? 'http://127.0.0.1:5173'
if (origin !== 'http://127.0.0.1:5173' && origin !== 'https://127.0.0.1:5173')
  throw new Error('Playwright requires the isolated loopback stack on port 5173')

export const socketUrl = origin.replace(/^http/, 'ws') + '/ws'
