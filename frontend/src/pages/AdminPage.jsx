import React, { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { UserCog, RefreshCw, Plus, Search, Lock, Unlock, CheckCircle2, XCircle, KeyRound, Loader2 } from 'lucide-react'
import { admin } from '../lib/api'
import { Button } from '../components/ui/button'
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
import { Input } from '../components/ui/input'
import { Spinner } from '../components/ui/table'

const roleStyles = {
  ADMIN: 'bg-indigo-100 text-indigo-800 border-indigo-200',
  DOCTOR: 'bg-cyan-100 text-cyan-800 border-cyan-200',
  CLERK: 'bg-slate-100 text-slate-700 border-slate-200'
}

export default function AdminPage() {
  const [rows, setRows] = useState([])
  const [loaded, setLoaded] = useState(false)
  const [term, setTerm] = useState('')
  const [busy, setBusy] = useState(null)
  const [showForm, setShowForm] = useState(false)
  const [tempPassword, setTempPassword] = useState(null)

  const load = async (t = term) => {
    try {
      const res = await admin.users(t)
      setRows(res.data || [])
    } catch {
      toast.error('Failed to load users')
    } finally {
      setLoaded(true)
    }
  }

  useEffect(() => {
    load('')
  }, [])

  const act = async (verb, id, ...args) => {
    setBusy(`${verb}:${id}`)
    try {
      const res = await admin[verb](id, ...args)
      if (res.data?.temporary_password) setTempPassword(res.data.temporary_password)
      toast.success(res.message || 'Done')
      load()
    } catch {
      toast.error('Action failed')
    } finally {
      setBusy(null)
    }
  }

  const handleCreate = async (form) => {
    try {
      const res = await admin.createUser(form)
      setTempPassword(res.data?.temporary_password || null)
      toast.success(res.message || 'User created')
      setShowForm(false)
      load()
    } catch {
      toast.error('Failed to create user')
    }
  }

  const search = (e) => {
    e.preventDefault()
    load(term)
  }

  return (
    <div className="space-y-6">
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold">User Management</h1>
          <p className="text-muted-foreground">
            Create, approve, lock, and reset passwords for staff accounts.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <Button variant="ghost" onClick={() => load()} aria-label="Refresh">
            <RefreshCw className="h-4 w-4 mr-1" />
            Refresh
          </Button>
          <Button onClick={() => { setShowForm((v) => !v); setTempPassword(null) }}>
            <Plus className="h-4 w-4 mr-1" />
            New user
          </Button>
        </div>
      </div>

      {tempPassword && (
        <Card className="border-emerald-200 bg-emerald-50">
          <CardContent className="pt-4 flex items-center gap-3">
            <KeyRound className="h-5 w-5 text-emerald-700" />
            <div className="text-sm">
              Temporary password (show the user once — they&apos;ll be asked to change it on first login):
              <code className="ml-2 rounded bg-emerald-100 px-2 py-0.5 font-mono font-semibold">{tempPassword}</code>
            </div>
          </CardContent>
        </Card>
      )}

      {showForm && <CreateUserForm onCancel={() => setShowForm(false)} onCreate={handleCreate} />}

      <Card>
        <CardHeader className="pb-3">
          <CardTitle className="text-base flex items-center gap-2">
            <UserCog className="h-4 w-4" /> Staff directory
          </CardTitle>
          <CardDescription>{rows.length} account(s)</CardDescription>
        </CardHeader>
        <CardContent>
          <form onSubmit={search} className="flex gap-2 mb-4">
            <Input
              value={term}
              onChange={(e) => setTerm(e.target.value)}
              placeholder="Search by name, username or email"
            />
            <Button type="submit" variant="outline">
              <Search className="h-4 w-4 mr-1" /> Search
            </Button>
          </form>

          {!loaded && <Spinner className="mx-auto my-8" />}

          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="border-b text-left text-muted-foreground">
                  <th className="pb-2 font-medium">User</th>
                  <th className="pb-2 font-medium">Role</th>
                  <th className="pb-2 font-medium">Facility</th>
                  <th className="pb-2 font-medium">Status</th>
                  <th className="pb-2 font-medium text-right">Actions</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((u) => (
                  <tr key={u.id} className="border-b last:border-0">
                    <td className="py-3">
                      <div className="font-medium">{u.first_name} {u.last_name}</div>
                      <div className="text-xs text-muted-foreground">{u.username} · {u.email}</div>
                    </td>
                    <td className="py-3"><Badge className={roleStyles[u.role_type]}>{u.role_type}</Badge></td>
                    <td className="py-3 text-muted-foreground">{u.facility_name || `#${u.facility_id}`}</td>
                    <td className="py-3">
                      <div className="flex flex-wrap gap-1">
                        <Badge status={u.approved ? 'Completed' : 'Failed'}>{u.approved ? 'Approved' : 'Unapproved'}</Badge>
                        {u.locked && <Badge status="PendingReview">Locked</Badge>}
                        {u.must_change_password && <Badge>First login</Badge>}
                      </div>
                    </td>
                    <td className="py-3 text-right whitespace-nowrap">
                      <div className="inline-flex gap-1">
                        <Button
                          size="sm"
                          variant="outline"
                          title={u.approved ? 'Unapprove' : 'Approve'}
                          disabled={busy === `approve:${u.id}`}
                          onClick={() => act('approve', u.id, !u.approved)}
                        >
                          {u.approved
                            ? (busy === `approve:${u.id}` ? <Loader2 className="h-4 w-4 animate-spin" /> : <XCircle className="h-4 w-4 text-red-600" />)
                            : (busy === `approve:${u.id}` ? <Loader2 className="h-4 w-4 animate-spin" /> : <CheckCircle2 className="h-4 w-4 text-emerald-600" />)}
                        </Button>
                        <Button
                          size="sm"
                          variant="outline"
                          title={u.locked ? 'Unlock' : 'Lock'}
                          disabled={busy === `lock:${u.id}`}
                          onClick={() => act('lock', u.id, !u.locked)}
                        >
                          {u.locked
                            ? (busy === `lock:${u.id}` ? <Loader2 className="h-4 w-4 animate-spin" /> : <Lock className="h-4 w-4 text-amber-600" />)
                            : (busy === `lock:${u.id}` ? <Loader2 className="h-4 w-4 animate-spin" /> : <Unlock className="h-4 w-4" />)}
                        </Button>
                        <Button
                          size="sm"
                          variant="outline"
                          title="Reset password"
                          disabled={busy === `resetPassword:${u.id}`}
                          onClick={() => act('resetPassword', u.id)}
                        >
                          <KeyRound className="h-4 w-4" />
                        </Button>
                      </div>
                    </td>
                  </tr>
                ))}
                {loaded && rows.length === 0 && (
                  <tr><td colSpan={5} className="py-8 text-center text-muted-foreground">No users found.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        </CardContent>
      </Card>
    </div>
  )
}

function CreateUserForm({ onCancel, onCreate }) {
  const [form, setForm] = useState({ username: '', email: '', first_name: '', last_name: '', role_type: 'CLERK', facility_id: 0 })
  const [submitting, setSubmitting] = useState(false)

  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.value }))

  const submit = async (e) => {
    e.preventDefault()
    if (!form.username || !form.email) { toast.error('Username and email are required'); return }
    setSubmitting(true)
    try { await onCreate(form) } finally { setSubmitting(false) }
  }

  return (
    <Card className="border-primary/30">
      <CardHeader className="pb-3">
        <CardTitle className="text-base">Create staff user</CardTitle>
        <CardDescription>An admin-assigned temporary password will be shown after creation.</CardDescription>
      </CardHeader>
      <CardContent>
        <form onSubmit={submit} className="grid sm:grid-cols-2 gap-3">
          <Input placeholder="Username" value={form.username} onChange={set('username')} required />
          <Input placeholder="Email" type="email" value={form.email} onChange={set('email')} required />
          <Input placeholder="First name" value={form.first_name} onChange={set('first_name')} />
          <Input placeholder="Last name" value={form.last_name} onChange={set('last_name')} />
          <select className="h-10 rounded-md border bg-background px-3 text-sm" value={form.role_type} onChange={set('role_type')}>
            <option value="CLERK">CLERK</option>
            <option value="DOCTOR">DOCTOR</option>
            <option value="ADMIN">ADMIN</option>
          </select>
          <div className="flex items-center justify-end gap-2 sm:col-span-2 pt-1">
            <Button type="button" variant="ghost" onClick={onCancel} disabled={submitting}>Cancel</Button>
            <Button type="submit" disabled={submitting}>
              {submitting && <Loader2 className="h-4 w-4 mr-1 animate-spin" />}
              Create user
            </Button>
          </div>
        </form>
      </CardContent>
    </Card>
  )
}