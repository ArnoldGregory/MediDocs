import React from 'react'
import { Routes, Route, Navigate } from 'react-router-dom'
import Layout from './components/Layout'
import UploadPage from './pages/UploadPage'
import AuditPage from './pages/AuditPage'
import SearchPage from './pages/SearchPage'
import PatientsPage from './pages/PatientsPage'
import LoginPage from './pages/LoginPage'

export default function App() {
  const authed = !!localStorage.getItem('medidocs_token')

  if (!authed) {
    return (
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="*" element={<Navigate to="/login" replace />} />
      </Routes>
    )
  }

  return (
    <Layout>
      <Routes>
        <Route path="/" element={<Navigate to="/upload" replace />} />
        <Route path="/upload" element={<UploadPage />} />
        <Route path="/audit" element={<AuditPage />} />
        <Route path="/search" element={<SearchPage />} />
        <Route path="/patients" element={<PatientsPage />} />
        <Route path="*" element={<Navigate to="/upload" replace />} />
      </Routes>
    </Layout>
  )
}
