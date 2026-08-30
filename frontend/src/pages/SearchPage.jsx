import React, { useState } from 'react'
import { toast } from 'sonner'
import { Search as SearchIcon } from 'lucide-react'
import { search } from '../lib/api'
import { Button } from '../components/ui/button'
import { Input } from '../components/ui/input'
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
import { Spinner } from '../components/ui/table'

export default function SearchPage() {
  const [query, setQuery] = useState('')
  const [rows, setRows] = useState([])
  const [loading, setLoading] = useState(false)
  const [searched, setSearched] = useState(false)

  const run = async (e) => {
    e?.preventDefault()
    if (!query.trim()) return
    setLoading(true)
    setSearched(true)
    try {
      const res = await search.semantic(query)
      setRows(res.data)
    } catch (err) {
      toast.error('Search failed — is the worker running?')
    } finally {
      setLoading(false)
    }
  }

  const suggestions = [
    'patients treated for malaria in the last 3 months',
    'resistance to Artemether',
    'pulmonary tuberculosis',
    'peptic ulcer disease'
  ]

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold">Global Semantic Search</h1>
        <p className="text-muted-foreground">Ask a natural-language question across every ingested health record.</p>
      </div>

      <form onSubmit={run} className="flex gap-2">
        <div className="relative flex-1">
          <SearchIcon className="absolute left-3 top-1/2 -translate-y-1/2 h-4 w-4 text-muted-foreground" />
          <Input
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder='e.g. "Show me all patients resistant to Artemether"'
            className="pl-9 h-12"
          />
        </div>
        <Button type="submit" className="h-12 px-6" disabled={loading}>
          {loading ? <Spinner className="h-4 w-4" /> : 'Search'}
        </Button>
      </form>

      <div className="flex flex-wrap gap-2">
        {suggestions.map((s) => (
          <button
            key={s}
            onClick={() => { setQuery(s); }}
            className="px-3 py-1 rounded-full border text-xs text-muted-foreground hover:bg-accent hover:text-accent-foreground"
          >
            {s}
          </button>
        ))}
      </div>

      <div className="space-y-3">
        {loading && <Spinner className="mx-auto my-8" />}

        {!loading && searched && rows.length === 0 && (
          <Card><CardContent className="p-8 text-center text-muted-foreground">No matches found.</CardContent></Card>
        )}

        {!loading && rows.map((r) => (
          <SearchResult key={r.id} r={r} />
        ))}
      </div>
    </div>
  )
}

function SearchResult({ r }) {
  const score = r._semantic_score
  const patient = r.patient || {}
  const name = [patient.first_name, patient.last_name].filter(Boolean).join(' ') || 'Unknown patient'

  return (
    <Card>
      <CardContent className="p-5 space-y-3">
        <div className="flex items-center justify-between">
          <div>
            <div className="font-semibold">{name}</div>
            <div className="text-xs text-muted-foreground">
              {patient.patient_number} · {/^\d{4}-/.test(r.encounter_date || '') ? r.encounter_date : ''}
            </div>
          </div>
          <div className="flex items-center gap-2">
            {score != null && <Badge className="bg-violet-100 text-violet-800">Semantic {score}</Badge>}
            <Badge className="bg-sky-100 text-sky-800">Encounter #{r.id}</Badge>
          </div>
        </div>

        <div className="grid grid-cols-2 gap-3 text-sm">
          <div>
            <div className="text-xs font-semibold text-muted-foreground uppercase mb-1">Doctor / Facility</div>
            <div>{r.doctor || '—'}</div>
            <div className="text-muted-foreground text-xs">{r.facility || ''}</div>
          </div>
          <div>
            <div className="text-xs font-semibold text-muted-foreground uppercase mb-1">Clinical date</div>
            <div>{r.encounter_date ? new Date(r.encounter_date).toDateString() : '—'}</div>
          </div>
        </div>

        <div>
          <div className="text-xs font-semibold text-muted-foreground uppercase mb-1">Diagnoses</div>
          <div className="text-sm">{truncate(r.diagnoses, 200)}</div>
        </div>
        <div>
          <div className="text-xs font-semibold text-muted-foreground uppercase mb-1">Prescriptions</div>
          <div className="text-sm text-muted-foreground">{truncate(r.prescriptions, 200) || '—'}</div>
        </div>
      </CardContent>
    </Card>
  )
}

function truncate(s, n) {
  if (!s) return ''
  return s.length > n ? s.slice(0, n) + '…' : s
}
