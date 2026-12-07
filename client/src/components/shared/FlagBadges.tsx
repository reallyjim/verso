import { Badge } from '@/components/ui/badge'

interface Flags {
  isSigned: boolean
  isFirstEdition: boolean
  isRareCollectible: boolean
}

/** The Signed, First edition and Rare badges shown on cards and the detail page (docs/SPEC.md 9). */
export function FlagBadges({ isSigned, isFirstEdition, isRareCollectible }: Flags) {
  const flags = [isSigned && 'Signed', isFirstEdition && 'First edition', isRareCollectible && 'Rare'].filter(
    (flag): flag is string => Boolean(flag),
  )
  if (flags.length === 0) return null

  return (
    <ul aria-label="Flags" className="flex flex-wrap gap-1">
      {flags.map((flag) => (
        <li key={flag}>
          <Badge variant="secondary">{flag}</Badge>
        </li>
      ))}
    </ul>
  )
}
