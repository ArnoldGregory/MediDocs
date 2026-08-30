import axios from 'axios'

const api = axios.create({ baseURL: '/api' })

api.interceptors.request.use((config) => {
  const token = localStorage.getItem('medidocs_token')
  if (token) config.headers.Authorization = `Bearer ${token}`
  return config
})

export const auth = {
  login: (username, password) =>
    api.post('/auth/login', { username, password }).then((r) => r.data)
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
