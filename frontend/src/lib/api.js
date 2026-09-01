import axios from 'axios'

const api = axios.create({ baseURL: '/api' })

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
            localStorage.setItem('medidocs_token', res.data.data.accessToken)
            localStorage.setItem('medidocs_refresh', res.data.data.refreshToken)
            err.config.headers.Authorization = `Bearer ${res.data.data.accessToken}`
            return api(err.config)
          })
          .catch(() => {
            localStorage.removeItem('medidocs_token')
            localStorage.removeItem('medidocs_refresh')
            localStorage.removeItem('medidocs_user')
            window.location.href = '/login'
            return Promise.reject(err)
          })
      }
    }
    return Promise.reject(err)
  }
)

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
  downloadUrl: (id) => `/api/documents/download?id=${id}`
}

export const patients = {
  list: (params) => api.get('/patients/list', { params }).then((r) => r.data),
  get: (id) => api.get('/patients/get', { params: { id } }).then((r) => r.data)
}

export const search = {
  semantic: (query, top_k = 10) =>
    api.post('/search/semantic', { query, top_k }).then((r) => r.data)
}

export const audit = {
  trail: (params) => api.get('/audit/trail', { params }).then((r) => r.data)
}
