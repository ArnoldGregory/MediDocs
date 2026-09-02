import axios from 'axios'

const api = axios.create({ baseURL: '/api' })

function notifyAuthChange() {
  window.dispatchEvent(new Event('medidocs-auth'))
}

// Helper used by the auth module / interceptor to persist + broadcast tokens.
function setTokens(accessToken, refreshToken) {
  localStorage.setItem('medidocs_token', accessToken || '')
  if (refreshToken) localStorage.setItem('medidocs_refresh', refreshToken)
  notifyAuthChange()
}

function clearTokens() {
  localStorage.removeItem('medidocs_token')
  localStorage.removeItem('medidocs_refresh')
  localStorage.removeItem('medidocs_user')
  notifyAuthChange()
}

api.interceptors.request.use((config) => {
  const token = localStorage.getItem('medidocs_token')
  if (token) config.headers.Authorization = `Bearer ${token}`
  return config
})

api.interceptors.response.use(
  (r) => r,
  (err) => {
    if (err.response?.status === 401 && !err.config?._retried) {
      const refresh = localStorage.getItem('medidocs_refresh')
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
            clearTokens()
            return Promise.reject(err)
          })
      }
      // No refresh token but we had one: the session is gone — clear it.
      if (localStorage.getItem('medidocs_token')) clearTokens()
    }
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
    api.post('/auth/otpverify', { user_id: userId, otp }).then((r) => r.data),
  logout: () => api.post('/auth/logout').then((r) => r.data)
}

export const menus = {
  get: () => api.get('/menus').then((r) => r.data)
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
  downloadUrl: (id) => `/api/documents/download?id=${id}`,
  exportCsv: () => '/api/documents/export'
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
  exportCsv: () => '/api/encounters/export'
}

export const audit = {
  trail: (params) => api.get('/audit/trail', { params }).then((r) => r.data)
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
