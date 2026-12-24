/** Preferences and guest reloads are optional when a browser blocks site storage. */
export function storage(scope: 'localStorage' | 'sessionStorage') {
  return {
    get(key: string) {
      try { return window[scope].getItem(key) }
      catch { return null }
    },
    set(key: string, value: string | null) {
      try {
        if (value === null) window[scope].removeItem(key)
        else window[scope].setItem(key,value)
        return true
      } catch { return false }
    },
  }
}
export const preferences = storage('localStorage')
export const tabStore = storage('sessionStorage')
