import React, { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { Check, X, RotateCcw, FileText, RefreshCw, Loader2, Brain, AlertTriangle } from 'lucide-react'
import { documents } from '../lib/api'
import { Button } from '../components/ui/button'
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
import { Spinner } from '../components/ui/table'

// Human-in-the-loop review queue: low-confidence AI extractions wait here
// for a clinician to approve (commit to patients/encounters), reject, or
// reprocess.
export default function ReviewPage() {
  const [rows, setRows] = useState([])
  const [loaded, setLoaded] = useState(false)
  const [busy, setBusy] = useState(null)

  const load = async () => {
    try {
      const res = await documents.reviewQueue()
      setRows(res.data || [])
    } catch {
      toast.error('Failed to load the review queue')
    } finally {
      setLoaded(true)
    }
  }

  useEffect(() => {
    load()
  }, [])

  const act = async (r, decision) => {
    const verb =
      decision === 'APPROVE' ? 'approve' : decision === 'REJECT' ? 'reject' : 'reprocess'
    if (!window.confirm(`${verb[0].toUpperCase() + verb.slice(1)} "${r.file_name}" (doc #${r.id})?`)) return
    setBusy(r.id)
    try {
      await documents.review(r.id, decision)
      toast.success(`Document ${verb}d`)
      load()
    } catch {
      toast.error(`Failed to ${verb} document`)
    } finally {
      setBusy(null)
    }
  }

  const parseJson = (raw) => {
    try {
      return raw ? JSON.parse(raw) : null
    } catch {
      return null
    }
  }

  return (
    <div className="space-y-6">
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold">Review Queue</h1>
          <p className="text-muted-foreground">
            AI extractions with low confidence, waiting for a clinician to approve, reject, or reprocess.
          </p>
        </div>
        <Button variant="ghost" onClick={load} aria-label="Refresh">
          <RefreshCw className="h-4 w-4 mr-1" />
          Refresh
        </Button>
      </div>

      {!loaded && <Spinner className="mx-auto my-12" />}

      {loaded && rows.length === 0 && (
        <div className="rounded-2xl border border-dashed p-16 text-center text-muted-foreground">
          Nothing awaiting review — every extraction met the confidence bar.
        </div>
      )}

      {loaded && rows.length > 0 && (
        <div className="grid gap-4">
          {rows.map((r) => {
            const parsed = parseJson(r.extracted_json)
            const pct = r.confidence != null ? Math.round(r.confidence * 100) : null
            return (
              <Card key={r.id}>
                <CardHeader className="pb-2">
                  <div className="flex items-center justify-between gap-3">
                    <CardTitle className="text-sm flex items-center gap-2 min-w-0">
                      <FileText className="h-4 w-4 shrink-0 text-muted-foreground" />
                      <span className="truncate">{r.file_name}</span>
                    </CardTitle>
                    <div className="flex items-center gap-2 shrink-0">
                      {pct != null && (
                        <Badge className={r.confidence < 0.4 ? 'bg-red-100 text-red-800 border-red-200' : 'bg-amber-100 text-amber-800 border-amber-200'}>
                          {pct}% confidence
                        </Badge>
                      )}
                      <Badge status="PendingReview">Review</Badge>
                    </div>
                  </div>
                  <CardDescription>Doc #{r.id} · uploaded by {r.uploaded_by} on {r.uploaded_on}</CardDescription>
                </CardHeader>
                <CardContent>
                  {parsed && (
                    <div className="grid sm:grid-cols-2 gap-2 mb-4 rounded-xl bg-muted/40 p-3">
                      <Field label="Patient" value={[parsed.patient?.first_name, parsed.patient?.last_name].filter(Boolean).join(' ')} />
                      <Field label="DOB / Gender" value={[parsed.patient?.dob, parsed.patient?.gender].filter(Boolean).join(' · ')} />
                      <Field label="Facility" value={parsed.encounter?.facility} />
                      <Field label="Doctor" value={parsed.encounter?.doctor} />
                      <Field label="Symptoms" value={parsed.encounter?.symptoms} full />
                      <Field label="Diagnoses" value={parsed.encounter?.diagnoses} full />
                      <Field label="Prescriptions" value={parsed.encounter?.prescriptions} full />
                    </div>
                  )}

                  {/* AI Diagnosis Hints */}
                  {parsed && parsed.encounter?.diagnoses && (
                    <div className="mt-3 rounded-xl border border-amber-200 bg-amber-50/50 p-3">
                      <div className="flex items-center gap-2 mb-2">
                        <Brain className="h-4 w-4 text-amber-600" />
                        <span className="text-xs font-bold text-amber-800 uppercase">AI Diagnosis Hints</span>
                        {pct != null && pct < 60 && (
                          <span className="flex items-center gap-1 text-xs text-amber-600 ml-auto">
                            <AlertTriangle className="h-3 w-3" /> Low confidence — verify carefully
                          </span>
                        )}
                      </div>
                      <div className="grid sm:grid-cols-2 gap-2 text-sm">
                        <div>
                          <span className="text-xs font-semibold text-muted-foreground uppercase">Extracted Diagnoses</span>
                          <p className="mt-0.5 whitespace-pre-wrap">{parsed.encounter.diagnoses}</p>
                        </div>
                        {parsed.encounter.symptoms && (
                          <div>
                            <span className="text-xs font-semibold text-muted-foreground uppercase">Supporting Symptoms</span>
                            <p className="mt-0.5 whitespace-pre-wrap">{parsed.encounter.symptoms}</p>
                          </div>
                        )}
                      </div>
                      {pct != null && (
                        <div className="mt-2 flex items-center gap-2">
                          <span className="text-xs text-muted-foreground">Overall confidence:</span>
                          <div className="h-1.5 w-24 rounded-full bg-slate-200 overflow-hidden">
                            <div
                              className={`h-full rounded-full ${pct < 40 ? 'bg-red-500' : pct < 60 ? 'bg-amber-500' : 'bg-emerald-500'}`}
                              style={{ width: `${pct}%` }}
                            />
                          </div>
                          <span className={`text-xs font-bold ${pct < 40 ? 'text-red-600' : pct < 60 ? 'text-amber-600' : 'text-emerald-600'}`}>
                            {pct}%
                          </span>
                        </div>
                      )}
                    </div>
                  )}

                  {!parsed && <p className="text-sm text-muted-foreground mb-4">No structured extraction to review.</p>}

                  <div className="flex flex-wrap items-center gap-2">
                    <Button size="sm" variant="default" className="bg-emerald-600 hover:bg-emerald-700" onClick={() => act(r, 'APPROVE')} disabled={busy === r.id}>
                      {busy === r.id ? <Loader2 className="h-4 w-4 animate-spin" /> : <Check className="h-4 w-4 mr-1" />}
                      Approve
                    </Button>
                    <Button size="sm" variant="outline" className="text-red-700 border-red-200 hover:bg-red-50" onClick={() => act(r, 'REJECT')} disabled={busy === r.id}>
                      <X className="h-4 w-4 mr-1" />
                      Reject
                    </Button>
                    <Button size="sm" variant="outline" onClick={() => act(r, 'REPROCESS')} disabled={busy === r.id}>
                      <RotateCcw className="h-4 w-4 mr-1" />
                      Reprocess
                    </Button>
                  </div>
                </CardContent>
              </Card>
            )
          })}
        </div>
      )}
    </div>
  )
}

function Field({ label, value, full }) {
  if (!value) return null
  return (
    <div className={full ? 'sm:col-span-2' : ''}>
      <div className="text-xs font-semibold text-muted-foreground uppercase">{label}</div>
      <div className="text-sm mt-0.5">{value}</div>
    </div>
  )
}