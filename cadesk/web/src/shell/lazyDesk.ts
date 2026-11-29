import { lazy, type ComponentType } from 'react'

const CHUNK_RELOAD_KEY = 'cadesk:chunk-reload'

/**
 * Wraps React.lazy so that when a deploy invalidates old chunk hashes on an open tab,
 * one clean reload fetches the fresh index.html and asset manifest (Sprint 73.8).
 */
// eslint-disable-next-line @typescript-eslint/no-explicit-any
export function lazyDesk<T extends ComponentType<any>>(loader: () => Promise<{ default: T }>) {
  return lazy(async () => {
    try {
      const mod = await loader()
      try {
        sessionStorage.removeItem(CHUNK_RELOAD_KEY)
      } catch {
        // Ignore storage errors in restricted browser contexts.
      }
      return mod
    } catch (err) {
      try {
        if (!sessionStorage.getItem(CHUNK_RELOAD_KEY)) {
          sessionStorage.setItem(CHUNK_RELOAD_KEY, '1')
          window.location.reload()
          return new Promise<{ default: T }>(() => {})
        }
      } catch {
        // Ignore storage errors and surface error to DeskBoundary.
      }
      throw err
    }
  })
}
