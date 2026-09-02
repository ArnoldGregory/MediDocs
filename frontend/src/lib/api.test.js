import { describe, expect, it, beforeEach } from 'vitest'
import { auth, documents, dashboard, patients, menus, audit, search, setTokens, clearTokens } from '../lib/api'
import api from '../lib/api'

describe('api module', () => {
  beforeEach(() => {
    window.localStorage.clear()
  })

  it('exposes the REST endpoints as functions', () => {
    expect(auth.login).toBeTypeOf('function')
    expect(auth.verifyOtp).toBeTypeOf('function')
    expect(auth.logout).toBeTypeOf('function')
    expect(documents.upload).toBeTypeOf('function')
    expect(documents.del).toBeTypeOf('function')
    expect(documents.retry).toBeTypeOf('function')
    expect(documents.download).toBeTypeOf('function')
    expect(menus.get).toBeTypeOf('function')
    expect(patients.list).toBeTypeOf('function')
    expect(search.semantic).toBeTypeOf('function')
    expect(audit.trail).toBeTypeOf('function')
    expect(dashboard.stats).toBeTypeOf('function')
  })

  it('builds a download URL from an id', () => {
    expect(documents.downloadUrl(42)).toBe('/api/documents/download?id=42')
  })

  it('uses /api as the axios baseURL', () => {
    expect(api.defaults.baseURL).toBe('/api')
  })

  it('attaches Authorization header from the stored token via request interceptor', () => {
    setTokens('abc123', 'refresh-token')
    const config = { headers: {} }
    const handlers = api.interceptors.request.handlers
    expect(handlers.length).toBeGreaterThan(0)
    handlers.forEach((h) => h.fulfilled(config))
    expect(config.headers.Authorization).toBe('Bearer abc123')
  })

  it('clears tokens without throwing when none are stored', () => {
    expect(() => clearTokens()).not.toThrow()
    expect(window.localStorage.getItem('medidocs_token')).toBeNull()
  })
})