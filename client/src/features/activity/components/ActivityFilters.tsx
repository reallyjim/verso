import { XIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select'
import { SYSTEM_USER, isFiltered, type ActivityView } from '@/features/activity/activity-view'
import { useUserList } from '@/features/admin/hooks/useUsers'
import {
  actionKeys,
  actionLabels,
  entityTypeKeys,
  entityTypeLabels,
  type ActivityAction,
  type ActivityEntityType,
} from '@/features/activity/labels'

interface ActivityFiltersProps {
  view: ActivityView
  onChange: (changes: Partial<ActivityView>) => void
  onClear: () => void
}

/** User, action, kind and date range. Each is a labelled control; the choices live in the URL. */
export function ActivityFilters({ view, onChange, onClear }: ActivityFiltersProps) {
  const users = useUserList(1)

  return (
    <div className="flex flex-wrap items-end gap-3" role="group" aria-label="Filters">
      <Field label="User" htmlFor="activity-user">
        <NativeSelect
          id="activity-user"
          value={view.user ?? ''}
          onChange={(e) => {
            onChange({ user: e.target.value || undefined })
          }}
        >
          <NativeSelectOption value="">Everyone</NativeSelectOption>
          <NativeSelectOption value={SYSTEM_USER}>System</NativeSelectOption>
          {users.data?.items.map((user) => (
            <NativeSelectOption key={user.id} value={user.id}>
              {user.email}
            </NativeSelectOption>
          ))}
        </NativeSelect>
      </Field>
      <Field label="Action" htmlFor="activity-action">
        <NativeSelect
          id="activity-action"
          value={view.action ?? ''}
          onChange={(e) => {
            onChange({ action: (e.target.value || undefined) as ActivityAction | undefined })
          }}
        >
          <NativeSelectOption value="">All actions</NativeSelectOption>
          {actionKeys.map((action) => (
            <NativeSelectOption key={action} value={action}>
              {actionLabels[action]}
            </NativeSelectOption>
          ))}
        </NativeSelect>
      </Field>
      <Field label="About" htmlFor="activity-entity">
        <NativeSelect
          id="activity-entity"
          value={view.entityType ?? ''}
          onChange={(e) => {
            onChange({ entityType: (e.target.value || undefined) as ActivityEntityType | undefined })
          }}
        >
          <NativeSelectOption value="">Everything</NativeSelectOption>
          {entityTypeKeys.map((type) => (
            <NativeSelectOption key={type} value={type}>
              {entityTypeLabels[type]}
            </NativeSelectOption>
          ))}
        </NativeSelect>
      </Field>
      <Field label="From" htmlFor="activity-from">
        <Input
          id="activity-from"
          type="date"
          className="w-40"
          value={view.from ?? ''}
          max={view.to}
          onChange={(e) => {
            onChange({ from: e.target.value || undefined })
          }}
        />
      </Field>
      <Field label="To" htmlFor="activity-to">
        <Input
          id="activity-to"
          type="date"
          className="w-40"
          value={view.to ?? ''}
          min={view.from}
          onChange={(e) => {
            onChange({ to: e.target.value || undefined })
          }}
        />
      </Field>
      {isFiltered(view) && (
        <Button type="button" variant="ghost" size="sm" onClick={onClear}>
          <XIcon aria-hidden="true" />
          Clear filters
        </Button>
      )}
    </div>
  )
}

function Field({ label, htmlFor, children }: { label: string; htmlFor: string; children: React.ReactNode }) {
  return (
    <div className="flex flex-col gap-1">
      <label htmlFor={htmlFor} className="text-sm text-muted-foreground">
        {label}
      </label>
      {children}
    </div>
  )
}
