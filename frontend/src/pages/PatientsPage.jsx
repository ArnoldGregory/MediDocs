import React, { useEffect, useState } from 'react'
import { patients } from '../lib/api'
import { Card, CardContent, CardHeader, CardTitle } from '../components/ui/card'
import { Input } from '../components/ui/input'
import { Badge } from '../components/ui/badge'
import { Spinner } from '../components/ui/table'

export default function PatientsPage() {
  const [rows, setRows] = useState([])
  const [loading, setLoading] = useState(true)
  const [term, setTerm] = useState('')
  const [selected, setSelected] = useState(null)

  const load = async () => {
    setLoading(true)
    const res = await patients.list({ term })
    setRows(res.data)
    setLoading(false)
  }

  useEffect(() => {
    const t = setTimeout(load, 300)
    return () => clearTimeout(t)
  }, [term])

  const open = async (id) => {
    const res = await patients.get(id)
    setSelected(res.data)
  }

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold">Patient Files</h1>
        <p className="text-muted-foreground">Browse patients and their full document/encounter timeline.</p>
      </div>

      <div className="grid grid-cols-2 gap-6">
        {/* Left: patient list */}
        <Card>
          <CardHeader>
            <CardTitle className="text-base">Patients</CardTitle>
            <Input placeholder="Search by name or number..." value={term} onChange={(e) => setTerm(e.target.value)} />
          </CardHeader>
          <CardContent className="space-y-2 max-h-[70vh] overflow-auto">
            {loading && <Spinner className="mx-auto my-6" />}
            {!loading && rows.map((p) => (
              <button
                key={p.id}
                onClick={() => open(p.id)}
                className="w-full text-left rounded-xl border p-3 hover:bg-accent transition-colors"
              >
                <div className="flex items-center justify-between">
                  <span className="font-medium text-sm">{p.first_name} {p.last_name}</span>
                  <span className="text-xs text-muted-foreground">{p.patient_number}</span>
                </div>
                <div className="text-xs text-muted-foreground mt-1">
                  {p.gender || '—'} · {p.dob ? new Date(p.dob).toDateString() : 'N/A'}
                </div>
              </button>
            ))}
            {!loading && rows.length === 0 && <p className="text-center text-muted-foreground py-8">No patients found.</p>}
          </CardContent>
        </Card>

        {/* Right: timeline */}
        <Card>
          <CardHeader>
            <CardTitle className="text-base">Timeline</CardTitle>
          </CardHeader>
          <CardContent className="max-h-[70vh] overflow-auto">
            {!selected && <p className="text-center text-muted-foreground pt-10">Select a patient to view their records.</p>}
            {selected && (
              <div className="space-y-4">
                <div className="flex items-center justify-between">
                  <div className="font-semibold">
                    {selected.patient.first_name} {selected.patient.last_name}
                  </div>
                  <Badge>{selected.patient.gender !== null ? selected.patient.gender : ''}</Badge>
                </div>

                <div>
                  <div className="text-xs font-semibold text-muted-foreground uppercase mb-2">Documents ({selected.documents?.length || 0})</div>
                  <div className="space-y-1.5">
                    {selected.documents?.map((d) => (
                      <div key={d.id} className="flex items-center justify-between rounded-lg border px-3 py-2 text-sm">
                        <span className="truncate">{d.file_name}</span>
                        <Badge status={d.status}>{d.status}</Badge>
                      </div>
                    ))}
                  </div>
                </div>

                <div>
                  <div className="text-xs font-semibold text-muted-foreground uppercase mb-2">Encounters ({selected.encounters?.length || 0})</div>
                  <div className="space-y-3">
                    {selected.encounters?.map((e) => (
                      <div key={e.id} className="border rounded-xl p-3 space-y-2">
                        <div className="flex justify-between text-sm">
                          <span className="font-medium">{e.facility || 'Facility'}</span>
                          <span className="text-xs text-muted-foreground">
                            {e.encounter_date ? new Date(e.encounter_date).toDateString() : ''}
                          </span>
                        </div>
                        <div className="text-xs text-muted-foreground">Dr: {e.doctor || '—'}</div>
                        {e.diagnoses && <div className="text-sm"><span className="font-medium">Dx:</span> {e.diagnoses}</div>}
                        {e.prescriptions && <div className="text-sm text-muted-foreground">Rx: {e.prescriptions}</div>}
                      </div>
                    ))}
                  </div>
                </div>
              </div>
            )}
          </CardContent>
        </Card>
      </div>
    </div>
  )
}
