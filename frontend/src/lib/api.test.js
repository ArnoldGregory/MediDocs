import { describe, expect, it, beforeEach } from 'vitest'
import { auth, documents, dashboard, patients, menus, audit, search, setTokens, clearTokens, isTokenExpired } from '../lib/api'
import api from '../lib/api'

describe('api module', () => {
  beforeEach(() => {
    window.localStorage.clear()
    window.sessionStorage.clear()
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
    expect(window.sessionStorage.getItem('medidocs_token')).toBe('abc123')
  })

  it('clears tokens without throwing when none are stored', () => {
    expect(() => clearTokens()).not.toThrow()
    expect(window.sessionStorage.getItem('medidocs_token')).toBeNull()
    expect(window.localStorage.getItem('medidocs_token')).toBeNull()
  })

  it('treats a missing or malformed token as expired', () => {
    expect(isTokenExpired(null)).toBe(true)
    expect(isTokenExpired('')).toBe(true)
    expect(isTokenExpired('not-a-jwt')).toBe(true)
  })

  it('recognises an expired JWT via its exp claim', () => {
    // Header.payload.signature — payload is an expired timestamp.
    const past = Math.floor(Date.now() / 1000) - 3600 // 1h ago
    const payload = btoa(JSON.stringify({ exp: past }))
    const token = `e30.${payload}.e30`
    expect(isTokenExpired(token)).toBe(true)
  })

  it('accepts a JWT whose exp claim is in the future', () => {
    const future = Math.floor(Date.now() / 1000) + 3600 // 1h from now
    const payload = btoa(JSON.stringify({ exp: future }))
    const token = `e30.${payload}.e30`
    expect(isTokenExpired(token)).toBe(false)
  })
})