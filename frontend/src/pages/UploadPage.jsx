import React, { useState, useCallback } from 'react'
import { useDropzone } from 'react-dropzone'
import { toast } from 'sonner'
import { UploadCloud, CheckCircle2, XCircle, Loader2, FileText, Save, Undo2, Download } from 'lucide-react'
import { documents } from '../lib/api'
import { Button } from '../components/ui/button'
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
import { Input } from '../components/ui/input'
import { Spinner } from '../components/ui/table'

export default function UploadPage() {
  const [files, setFiles] = useState([])
  const [processing, setProcessing] = useState(false)
  const [selected, setSelected] = useState(null)

  const onDrop = useCallback((accepted) => {
    if (!accepted.length) return
    setFiles((prev) => [...prev, ...accepted.map((f) => ({ file: f, status: 'queued' }))])
  }, [])

  const { getRootProps, getInputProps, isDragActive } = useDropzone({
    onDrop,
    accept: {
      'application/pdf': ['.pdf'],
      'image/*': ['.jpg', '.jpeg', '.png', '.bmp', '.gif', '.tif', '.tiff']
    }
  })

  const uploadAll = async () => {
    setProcessing(true)
    let ok = 0
    for (const item of files) {
      try {
        await documents.upload(item.file)
        item.status = 'uploaded'
        ok++
      } catch {
        item.status = 'error'
      }
    }
    setProcessing(false)
    toast.success(`${ok}/${files.length} uploaded and queued for AI processing`)
    setFiles((prev) => [...prev])
  }

  const viewResult = async (id) => {
    const res = await documents.get(id)
    setSelected(res.data)
  }

  const handleExport = async () => {
    try {
      await documents.exportCsv()
      toast.success('CSV export downloaded')
    } catch {
      toast.error('Failed to export CSV')
    }
  }

  return (
    <div className="space-y-6">
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold">Document Ingestion</h1>
          <p className="text-muted-foreground">Upload scanned PDFs or images of patient records for OCR + AI extraction.</p>
        </div>
        <button
          onClick={handleExport}
          className="inline-flex items-center gap-1 px-3 py-2 text-sm rounded-md border hover:bg-accent"
        >
          <Download className="h-4 w-4" /> Export CSV
        </button>
      </div>

      {/* Dropzone */}
      <div
        {...getRootProps()}
        className={`rounded-2xl border-2 border-dashed p-12 text-center transition-colors cursor-pointer ${
          isDragActive ? 'border-primary bg-primary/5' : 'border-border bg-card hover:border-primary/50'
        }`}
      >
        <input {...getInputProps()} />
        <UploadCloud className="mx-auto h-12 w-12 text-muted-foreground" />
        <p className="mt-3 font-medium">Drag & drop patient records here</p>
        <p className="text-sm text-muted-foreground mt-1">PDF, JPG, PNG — or click to browse</p>
      </div>

      {/* Queue */}
      {files.length > 0 && (
        <Card>
          <CardHeader>
            <CardTitle className="text-base">Upload Queue ({files.length})</CardTitle>
          </CardHeader>
          <CardContent className="space-y-2">
            {files.map((item, i) => (
              <div key={i} className="flex items-center justify-between rounded-xl border px-3 py-2">
                <div className="flex items-center gap-3">
                  <FileText className="h-5 w-5 text-muted-foreground" />
                  <span className="text-sm">{item.file.name}</span>
                </div>
                {item.status === 'queued' && <Badge className="bg-slate-100 text-slate-700">Queued</Badge>}
                {item.status === 'uploaded' && <Badge className="bg-emerald-100 text-emerald-800"><CheckCircle2 className="h-3 w-3 mr-1" />Uploaded</Badge>}
                {item.status === 'error' && <Badge className="bg-red-100 text-red-800"><XCircle className="h-3 w-3 mr-1" />Error</Badge>}
              </div>
            ))}
            <Button onClick={uploadAll} disabled={processing} className="mt-2">
              {processing ? <><Spinner className="h-4 w-4" /> Uploading...</> : 'Upload to pipeline'}
            </Button>
          </CardContent>
        </Card>
      )}

      {/* Split-screen viewer */}
      <Card>
        <CardHeader>
          <CardTitle className="text-base">Record Viewer — AI Extraction</CardTitle>
          <CardDescription>Upload a file, then open it below once processed to view original vs extracted JSON.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
            <RecordList onOpen={viewResult} />
            {selected ? <ViewerPanel doc={selected} /> : <EmptyViewer />}
          </div>
        </CardContent>
      </Card>
    </div>
  )
}

function RecordList({ onOpen }) {
  const [rows, setRows] = useState([])
  const [loaded, setLoaded] = useState(false)

  const load = async () => {
    const res = await documents.audit({ pageSize: 8 })
    setRows(res.data)
    setLoaded(true)
  }

  React.useEffect(() => {
    load()
    const t = setInterval(load, 5000)
    return () => clearInterval(t)
  }, [])

  const removeDoc = async (id, name) => {
    if (!window.confirm(`Remove "${name}" from the queue? This deletes the file.`)) return
    try {
      await documents.del(id)
      toast.success('Document removed')
      load()
    } catch {
      toast.error('Failed to remove document')
    }
  }

  const retryDoc = async (r) => {
    try {
      await documents.retry(r.id)
      toast.success(`Requeued "${r.file_name}"`)
      load()
    } catch {
      toast.error('Failed to requeue document')
    }
  }

  return (
    <div className="space-y-2 border rounded-xl p-3 max-h-[500px] overflow-auto">
      {!loaded && <Spinner className="mx-auto my-6" />}
      {loaded && rows.length === 0 && <p className="text-sm text-muted-foreground text-center py-8">No documents yet.</p>}
      {rows.map((r) => (
        <div key={r.id} className="rounded-lg border p-3 hover:bg-accent transition-colors">
          <button
            onClick={() => onOpen(r.id)}
            className="w-full text-left"
          >
            <div className="flex items-center justify-between">
              <span className="text-sm font-medium truncate">{r.file_name}</span>
              <Badge status={r.status}>{r.status}</Badge>
            </div>
            <div className="text-xs text-muted-foreground mt-1">Doc #{r.id}</div>
          </button>
          {r.status === 'Failed' && (
            <div className="flex gap-2 mt-2">
              <button
                onClick={() => retryDoc(r)}
                className="text-xs px-2 py-1 rounded-md border border-emerald-200 text-emerald-700 hover:bg-emerald-50"
              >
                Retry
              </button>
              <button
                onClick={() => removeDoc(r.id, r.file_name)}
                className="text-xs px-2 py-1 rounded-md border border-red-200 text-red-700 hover:bg-red-50"
              >
                Remove
              </button>
            </div>
          )}
        </div>
      ))}
    </div>
  )
}

function ViewerPanel({ doc }) {
  const parsed = (() => {
    try { return doc.extracted_json ? JSON.parse(doc.extracted_json) : null } catch { return null }
  })()
  const [preview, setPreview] = useState(null)
  const [edits, setEdits] = useState(null)
  const [saving, setSaving] = useState(false)

  const confidence = doc.confidence != null ? Math.round(Number(doc.confidence) * 100) : null
  const confidenceColor = confidence == null ? 'bg-slate-200' : confidence < 40 ? 'bg-red-500' : confidence < 70 ? 'bg-amber-500' : 'bg-emerald-500'

  const startEdit = () => {
    if (!parsed) return
    setEdits({ ...parsed, patient: { ...parsed.patient }, encounter: { ...parsed.encounter } })
  }

  const updateField = (section, key, value) => {
    setEdits((prev) => ({ ...prev, [section]: { ...prev[section], [key]: value } }))
  }

  const saveEdits = async () => {
    setSaving(true)
    try {
      await documents.saveExtraction(doc.id, JSON.stringify(edits))
      toast.success('Extraction corrected and saved')
      setEdits(null)
      // Reload the doc to reflect changes
      const res = await documents.get(doc.id)
      Object.assign(doc, res.data)
    } catch {
      toast.error('Failed to save correction')
    } finally {
      setSaving(false)
    }
  }

  const openPreview = async () => {
    try {
      const blob = await documents.download(doc.id)
      setPreview({ url: URL.createObjectURL(blob), name: doc.file_name, type: blob.type })
    } catch {
      toast.error('Failed to load original file')
    }
  }

  const closePreview = () => {
    if (preview) URL.revokeObjectURL(preview.url)
    setPreview(null)
  }

  const active = edits || parsed

  return (
    <div className="space-y-3 border rounded-xl p-4 max-h-[500px] overflow-auto">
      <div className="flex items-center justify-between">
        <span className="text-sm font-medium">#{doc.id}</span>
        <div className="flex items-center gap-2">
          <button onClick={openPreview} className="text-xs px-2 py-1 rounded-md border border-sky-200 text-sky-700 hover:bg-sky-50">
            View original
          </button>
          <Badge status={doc.status}>{doc.status}</Badge>
        </div>
      </div>

      {/* Confidence bar */}
      {confidence != null && (
        <div className="space-y-1">
          <div className="flex items-center justify-between text-xs">
            <span className="font-semibold text-muted-foreground uppercase">Confidence</span>
            <span className={`font-bold ${confidence < 40 ? 'text-red-600' : confidence < 70 ? 'text-amber-600' : 'text-emerald-600'}`}>
              {confidence}%
            </span>
          </div>
          <div className="h-2 rounded-full bg-slate-100 overflow-hidden">
            <div className={`h-full rounded-full transition-all ${confidenceColor}`} style={{ width: `${confidence}%` }} />
          </div>
          {confidence < 60 && (
            <p className="text-xs text-amber-600">Low confidence — review the extracted fields below and correct any errors.</p>
          )}
        </div>
      )}

      {doc.status === 'Failed' && (
        <p className="text-sm text-red-600">{doc.error_message}</p>
      )}

      {active && (
        <div className="space-y-2">
          <div className="flex items-center justify-between">
            <span className="text-xs font-semibold text-muted-foreground uppercase">Extracted Fields</span>
            {edits ? (
              <div className="flex gap-1">
                <Button size="sm" variant="ghost" onClick={() => setEdits(null)} disabled={saving}>
                  <Undo2 className="h-3 w-3 mr-1" /> Revert
                </Button>
                <Button size="sm" onClick={saveEdits} disabled={saving} className="bg-emerald-600 hover:bg-emerald-700">
                  {saving ? <Loader2 className="h-3 w-3 mr-1 animate-spin" /> : <Save className="h-3 w-3 mr-1" />}
                  Save
                </Button>
              </div>
            ) : (
              <Button size="sm" variant="outline" onClick={startEdit}>Edit</Button>
            )}
          </div>
          <EditableField label="First name" value={active.patient?.first_name} section="patient" field="first_name" edits={edits} update={updateField} />
          <EditableField label="Last name" value={active.patient?.last_name} section="patient" field="last_name" edits={edits} update={updateField} />
          <EditableField label="DOB" value={active.patient?.dob} section="patient" field="dob" edits={edits} update={updateField} />
          <EditableField label="Gender" value={active.patient?.gender} section="patient" field="gender" edits={edits} update={updateField} />
          <EditableField label="National ID" value={active.patient?.national_id} section="patient" field="national_id" edits={edits} update={updateField} />
          <EditableField label="Phone" value={active.patient?.phone} section="patient" field="phone" edits={edits} update={updateField} />
          <EditableField label="Facility" value={active.encounter?.facility} section="encounter" field="facility" edits={edits} update={updateField} />
          <EditableField label="Doctor" value={active.encounter?.doctor} section="encounter" field="doctor" edits={edits} update={updateField} />
          <EditableField label="Symptoms" value={active.encounter?.symptoms} section="encounter" field="symptoms" edits={edits} update={updateField} multiline />
          <EditableField label="Diagnoses" value={active.encounter?.diagnoses} section="encounter" field="diagnoses" edits={edits} update={updateField} multiline />
          <EditableField label="Prescriptions" value={active.encounter?.prescriptions} section="encounter" field="prescriptions" edits={edits} update={updateField} multiline />
        </div>
      )}

      {!active && doc.status === 'Completed' && (
        <p className="text-sm">No structured JSON extracted.</p>
      )}
      {!active && (doc.status === 'Pending' || doc.status === 'Processing') && (
        <p className="text-sm text-muted-foreground flex items-center gap-2">
          <Spinner className="h-3 w-3" /> AI extracting...
        </p>
      )}

      {doc.ocr_text && (
        <div className="pt-2">
          <div className="text-xs font-semibold text-muted-foreground uppercase mb-1">OCR text</div>
          <pre className="text-xs bg-muted rounded-lg p-3 whitespace-pre-wrap max-h-60 overflow-auto">{doc.ocr_text}</pre>
          {parsed && (
            <div className="mt-3 rounded-xl border border-sky-200 bg-sky-50/50 p-3">
              <div className="text-xs font-bold text-sky-800 uppercase mb-2">Source Comparison — AI vs Raw OCR</div>
              <div className="grid sm:grid-cols-2 gap-3 text-sm">
                <div>
                  <span className="text-xs font-semibold text-muted-foreground uppercase">Extracted Patient</span>
                  <p className="mt-0.5 text-sm">{[parsed.patient?.first_name, parsed.patient?.last_name].filter(Boolean).join(' ') || '—'}</p>
                  <p className="text-xs text-muted-foreground">DOB: {parsed.patient?.dob || '—'} · Gender: {parsed.patient?.gender || '—'}</p>
                </div>
                <div>
                  <span className="text-xs font-semibold text-muted-foreground uppercase">Extracted Encounter</span>
                  <p className="mt-0.5 text-sm">Doctor: {parsed.encounter?.doctor || '—'}</p>
                  <p className="text-xs text-muted-foreground">Facility: {parsed.encounter?.facility || '—'}</p>
                </div>
                <div className="sm:col-span-2">
                  <span className="text-xs font-semibold text-muted-foreground uppercase">OCR snippet match</span>
                  <p className="mt-0.5 text-xs whitespace-pre-wrap line-clamp-4">{doc.ocr_text.slice(0, 500)}{doc.ocr_text.length > 500 ? '...' : ''}</p>
                </div>
              </div>
            </div>
          )}
        </div>
      )}

      {preview && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-6" onClick={closePreview}>
          <div className="bg-white rounded-2xl w-full max-w-3xl max-h-[90vh] flex flex-col overflow-hidden" onClick={(e) => e.stopPropagation()}>
            <div className="flex items-center justify-between px-4 py-3 border-b">
              <span className="text-sm font-medium truncate">{preview.name}</span>
              <button onClick={closePreview} className="text-xs px-2 py-1 rounded-md border hover:bg-muted">Close</button>
            </div>
            <div className="flex-1 overflow-auto">
              {preview.type === 'application/pdf' ? (
                <iframe title={preview.name} src={preview.url} className="w-full h-[70vh]" />
              ) : (
                <img src={preview.url} alt={preview.name} className="mx-auto p-4" />
              )}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

function EditableField({ label, value, section, field, edits, update, multiline }) {
  const displayValue = value ?? ''
  if (!edits) {
    if (!displayValue) return null
    return (
      <div className="rounded-lg bg-muted/50 p-2">
        <div className="text-xs font-semibold text-muted-foreground uppercase">{label}</div>
        <div className={`text-sm mt-0.5 ${multiline ? 'whitespace-pre-wrap' : ''}`}>{displayValue}</div>
      </div>
    )
  }
  return (
    <div className="rounded-lg bg-muted/30 border border-primary/20 p-2">
      <div className="text-xs font-semibold text-muted-foreground uppercase mb-1">{label}</div>
      {multiline ? (
        <textarea
          value={edits[section]?.[field] ?? ''}
          onChange={(e) => update(section, field, e.target.value)}
          className="w-full rounded-md border bg-background px-2 py-1 text-sm resize-y min-h-[60px]"
        />
      ) : (
        <Input
          value={edits[section]?.[field] ?? ''}
          onChange={(e) => update(section, field, e.target.value)}
          className="h-8 text-sm"
        />
      )}
    </div>
  )
}

function EmptyViewer() {
  return (
    <div className="flex items-center justify-center border rounded-xl text-muted-foreground text-sm">
      Select a processed record to view its extraction
    </div>
  )
}
