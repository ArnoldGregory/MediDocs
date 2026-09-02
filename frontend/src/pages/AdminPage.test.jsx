import { describe, expect, it, vi, beforeEach } from 'vitest'
import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import AdminPage from '../pages/AdminPage'
import { Toaster } from 'sonner'

vi.mock('../lib/api', async () => {
  const actual = await vi.importActual('../lib/api')
  return {
    ...actual,
    admin: {
      users: vi.fn().mockResolvedValue({
        data: [
          { id: 1, username: 'admin', email: 'admin@medidocs.local', first_name: 'System', last_name: 'Administrator', role_type: 'ADMIN', approved: true, locked: false, must_change_password: false, facility_name: 'Kenyatta National Hospital' }
        ]
      })
    }
  }
})

describe('AdminPage', () => {
  beforeEach(() => vi.clearAllMocks())

  it('renders the user management heading and staff directory', async () => {
    render(
      <MemoryRouter>
        <AdminPage />
        <Toaster />
      </MemoryRouter>
    )
    expect(screen.getByText('User Management')).toBeInTheDocument()
    expect(await screen.findByText('Staff directory')).toBeInTheDocument()
    expect(await screen.findByText(/admin@medidocs\.local/)).toBeInTheDocument()
  })
})