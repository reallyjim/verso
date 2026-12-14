import { Badge, type badgeVariants } from '@/components/ui/badge'
import type { VariantProps } from 'class-variance-authority'

interface Flags {
  isSigned: boolean
  isFirstEdition: boolean
  isRareCollectible: boolean
}

/** The Signed, First edition and Rare badges shown on cards and the detail page (docs/SPEC.md 9). */
export function FlagBadges({ isSigned, isFirstEdition, isRareCollectible }: Flags) {
  const flags: { label: string; variant: NonNullable<VariantProps<typeof badgeVariants>['variant']> }[] = []
  if (isSigned) flags.push({ label: 'Signed', variant: 'signed' })
  if (isFirstEdition) flags.push({ label: 'First edition', variant: 'firstEdition' })
  if (isRareCollectible) flags.push({ label: 'Rare', variant: 'rare' })
  if (flags.length === 0) return null

  return (
    <ul aria-label="Flags" className="flex flex-wrap gap-1">
      {flags.map(({ label, variant }) => (
        <li key={label}>
          <Badge variant={variant}>{label}</Badge>
        </li>
      ))}
    </ul>
  )
}
