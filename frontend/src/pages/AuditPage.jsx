import React, { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { documents } from '../lib/api'
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow, Spinner } from '../components/ui/table'

export default function AuditPage() {
  const [rows, setRows] = useState([])
  const [counts, setCounts] = useState({})
  const [loading, setLoading] = useState(true)
  const [filter, setFilter] = useState('')

  const load = async () => {
    const res = await documents.audit(filter ? { status: filter } : {})
    setRows(res.data)
    const c = await documents.statusCounts()
    const obj = {}
    c.data.forEach((r) => (obj[r.status] = r.cnt))
    setCounts(obj)
    setLoading(false)
  }

  useEffect(() => {
    load()
    const t = setInterval(load, 8000)
    return () => clearInterval(t)
  }, [filter])

  const removeDoc = async (id, name) => {
    if (!window.confirm(`Remove "${name}"? This deletes the file and its record.`)) return
    try {
      await documents.del(id)
      toast.success('Document removed')
      load()
    } catch {
      toast.error('Failed to remove document')
    }
  }

  const total = Object.values(counts).reduce((a, b) => a + Number(b || 0), 0)

  const statCards = [
    { label: 'Total', value: total, color: 'text-foreground' },
    { label: 'Pending', value: counts.Pending || 0, color: 'text-amber-600' },
    { label: 'Processing', value: counts.Processing || 0, color: 'text-blue-600' },
    { label: 'Completed', value: counts.Completed || 0, color: 'text-emerald-600' },
    { label: 'Failed', value: counts.Failed || 0, color: 'text-red-600' }
  ]

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold">Processing Audit Trail</h1>
        <p className="text-muted-foreground">Live status of every uploaded document through the OCR → AI → vector pipeline.</p>
      </div>

      <div className="grid grid-cols-5 gap-4">
        {statCards.map((s) => (
          <Card key={s.label}>
            <CardContent className="p-4">
              <div className="text-xs text-muted-foreground">{s.label}</div>
              <div className={`text-3xl font-bold ${s.color}`}>{s.value}</div>
            </CardContent>
          </Card>
        ))}
      </div>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Documents</CardTitle>
          <CardDescription>Filter by processing status</CardDescription>
          <div className="flex gap-2 pt-2">
            {['', 'Pending', 'Processing', 'Completed', 'Failed'].map((s) => (
              <button
                key={s || 'all'}
                onClick={() => setFilter(s)}
                className={`px-3 py-1 rounded-full text-xs font-medium border transition-colors ${
                  filter === s ? 'bg-primary text-primary-foreground border-primary' : 'bg-card hover:bg-accent'
                }`}
              >
                {s || 'All'}
              </button>
            ))}
          </div>
        </CardHeader>
        <CardContent>
          {loading ? (
            <Spinner className="mx-auto my-8" />
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>ID</TableHead>
                  <TableHead>File</TableHead>
                  <TableHead>Status</TableHead>
                  <TableHead>Type</TableHead>
                  <TableHead>Size</TableHead>
                  <TableHead>Uploaded</TableHead>
                  <TableHead>Processed</TableHead>
                  <TableHead></TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {rows.length === 0 && (
                  <TableRow>
                    <TableCell colSpan={7} className="text-center text-muted-foreground py-8">No documents</TableCell>
                  </TableRow>
                )}
                {rows.map((r) => (
                  <TableRow key={r.id}>
                    <TableCell>#{r.id}</TableCell>
                    <TableCell className="max-w-[220px] truncate">{r.file_name}</TableCell>
                    <TableCell><Badge status={r.status}>{r.status}</Badge></TableCell>
                    <TableCell className="uppercase text-xs">{r.file_type}</TableCell>
                    <TableCell>{formatBytes(r.file_size)}</TableCell>
                    <TableCell className="text-xs">{r.uploaded_on}</TableCell>
                    <TableCell className="text-xs">{r.processed_on || '—'}</TableCell>
                    <TableCell>
                      {r.status === 'Failed' && (
                        <Button variant="ghost" size="sm" onClick={() => removeDoc(r.id, r.file_name)} className="text-red-600 hover:text-red-700">
                          Remove
                        </Button>
                      )}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>
    </div>
  )
}

function formatBytes(b) {
  if (!b) return '—'
  const kb = b / 1024
  if (kb < 1024) return `${kb.toFixed(1)} KB`
  return `${(kb / 1024).toFixed(1)} MB`
}
