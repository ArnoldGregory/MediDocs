import React from 'react'
import { NavLink, useNavigate } from 'react-router-dom'
import { Upload, ListChecks, Search, Users, LogOut, Stethoscope } from 'lucide-react'
import { cn } from '../lib/utils'

const navItems = [
  { to: '/upload', label: 'Ingestion', icon: Upload },
  { to: '/audit', label: 'Audit Trail', icon: ListChecks },
  { to: '/search', label: 'Smart Search', icon: Search },
  { to: '/patients', label: 'Patients', icon: Users }
]

export default function Layout({ children }) {
  const navigate = useNavigate()

  const logout = () => {
    localStorage.removeItem('medidocs_token')
    localStorage.removeItem('medidocs_user')
    navigate('/login')
  }

  return (
    <div className="flex h-screen overflow-hidden bg-background">
      {/* Sidebar */}
      <aside className="w-64 shrink-0 border-r bg-card flex flex-col">
        <div className="flex items-center gap-3 px-5 h-16 border-b">
          <div className="h-9 w-9 rounded-xl bg-primary flex items-center justify-center text-primary-foreground">
            <Stethoscope className="h-5 w-5" />
          </div>
          <div>
            <div className="font-semibold leading-tight">MediDocs</div>
            <div className="text-xs text-muted-foreground">Clinical Records Intake</div>
          </div>
        </div>

        <nav className="flex-1 p-3 space-y-1">
          {navItems.map((item) => (
            <NavLink
              key={item.to}
              to={item.to}
              className={({ isActive }) =>
                cn(
                  'flex items-center gap-3 rounded-xl px-3 py-2 text-sm font-medium transition-colors',
                  isActive ? 'bg-primary text-primary-foreground' : 'text-muted-foreground hover:bg-accent hover:text-accent-foreground'
                )
              }
            >
              <item.icon className="h-4 w-4" />
              {item.label}
            </NavLink>
          ))}
        </nav>

        <div className="p-3 border-t">
          <button
            onClick={logout}
            className="flex w-full items-center gap-3 rounded-xl px-3 py-2 text-sm font-medium text-muted-foreground hover:bg-accent hover:text-accent-foreground"
          >
            <LogOut className="h-4 w-4" />
            Log out
          </button>
        </div>
      </aside>

      {/* Main */}
      <main className="flex-1 overflow-auto">
        <div className="px-8 py-8 max-w-7xl mx-auto">{children}</div>
      </main>
    </div>
  )
}
