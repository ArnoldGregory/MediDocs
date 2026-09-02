import React from 'react'
import { cn } from '../../lib/utils'

const statusStyles = {
  Pending: 'bg-amber-100 text-amber-800 border-amber-200',
  Processing: 'bg-blue-100 text-blue-800 border-blue-200',
  Completed: 'bg-emerald-100 text-emerald-800 border-emerald-200',
  Failed: 'bg-red-100 text-red-800 border-red-200',
  PendingReview: 'bg-violet-100 text-violet-800 border-violet-200'
}

export function Badge({ children, className, status }) {
  return (
    <span
      className={cn(
        'inline-flex items-center rounded-full border px-2.5 py-0.5 text-xs font-medium',
        status ? statusStyles[status] || 'bg-slate-100 text-slate-700 border-slate-200' : '',
        className
      )}
    >
      {children}
    </span>
  )
}
