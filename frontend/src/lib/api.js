import axios from 'axios'

const api = axios.create({ baseURL: '/api' })

function notifyAuthChange() {
  window.dispatchEvent(new Event('medidocs-auth'))
}

// Session tokens live in sessionStorage so the login only survives while the
// browser tab is open. On a fresh tab (e.g. opening localhost again) the user
// is logged out and must sign in — no auto-login via a stale localStorage.
const store = {
  get(key) {
    return sessionStorage.getItem(key) ?? localStorage.getItem(key)
  },
  set(key, value) {
    sessionStorage.setItem(key, value)
    if (key === 'medidocs_token' && localStorage.getItem(key)) localStorage.removeItem(key)
  },
  remove(key) {
    sessionStorage.removeItem(key)
    localStorage.removeItem(key)
  }
}

// Decode the JWT payload (base64url) without a library. Returns `null` if the
// token is malformed. Exposed as `isTokenExpired` for the App auth guard.
function decodeJwtPayload(token) {
  try {
    const parts = token.split('.')
    if (parts.length !== 3) return null
    const padded = parts[1].replace(/-/g, '+').replace(/_/g, '/')
    const normalized = padded + '='.repeat((4 - (padded.length % 4)) % 4)
    return JSON.parse(atob(normalized))
  } catch {
    return null
  }
}

// True when the token is absent, malformed, or its `exp` claim is in the past.
export function isTokenExpired(token) {
  if (!token) return true
  const payload = decodeJwtPayload(token)
  if (!payload || typeof payload.exp !== 'number') return true
  return payload.exp * 1000 <= Date.now()
}

// Force a full sign-out: clear tokens and broadcast so App routes to /login.
export function forceLogout() {
  clearTokens()
}

// Helper used by the auth module / interceptor to persist + broadcast tokens.
function setTokens(accessToken, refreshToken) {
  store.set('medidocs_token', accessToken || '')
  if (refreshToken) store.set('medidocs_refresh', refreshToken)
  notifyAuthChange()
}

function clearTokens() {
  store.remove('medidocs_token')
  store.remove('medidocs_refresh')
  store.remove('medidocs_user')
  notifyAuthChange()
}

api.interceptors.request.use((config) => {
  const token = store.get('medidocs_token')
  if (token) config.headers.Authorization = `Bearer ${token}`
  return config
})

api.interceptors.response.use(
  (r) => r,
  (err) => {
    if (err.response?.status === 401 && !err.config?._retried) {
      const refresh = store.get('medidocs_refresh')
      if (refresh) {
        err.config._retried = true
        return api
          .post('/auth/refreshtoken', { refreshToken: refresh })
          .then((res) => {
            setTokens(res.data.data.accessToken, res.data.data.refreshToken)
            err.config.headers.Authorization = `Bearer ${res.data.data.accessToken}`
            return api(err.config)
          })
          .catch(() => {
            // Refresh token also rejected -> session is gone. Force logout so the
            // user is returned to /login and cannot perform further actions.
            forceLogout()
            return Promise.reject(err)
          })
      }
      // No refresh token but we had one: the session is gone — clear it.
      if (store.get('medidocs_token')) clearTokens()
    }
    // Expired token that could not be refreshed: logout regardless of route.
    if (err.response?.status === 401) forceLogout()
    return Promise.reject(err)
  }
)

export { setTokens, clearTokens }

export default api

export const auth = {
  // Step 1: POST credentials -> { username, user_id, otp } (demo returns OTP inline).
  login: (username, password) =>
    api.post('/auth/login', { username, password }).then((r) => r.data),
  // Step 2: verify OTP -> { accessToken, refreshToken, user_id, profile_id, ... }
  verifyOtp: (userId, otp) =>
    api.post('/auth/otpverify', { user_id: userId, otp }).then((r) => r.data)
}

export const menus = {
  get: () => api.get('/menus').then((r) => r.data)
}

// Trigger a browser download of an authenticated GET that returns a file.
// Uses the shared axios instance (attaches the Bearer token) instead of a
// plain <a href>, which would navigate without the Authorization header and
// get a 401 from the JWT middleware.
function downloadFile(url, filename) {
  return api.get(url, { responseType: 'blob' }).then((res) => {
    const blobUrl = URL.createObjectURL(res.data)
    const a = document.createElement('a')
    a.href = blobUrl
    a.download = filename
    document.body.appendChild(a)
    a.click()
    a.remove()
    setTimeout(() => URL.revokeObjectURL(blobUrl), 0)
    return true
  })
}

export const documents = {
  upload: (file) => {
    const reader = new FileReader()
    return new Promise((resolve, reject) => {
      reader.onerror = () => reject(new Error('read error'))
      reader.onload = () =>
        api
          .post('/documents/upload', {
            file_name: file.name,
            file_base64: reader.result
          })
          .then((r) => resolve(r.data))
          .catch(reject)
      reader.readAsDataURL(file)
    })
  },
  audit: (params) => api.get('/documents/audit', { params }).then((r) => r.data),
  statusCounts: () => api.get('/documents/statuscounts').then((r) => r.data),
  get: (id) => api.get('/documents/get', { params: { id } }).then((r) => r.data),
  del: (id) => api.delete('/documents/delete', { params: { id } }).then((r) => r.data),
  retry: (id) => api.post('/documents/retry', null, { params: { id } }).then((r) => r.data),
  saveExtraction: (id, extractedJson) => api.post('/documents/saveextraction', { extracted_json: extractedJson }, { params: { id } }).then((r) => r.data),
  reviewQueue: () => api.get('/documents/reviewqueue').then((r) => r.data),
  review: (id, decision) => api.post('/documents/review', null, { params: { id, decision } }).then((r) => r.data),
  download: (id) => api.get('/documents/download', { params: { id }, responseType: 'blob' }).then((r) => r.data),
  exportCsv: (filename = 'documents_export.csv') => downloadFile('/documents/export', filename)
}

export const patients = {
  list: (params) => api.get('/patients/list', { params }).then((r) => r.data),
  get: (id) => api.get('/patients/get', { params: { id } }).then((r) => r.data)
}

export const search = {
  semantic: (query, top_k = 10) =>
    api.post('/search/semantic', { query, top_k }).then((r) => r.data)
}

export const encounters = {
  list: (params) => api.get('/encounters/list', { params }).then((r) => r.data),
  get: (id) => api.get('/encounters/get', { params: { id } }).then((r) => r.data),
  update: (id, payload) => api.post('/encounters/update', payload, { params: { id } }).then((r) => r.data),
  search: (term) => api.get('/encounters/search', { params: { term } }).then((r) => r.data),
  exportCsv: (filename = 'encounters_export.csv') => downloadFile('/encounters/export', filename)
}

export const dashboard = {
  stats: () => api.get('/dashboard/stats').then((r) => r.data)
}

export const admin = {
  users: (term) => api.get('/admin/users', { params: { term } }).then((r) => r.data),
  createUser: (payload) => api.post('/admin/users', payload).then((r) => r.data),
  approve: (id, approved) => api.post(`/admin/users/${id}/approve`, null, { params: { approved } }).then((r) => r.data),
  lock: (id, locked) => api.post(`/admin/users/${id}/lock`, null, { params: { locked } }).then((r) => r.data),
  resetPassword: (id) => api.post(`/admin/users/${id}/resetpassword`).then((r) => r.data)
}
