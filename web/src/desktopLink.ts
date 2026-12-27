/** No service-supplied URL, command, account credential or invitation fragment can become a launch target. */
export function desktopOffer(value: unknown, now: number) {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return
  const { code, expiresAt } = value as Record<string, unknown>
  if (typeof code !== 'string' || code.length !== 45 || !/^h_[A-Za-z0-9_-]{43}$/.test(code) ||
    !Number.isSafeInteger(expiresAt) || typeof expiresAt !== 'number' || expiresAt <= now || expiresAt > now + 95) return
  return { href: 'interaction-platform://invite/' + code, expiresAt }
}
