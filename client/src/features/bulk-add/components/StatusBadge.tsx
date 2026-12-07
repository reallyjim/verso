import { Badge } from '@/components/ui/badge'
import { statusLabels, type RowStatus } from '@/features/bulk-add/row-status'

const variants: Record<RowStatus, 'secondary' | 'default' | 'outline' | 'destructive'> = {
  'looking-up': 'outline',
  found: 'default',
  owned: 'secondary',
  'not-found': 'destructive',
  invalid: 'destructive',
  error: 'destructive',
}

export function StatusBadge({ status, className }: { status: RowStatus; className?: string }) {
  return (
    <Badge variant={variants[status]} className={className}>
      {statusLabels[status]}
    </Badge>
  )
}
