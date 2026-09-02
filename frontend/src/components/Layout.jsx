import React, { useEffect, useState } from 'react'
import { NavLink, useNavigate } from 'react-router-dom'
import { LayoutDashboard, Upload, ListChecks, Search, Users, LogOut, Stethoscope, ClipboardCheck, UserCog } from 'lucide-react'
import { cn } from '../lib/utils'
import { menus, clearTokens } from '../lib/api'

const ROUTE_ICONS = {
  '/dashboard': LayoutDashboard,
  '/upload': Upload,
  '/review': ClipboardCheck,
  '/audit': ListChecks,
  '/search': Search,
  '/patients': Users,
  '/admin': UserCog,
  '/encounters': Stethoscope
}

const FALLBACK_ROUTES = [
  { to: '/dashboard', label: 'Dashboard', icon: LayoutDashboard },
  { to: '/upload', label: 'Ingestion', icon: Upload },
  { to: '/patients', label: 'Patients', icon: Users }
]

export default function Layout({ children }) {
  const navigate = useNavigate()
  const [navItems, setNavItems] = useState(FALLBACK_ROUTES)

  useEffect(() => {
    let active = true
    menus
      .get()
      .then((res) => {
        if (!active) return
        const list = (res.menu || [])
          .filter((m) => m.menu_url && ROUTE_ICONS[m.menu_url])
          .map((m) => ({
            to: m.menu_url,
            label: m.menu_name,
            icon: ROUTE_ICONS[m.menu_url]
          }))
        if (list.length) setNavItems(list)
      })
      .catch(() => {
        // API unavailable or menu denied: keep the safe fallback (Ingestion + Patients).
      })
    return () => { active = false }
  }, [])

  const logout = () => {
    clearTokens()
    navigate('/login')
  }

  return (
    <div className="flex h-screen overflow-hidden bg-background">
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

        <div className="px-4 py-3 border-t">
          <div className="text-xs text-muted-foreground truncate mb-2">{sessionStorage.getItem('medidocs_user') ?? localStorage.getItem('medidocs_user')}</div>
          <button
            onClick={logout}
            className="flex w-full items-center gap-3 rounded-xl px-3 py-2 text-sm font-medium text-muted-foreground hover:bg-accent hover:text-accent-foreground"
          >
            <LogOut className="h-4 w-4" />
            Log out
          </button>
        </div>
      </aside>

      <main className="flex-1 overflow-auto">
        <div className="px-8 py-8 max-w-7xl mx-auto">{children}</div>
      </main>
    </div>
  )
}
