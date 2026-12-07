import { LayoutGridIcon, ListIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'

type Presentation = 'grid' | 'list'

/**
 * Grid or list. Two toggle buttons: `aria-pressed` tells screen readers which one is on, the way a
 * checkbox's checked state would.
 */
export function ViewToggle({
  value,
  onChange,
}: {
  value: Presentation
  onChange: (value: Presentation) => void
}) {
  const options = [
    { value: 'grid', label: 'Grid', Icon: LayoutGridIcon },
    { value: 'list', label: 'List', Icon: ListIcon },
  ] as const

  return (
    <div role="group" aria-label="Show books as" className="flex gap-1">
      {options.map(({ value: option, label, Icon }) => (
        <Button
          key={option}
          type="button"
          size="sm"
          variant={value === option ? 'secondary' : 'ghost'}
          aria-pressed={value === option}
          onClick={() => onChange(option)}
        >
          <Icon aria-hidden="true" />
          {label}
        </Button>
      ))}
    </div>
  )
}
