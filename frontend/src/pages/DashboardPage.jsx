import React, { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { FileText, Users, Stethoscope, CheckCircle2, XCircle, Loader2, Clock } from 'lucide-react'
import { dashboard } from '../lib/api'
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '../components/ui/card'
import { Spinner } from '../components/ui/table'

export default function DashboardPage() {
  const [stats, setStats] = useState(null)

  const load = async () => {
    const res = await dashboard.stats()
    setStats(res.data[0] || {})
  }

  useEffect(() => {
    load()
    const t = setInterval(load, 10000)
    return () => clearInterval(t)
  }, [])

  if (!stats) return <Spinner className="mx-auto my-16" />

  const statCards = [
    { label: 'Documents', value: stats.total_documents, icon: FileText, to: '/upload', tone: 'text-sky-600 bg-sky-50' },
    { label: 'Patients', value: stats.total_patients, icon: Users, to: '/patients', tone: 'text-violet-600 bg-violet-50' },
    { label: 'Encounters', value: stats.total_encounters, icon: Stethoscope, to: '/patients', tone: 'text-emerald-600 bg-emerald-50' },
    { label: 'Processed today', value: stats.processed_today, icon: CheckCircle2, to: '/audit', tone: 'text-amber-600 bg-amber-50' }
  ]

  const statusCards = [
    { label: 'Completed', value: stats.completed_documents, icon: CheckCircle2, tone: 'text-emerald-600', bar: 'bg-emerald-500' },
    { label: 'Pending', value: stats.pending_documents, icon: Clock, tone: 'text-sky-600', bar: 'bg-sky-500' },
    { label: 'Processing', value: stats.processing_documents, icon: Loader2, tone: 'text-amber-600', bar: 'bg-amber-500' },
    { label: 'Failed', value: stats.failed_documents, icon: XCircle, tone: 'text-red-600', bar: 'bg-red-500' }
  ]

  const total = [stats.pending_documents, stats.processing_documents, stats.completed_documents, stats.failed_documents].reduce((a, b) => (a || 0) + (b || 0), 0)

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold">Dashboard</h1>
        <p className="text-muted-foreground">Live overview of the ingestion pipeline and facility records.</p>
      </div>

      <div className="grid grid-cols-4 gap-4">
        {statCards.map((s) => (
          <Card key={s.label}>
            <CardContent className="p-5">
              <div className="flex items-center justify-between">
                <div>
                  <div className="text-3xl font-bold">{s.value ?? 0}</div>
                  <div className="text-sm text-muted-foreground mt-1">{s.label}</div>
                </div>
                <div className={`h-11 w-11 rounded-xl flex items-center justify-center ${s.tone}`}>
                  <s.icon className="h-5 w-5" />
                </div>
              </div>
              <Link to={s.to} className="text-xs text-primary hover:underline mt-2 inline-block">Open →</Link>
            </CardContent>
          </Card>
        ))}
      </div>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Pipeline Status</CardTitle>
          <CardDescription>Documents by processing stage</CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          {total === 0 && <p className="text-sm text-muted-foreground">No documents yet — upload one to kick off the pipeline.</p>}
          {statusCards.map((s) => (
            <div key={s.label} className="space-y-1">
              <div className="flex items-center justify-between text-sm">
                <span className="flex items-center gap-2">
                  <s.icon className={`h-4 w-4 ${s.tone}`} />
                  {s.label}
                </span>
                <span className="font-semibold">{s.value ?? 0}</span>
              </div>
              <div className="h-2 rounded-full bg-muted overflow-hidden">
                <div
                  className={`h-full rounded-full ${s.bar} transition-all`}
                  style={{ width: total ? `${(((s.value ?? 0) / total) * 100).toFixed(1)}%` : '0%' }}
                />
              </div>
            </div>
          ))}
        </CardContent>
      </Card>
    </div>
  )
}