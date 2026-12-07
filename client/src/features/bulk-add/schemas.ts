import { z } from 'zod'
import type { components } from '@/api/generated/schema'
import { conditionLabels, readingStatusLabels } from '@/features/books/labels'

type CopyInput = components['schemas']['CopyInput']

/**
 * The session defaults (docs/SPEC.md 8.5.4): applied to every copy saved from the session. All optional;
 * as in the book form, values are text as the inputs hold them, and "" means "not set".
 */
const keys = <T extends string>(labels: Record<T, string>) => Object.keys(labels) as [T, ...T[]]
const optional = <T extends string>(labels: Record<T, string>) => z.enum(keys(labels)).or(z.literal(''))
const text = (max: number) => z.string().max(max, `Use at most ${String(max)} characters.`)

export const sessionDefaultsSchema = z.object({
  location: text(200),
  condition: optional(conditionLabels),
  tags: z.array(z.string()).max(50, 'Use at most 50 tags.'),
  readingStatus: optional(readingStatusLabels),
  acquisitionSource: text(200),
  dateAcquired: z.union([z.literal(''), z.iso.date('Enter a date.')]),
})

export type SessionDefaults = z.infer<typeof sessionDefaultsSchema>

export const emptyDefaults: SessionDefaults = {
  location: '',
  condition: '',
  tags: [],
  readingStatus: '',
  acquisitionSource: '',
  dateAcquired: '',
}

const orNull = (value: string) => (value.trim() === '' ? null : value.trim())

/** The copy details every copy in the batch gets. Unset fields take the server's defaults (e.g. Unread). */
export function toCopyInput(defaults: SessionDefaults): CopyInput {
  return {
    tags: defaults.tags,
    // Flags are per book, so a session never sets them; edit a copy afterwards to mark it signed.
    isSigned: false,
    isFirstEdition: false,
    isRareCollectible: false,
    location: orNull(defaults.location),
    condition: defaults.condition || null,
    ...(defaults.readingStatus ? { readingStatus: defaults.readingStatus } : {}),
    acquisitionSource: orNull(defaults.acquisitionSource),
    dateAcquired: orNull(defaults.dateAcquired),
  }
}
