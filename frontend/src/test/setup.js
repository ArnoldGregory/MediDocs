import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach } from 'vitest'

// jsdom's localStorage is not fully spec-compliant before Node 22/linkedom;
// a functional stub keeps the auth helpers testable in CI.
class MemoryStorage {
  #map = new Map()
  getItem(key) { return this.#map.has(key) ? this.#map.get(key) : null }
  setItem(key, val) { this.#map.set(String(key), String(val)) }
  removeItem(key) { this.#map.delete(key) }
  clear() { this.#map.clear() }
}

if (!('Storage' in window) || !window.localStorage) {
  Object.defineProperty(window, 'localStorage', {
    value: new MemoryStorage(),
    configurable: true
  })
}

if (!('Storage' in window) || !window.sessionStorage) {
  Object.defineProperty(window, 'sessionStorage', {
    value: new MemoryStorage(),
    configurable: true
  })
}

afterEach(() => {
  cleanup()
  window.localStorage.clear()
  window.sessionStorage.clear()
})