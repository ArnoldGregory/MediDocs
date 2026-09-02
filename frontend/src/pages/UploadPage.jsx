import React, { useState, useCallback } from 'react'
import { useDropzone } from 'react-dropzone'
import { toast } from 'sonner'
import { UploadCloud, CheckCircle2, XCircle, Loader2, FileText } from 'lucide-react'
import { documents } from '../lib/api'
import { Button } from '../components/ui/button'
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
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

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold">Document Ingestion</h1>
        <p className="text-muted-foreground">Upload scanned PDFs or images of patient records for OCR + AI extraction.</p>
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
        <CardContent className="grid grid-cols-2 gap-6">
          <RecordList onOpen={viewResult} />
          {selected ? <ViewerPanel doc={selected} /> : <EmptyViewer />}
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

      {doc.status === 'Failed' && (
        <p className="text-sm text-red-600">{doc.error_message}</p>
      )}

      {parsed && (
        <div className="space-y-2">
          <FieldRow label="First name" value={parsed.patient?.first_name} />
          <FieldRow label="Last name" value={parsed.patient?.last_name} />
          <FieldRow label="DOB" value={parsed.patient?.dob} />
          <FieldRow label="Gender" value={parsed.patient?.gender} />
          <FieldRow label="Facility" value={parsed.encounter?.facility} />
          <FieldRow label="Doctor" value={parsed.encounter?.doctor} />
          <FieldRow label="Symptoms" value={parsed.encounter?.symptoms} multiline />
          <FieldRow label="Diagnoses" value={parsed.encounter?.diagnoses} multiline />
          <FieldRow label="Prescriptions" value={parsed.encounter?.prescriptions} multiline />
        </div>
      )}

      {!parsed && doc.status === 'Completed' && (
        <p className="text-sm">No structured JSON extracted.</p>
      )}
      {!parsed && (doc.status === 'Pending' || doc.status === 'Processing') && (
        <p className="text-sm text-muted-foreground flex items-center gap-2">
          <Spinner className="h-3 w-3" /> AI extracting...
        </p>
      )}

      {doc.ocr_text && (
        <div className="pt-2">
          <div className="text-xs font-semibold text-muted-foreground uppercase mb-1">OCR text</div>
          <pre className="text-xs bg-muted rounded-lg p-3 whitespace-pre-wrap max-h-60 overflow-auto">{doc.ocr_text}</pre>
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

function FieldRow({ label, value, multiline }) {
  if (!value) return null
  return (
    <div className="rounded-lg bg-muted/50 p-2">
      <div className="text-xs font-semibold text-muted-foreground uppercase">{label}</div>
      <div className={`text-sm mt-0.5 ${multiline ? 'whitespace-pre-wrap' : ''}`}>{value}</div>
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
