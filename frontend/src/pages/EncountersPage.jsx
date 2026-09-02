import React, { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { Stethoscope, RefreshCw, Search, Edit3, Save, Loader2, ChevronRight, ChevronLeft, Download } from 'lucide-react'
import { encounters } from '../lib/api'
import { Button } from '../components/ui/button'
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
import { Input } from '../components/ui/input'
import { Spinner } from '../components/ui/table'

export default function EncountersPage() {
  const [rows, setRows] = useState([])
  const [loaded, setLoaded] = useState(false)
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState(null)
  const [editing, setEditing] = useState(null)
  const [saving, setSaving] = useState(false)
  const [term, setTerm] = useState('')

  const load = async (p = page) => {
    try {
      const res = term
        ? await encounters.search(term)
        : await encounters.list({ page: p, pageSize: 20 })
      setRows(res.data || [])
    } catch {
      toast.error('Failed to load encounters')
    } finally {
      setLoaded(true)
    }
  }

  useEffect(() => { load() }, [page])

  const search = (e) => {
    e.preventDefault()
    setPage(1)
    load(1)
  }

  const openDetail = async (id) => {
    try {
      const res = await encounters.get(id)
      setSelected(res.data)
      setEditing(null)
    } catch {
      toast.error('Failed to load encounter detail')
    }
  }

  const handleExport = async () => {
    try {
      await encounters.exportCsv()
      toast.success('CSV export downloaded')
    } catch {
      toast.error('Failed to export CSV')
    }
  }

  const startEdit = () => {
    if (!selected) return
    setEditing({
      doctor: selected.doctor || '',
      symptoms: selected.symptoms || '',
      diagnoses: selected.diagnoses || '',
      prescriptions: selected.prescriptions || '',
      notes: selected.notes || ''
    })
  }

  const saveEdit = async () => {
    setSaving(true)
    try {
      await encounters.update(selected.id, editing)
      toast.success('Encounter updated')
      setEditing(null)
      const res = await encounters.get(selected.id)
      setSelected(res.data)
      load()
    } catch {
      toast.error('Failed to save encounter')
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className="space-y-6">
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold">Encounters</h1>
          <p className="text-muted-foreground">Clinical encounters linked to patients, viewable and editable.</p>
        </div>
        <div className="flex items-center gap-2">
          <button
            onClick={handleExport}
            className="inline-flex items-center gap-1 px-3 py-2 text-sm rounded-md border hover:bg-accent"
          >
            <Download className="h-4 w-4" /> Export CSV
          </button>
          <Button variant="ghost" onClick={() => load()} aria-label="Refresh">
            <RefreshCw className="h-4 w-4 mr-1" /> Refresh
          </Button>
        </div>
      </div>

      <form onSubmit={search} className="flex gap-2">
        <div className="relative flex-1">
          <Search className="absolute left-3 top-1/2 -translate-y-1/2 h-4 w-4 text-muted-foreground" />
          <Input
            value={term}
            onChange={(e) => setTerm(e.target.value)}
            placeholder="Search by patient, doctor, diagnosis..."
            className="pl-9"
          />
        </div>
        <Button type="submit" variant="outline">Search</Button>
      </form>

      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
        {/* Encounter list */}
        <div className="lg:col-span-1 space-y-2">
          <Card>
            <CardHeader className="pb-2">
              <CardTitle className="text-sm flex items-center gap-2">
                <Stethoscope className="h-4 w-4" /> Encounter List
              </CardTitle>
              <CardDescription>{rows.length} encounter(s) · Page {page}</CardDescription>
            </CardHeader>
            <CardContent className="space-y-1 max-h-[600px] overflow-auto p-2">
              {!loaded && <Spinner className="mx-auto my-6" />}
              {loaded && rows.length === 0 && <p className="text-sm text-muted-foreground text-center py-8">No encounters found.</p>}
              {rows.map((r) => (
                <button
                  key={r.id}
                  onClick={() => openDetail(r.id)}
                  className={`w-full text-left rounded-lg border p-3 text-sm transition-colors ${
                    selected?.id === r.id ? 'bg-primary/10 border-primary/30' : 'hover:bg-accent'
                  }`}
                >
                  <div className="flex items-center justify-between">
                    <span className="font-medium truncate">
                      {r.first_name} {r.last_name}
                    </span>
                    <Badge className="bg-sky-100 text-sky-800">#{r.id}</Badge>
                  </div>
                  <div className="text-xs text-muted-foreground mt-1">
                    {r.doctor || '—'} · {r.encounter_date ? new Date(r.encounter_date).toLocaleDateString() : '—'}
                  </div>
                </button>
              ))}
            </CardContent>
          </Card>
          {!term && (
            <div className="flex items-center justify-between">
              <Button variant="ghost" size="sm" onClick={() => setPage((p) => Math.max(1, p - 1))} disabled={page <= 1}>
                <ChevronLeft className="h-4 w-4" /> Prev
              </Button>
              <Button variant="ghost" size="sm" onClick={() => setPage((p) => p + 1)} disabled={rows.length < 20}>
                Next <ChevronRight className="h-4 w-4" />
              </Button>
            </div>
          )}
        </div>

        {/* Detail panel */}
        <div className="lg:col-span-2">
          {!selected && (
            <Card className="h-full flex items-center justify-center min-h-[400px]">
              <CardContent className="text-center text-muted-foreground">
                Select an encounter from the list to view details
              </CardContent>
            </Card>
          )}
          {selected && (
            <Card>
              <CardHeader className="pb-3">
                <div className="flex items-center justify-between">
                  <CardTitle className="text-base">
                    Encounter #{selected.id} — {selected.first_name} {selected.last_name}
                  </CardTitle>
                  <div className="flex items-center gap-2">
                    {editing ? (
                      <>
                        <Button size="sm" variant="ghost" onClick={() => setEditing(null)} disabled={saving}>Cancel</Button>
                        <Button size="sm" onClick={saveEdit} disabled={saving} className="bg-emerald-600 hover:bg-emerald-700">
                          {saving ? <Loader2 className="h-3 w-3 mr-1 animate-spin" /> : <Save className="h-3 w-3 mr-1" />} Save
                        </Button>
                      </>
                    ) : (
                      <Button size="sm" variant="outline" onClick={startEdit}>
                        <Edit3 className="h-3 w-3 mr-1" /> Edit
                      </Button>
                    )}
                  </div>
                </div>
                <CardDescription>
                  {selected.patient_number || '—'} · {selected.encounter_date ? new Date(selected.encounter_date).toLocaleString() : '—'}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-4">
                <div className="grid grid-cols-2 gap-3">
                  <Field label="Facility" value={selected.facility} />
                  <Field label="Doctor" value={selected.doctor} editing={!!editing} editKey="doctor" edits={editing} setEdits={setEditing} />
                  <Field label="Patient DOB" value={selected.dob} />
                  <Field label="Gender" value={selected.gender} />
                </div>

                <Field label="Symptoms" value={selected.symptoms} editing={!!editing} editKey="symptoms" edits={editing} setEdits={setEditing} multiline />
                <Field label="Diagnoses" value={selected.diagnoses} editing={!!editing} editKey="diagnoses" edits={editing} setEdits={setEditing} multiline />
                <Field label="Prescriptions" value={selected.prescriptions} editing={!!editing} editKey="prescriptions" edits={editing} setEdits={setEditing} multiline />
                <Field label="Clinical Notes" value={selected.notes} editing={!!editing} editKey="notes" edits={editing} setEdits={setEditing} multiline />
              </CardContent>
            </Card>
          )}
        </div>
      </div>
    </div>
  )
}

function Field({ label, value, editing, editKey, edits, setEdits, multiline }) {
  const displayValue = value ?? '—'
  if (editing && edits) {
    return (
      <div className="rounded-lg bg-muted/30 border border-primary/20 p-2">
        <div className="text-xs font-semibold text-muted-foreground uppercase mb-1">{label}</div>
        {multiline ? (
          <textarea
            value={edits[editKey] ?? ''}
            onChange={(e) => setEdits((prev) => ({ ...prev, [editKey]: e.target.value }))}
            className="w-full rounded-md border bg-background px-2 py-1 text-sm resize-y min-h-[80px]"
          />
        ) : (
          <Input
            value={edits[editKey] ?? ''}
            onChange={(e) => setEdits((prev) => ({ ...prev, [editKey]: e.target.value }))}
            className="h-8 text-sm"
          />
        )}
      </div>
    )
  }
  return (
    <div className="rounded-lg bg-muted/50 p-2">
      <div className="text-xs font-semibold text-muted-foreground uppercase">{label}</div>
      <div className={`text-sm mt-0.5 ${multiline ? 'whitespace-pre-wrap' : ''}`}>{displayValue}</div>
    </div>
  )
}