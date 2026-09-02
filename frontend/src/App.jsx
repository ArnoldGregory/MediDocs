import React, { useEffect, useState } from 'react'
import { Routes, Route, Navigate, useLocation } from 'react-router-dom'
import Layout from './components/Layout'
import DashboardPage from './pages/DashboardPage'
import UploadPage from './pages/UploadPage'
import ReviewPage from './pages/ReviewPage'
import AuditPage from './pages/AuditPage'
import SearchPage from './pages/SearchPage'
import PatientsPage from './pages/PatientsPage'
import AdminPage from './pages/AdminPage'
import EncountersPage from './pages/EncountersPage'
import LoginPage from './pages/LoginPage'
import { clearTokens, isTokenExpired } from './lib/api'

function getToken() {
  const token = sessionStorage.getItem('medidocs_token') ?? localStorage.getItem('medidocs_token')
  // A token that is present but already expired must not admit the user —
  // clear it and treat them as logged out so they land on /login.
  if (token && isTokenExpired(token)) {
    clearTokens()
    return null
  }
  return token
}

export default function App() {
  const location = useLocation()
  const [token, setToken] = useState(getToken())

  // Keep auth state in sync with the token storage (login/logout/expiry),
  // independent of navigation, so a redirect back to login is reliable.
  useEffect(() => {
    const onAuth = () => setToken(getToken())
    window.addEventListener('medidocs-auth', onAuth)
    return () => window.removeEventListener('medidocs-auth', onAuth)
  }, [])

  const authed = !!token

  if (!authed) {
    return (
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="*" element={<Navigate to="/login" replace />} />
      </Routes>
    )
  }

  // After re-authing (e.g. refresh rotation or OTP), stay wherever navigation
  // put us rather than bouncing to the login route.
  return (
    <Layout>
      <Routes location={location}>
        <Route path="/" element={<Navigate to="/dashboard" replace />} />
        <Route path="/dashboard" element={<DashboardPage />} />
        <Route path="/upload" element={<UploadPage />} />
        <Route path="/review" element={<ReviewPage />} />
        <Route path="/audit" element={<AuditPage />} />
        <Route path="/search" element={<SearchPage />} />
        <Route path="/patients" element={<PatientsPage />} />
        <Route path="/admin" element={<AdminPage />} />
        <Route path="/encounters" element={<EncountersPage />} />
        <Route path="*" element={<Navigate to="/dashboard" replace />} />
      </Routes>
    </Layout>
  )
}
