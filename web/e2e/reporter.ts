import type { Reporter, TestCase, TestResult, TestError, FullResult } from '@playwright/test/reporter'
import { basename } from 'node:path'

/** Failure messages can contain navigation URLs and form snapshots. Print locations, never page data. */
export default class SafeReporter implements Reporter {
  printsToStdio() { return true }
  onTestEnd(test: TestCase, result: TestResult) {
    console.log(result.status, basename(test.location.file), test.title, '(' + result.duration + ' ms)')
    if (result.status !== test.expectedStatus) {
      for (const { type, description } of result.annotations)
        if (type === 'receiver' && description && /^([a-z-]+|failed (guest-delivery|verify-install)\.ps1:\d+)$/.test(description))
          console.error('Receiver', description)
      for (const error of result.errors) this.onError(error)
    }
  }
  onError(error: TestError) {
    const at = error.location
    const location = at ? basename(at.file) + ':' + at.line + ':' + at.column : 'unknown location'
    const message = error.message ?? ''
    const kind = /ERR_CERT_|CERTIFICATE_VERIFY_FAILED|self[- ]signed certificate/i.test(message)
      ? 'TLS certificate rejected'
      : /ECONNREFUSED|ERR_CONNECTION_REFUSED/.test(message) ? 'Connection refused'
      : message.includes('Timeout') ? 'Timeout' : message.includes('expect(') ? 'Assertion failed' : 'Test error'
    console.error(kind, 'at', location)
  }
  onEnd(result: FullResult) { console.log('Browser suite', result.status) }
}
