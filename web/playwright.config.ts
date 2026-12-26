import { defineConfig } from '@playwright/test'
import { origin } from './e2e/origin'

// The Debian TLS check uses an isolated Chromium peer store for its loopback fixture.
const home = origin.startsWith('https:') ? process.env.IP_TEST_BROWSER_HOME : undefined
export default defineConfig({
  testDir: './e2e',
  workers: 1,
  timeout: 55_000,
  expect: { timeout: 9_000 },
  reporter: './e2e/reporter.ts',
  preserveOutput: 'never',
  use: {
    baseURL: origin,
    launchOptions: {
      executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH || undefined,
      env: home ? {
        ...process.env, HOME: home, XDG_CONFIG_HOME: home + '/.config',
        XDG_CACHE_HOME: home + '/.cache', XDG_DATA_HOME: home + '/.local/share',
      } : undefined,
    },
    viewport: { width: 1440, height: 900 },
    trace: 'off', video: 'off', screenshot: 'off',
  },
  testIgnore: [
    ...(process.env.IP_TEST_PAGED_HISTORY === '1' ? [] : ['**/history.spec.ts']),
    ...(process.env.IP_ISOLATED_TRAY === '1' ? [] : ['**/native.spec.ts']),
    ...(process.env.IP_WINDOWS_TRAY === '1' ? [] : ['**/windows.spec.ts']),
    ...(process.env.IP_TEST_PWA === '1' ? [] : ['**/offline.spec.ts']),
  ],
})
