import { Volume2Icon, VolumeXIcon } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { FormAlert } from '@/components/shared/FormAlert'
import { Button } from '@/components/ui/button'
import { useMe } from '@/features/auth/hooks/useMe'
import { useCreateCopiesBatch } from '@/features/books/hooks/useCopyMutations'
import { LastScanPanel } from '@/features/bulk-add/components/LastScanPanel'
import { ManualEditionDialog } from '@/features/bulk-add/components/ManualEditionDialog'
import { PasteList } from '@/features/bulk-add/components/PasteList'
import { QueueItem } from '@/features/bulk-add/components/QueueItem'
import { ScanInput } from '@/features/bulk-add/components/ScanInput'
import { SessionDefaultsPanel } from '@/features/bulk-add/components/SessionDefaultsPanel'
import { useBulkSession } from '@/features/bulk-add/hooks/useBulkSession'
import { useMuted } from '@/features/bulk-add/hooks/useMuted'
import { useQueueLookups } from '@/features/bulk-add/hooks/useQueueLookups'
import { normalizeScan } from '@/features/bulk-add/normalizeScan'
import { isSaveable, needsAttention, statusOf, toneFor } from '@/features/bulk-add/row-status'
import { sessionDefaultsSchema, toCopyInput } from '@/features/bulk-add/schemas'
import type { IsbnRow } from '@/features/bulk-add/session'
import { playTone } from '@/features/bulk-add/tones'
import { toast } from '@/lib/toast'

/** The batch endpoint takes at most 100 items (docs/SPEC.md 8.5.6); a longer queue is saved in parts. */
const BATCH_SIZE = 100

/**
 * Bulk add (route "/books/bulk", docs/SPEC.md 8.5). The session is stored per user, so the page waits for
 * the signed-in user (already loaded by the route guard) and starts the session with their ID.
 */
export function BulkAddPage() {
  const me = useMe().data
  if (!me) return null
  // `key` gives each user their own session component, and so their own stored queue.
  return <BulkAddSession key={me.id} userId={me.id} />
}

function BulkAddSession({ userId }: { userId: string }) {
  const [session, dispatch] = useBulkSession(userId)
  const scanInput = useRef<HTMLInputElement>(null)
  const [manualIsbn, setManualIsbn] = useState<string | null>(null)
  const [defaultsKey, setDefaultsKey] = useState(0)
  const [saveError, setSaveError] = useState<string | null>(null)
  const [muted, setMuted] = useMuted()
  const saveBatch = useCreateCopiesBatch()

  // Everything below is derived during render from the queue (client state) and the lookups (server
  // state). Nothing is copied into more state, so the two cannot drift apart.
  const isbnRows = session.rows.filter((r): r is IsbnRow => r.kind === 'isbn')
  const lookups = useQueueLookups(isbnRows.map((r) => r.isbn13))
  const lookupOf = (key: string) => {
    const row = session.rows.find((r) => r.key === key)
    return row?.kind === 'isbn' ? lookups.get(row.isbn13) : undefined
  }
  const rows = session.rows.map((row) => {
    const lookup = lookupOf(row.key)
    return { row, lookup, status: statusOf(row, lookup) }
  })
  const toSave = rows.filter(({ row, status }) => isSaveable(row, status))
  const copiesToSave = toSave.reduce((sum, { row }) => sum + (row.kind === 'isbn' ? row.quantity : 0), 0)
  const last = rows.find(({ row }) => row.key === session.lastScan?.key)

  // The tone for the last scan (docs/SPEC.md 8.5.5). Playing a sound is a side effect outside React, so it
  // is an effect. It runs when a new scan is accepted (seq) or when that scan's lookup finishes (status);
  // a re-render for any other reason changes neither, so the tone does not repeat. After a reload there is
  // no last scan, so restoring the queue is silent.
  const scanSeq = session.lastScan?.seq
  const lastStatus = last?.status
  useEffect(() => {
    if (scanSeq === undefined || lastStatus === undefined) return
    const tone = toneFor(lastStatus)
    if (tone) playTone(tone)
  }, [scanSeq, lastStatus])

  /**
   * Puts the cursor back in the scan input after an action (8.5.2), so the next scan lands there. Not
   * while the user is typing in another field or a dialog is open: that would steal their focus.
   */
  function refocus() {
    const active = document.activeElement
    const elsewhere =
      active instanceof HTMLElement &&
      active !== scanInput.current &&
      (active.matches('input, textarea, select, [contenteditable="true"]') ||
        active.closest('[role="dialog"], [role="alertdialog"]') !== null)
    if (!elsewhere) scanInput.current?.focus()
  }

  /** Scanned, typed and pasted input all arrive here and go through normalizeScan (CLAUDE.md rule 16). */
  function accept(raw: string, fromPaste: boolean) {
    const result = normalizeScan(raw)
    if (result.ok) {
      dispatch({ type: 'isbn', isbn13: result.isbn13, at: Date.now(), fromPaste })
    } else if (result.reason !== 'empty') {
      // Not crypto.randomUUID(): browsers only offer it over HTTPS, and Verso may run on plain http.
      const key = `invalid-${String(Date.now())}-${String(Math.random())}`
      dispatch({ type: 'invalid', key, raw: raw.trim(), message: result.message })
    }
  }

  async function save() {
    setSaveError(null)
    const defaults = sessionDefaultsSchema.safeParse(session.defaults)
    if (!defaults.success) {
      setSaveError('Fix the session defaults before saving.')
      return
    }
    const copy = toCopyInput(defaults.data)
    const items = toSave.flatMap(({ row, lookup }) =>
      row.kind === 'isbn' && lookup?.data?.edition
        ? [{ key: row.key, editionId: lookup.data.edition.id, quantity: row.quantity }]
        : [],
    )

    const saved: string[] = []
    const failed: { key: string; error: string }[] = []
    let created = 0
    try {
      for (let start = 0; start < items.length; start += BATCH_SIZE) {
        const part = items.slice(start, start + BATCH_SIZE)
        const result = await saveBatch.mutateAsync({
          items: part.map(({ editionId, quantity }) => ({ editionId, quantity, copy })),
        })
        created += result.copiesCreated
        for (const item of result.items) {
          const key = part[item.index]?.key
          if (key === undefined) continue
          if (item.status === 'Created') saved.push(key)
          else
            failed.push({
              key,
              error:
                Object.values(item.errors ?? {})
                  .flat()
                  .join(' ') || 'Not saved.',
            })
        }
      }
    } catch {
      setSaveError('The books could not be saved. Check your connection and try again.')
    }

    // Whatever was saved leaves the queue, even if a later part failed.
    dispatch({ type: 'saved', saved, failed })
    if (created > 0) {
      toast({ title: `Added ${String(created)} ${created === 1 ? 'book' : 'books'}` })
    }
    if (failed.length > 0) {
      toast({
        variant: 'destructive',
        title: `${String(failed.length)} ${failed.length === 1 ? 'book was' : 'books were'} not saved`,
      })
    }
    refocus()
  }

  const counters = [
    { label: 'Scanned', value: rows.length },
    { label: 'Found', value: rows.filter(({ status }) => status === 'found' || status === 'owned').length },
    { label: 'Need attention', value: rows.filter(({ status }) => needsAttention(status)).length },
  ]

  return (
    <section aria-labelledby="bulk-heading" className="flex flex-col gap-6">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h1 id="bulk-heading" className="font-heading text-2xl font-semibold">
          Bulk add
        </h1>
        <Button
          type="button"
          variant="ghost"
          aria-pressed={muted}
          onClick={() => {
            setMuted(!muted)
            refocus()
          }}
        >
          {muted ? <VolumeXIcon aria-hidden="true" /> : <Volume2Icon aria-hidden="true" />}
          {muted ? 'Sound off' : 'Sound on'}
        </Button>
      </div>

      <div className="grid gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
        <div className="flex flex-col gap-6">
          <ScanInput inputRef={scanInput} onScan={(raw) => accept(raw, false)} />
          <LastScanPanel row={last?.row} status={last?.status} lookup={last?.lookup?.data} />
          <dl aria-label="Session counts" className="grid grid-cols-3 gap-2 text-center">
            {counters.map(({ label, value }) => (
              <div key={label} className="rounded-lg border p-2">
                <dt className="text-xs text-muted-foreground">{label}</dt>
                <dd className="font-heading text-2xl font-semibold tabular-nums">{value}</dd>
              </div>
            ))}
          </dl>
          <details className="rounded-lg border p-4">
            <summary className="cursor-pointer font-medium">Session defaults</summary>
            <p className="mt-1 mb-4 text-sm text-muted-foreground">
              Every book saved from this session gets these.
            </p>
            <SessionDefaultsPanel
              key={defaultsKey}
              defaults={session.defaults}
              onChange={(defaults) => dispatch({ type: 'setDefaults', defaults })}
            />
          </details>
          <details className="rounded-lg border p-4">
            <summary className="cursor-pointer font-medium">Paste a list</summary>
            <div className="mt-4">
              <PasteList
                onAdd={(entries) => {
                  entries.forEach((entry) => accept(entry, true))
                }}
              />
            </div>
          </details>
        </div>

        <div className="flex flex-col gap-4">
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="font-heading text-lg font-semibold">Queue</h2>
            <div className="ml-auto flex gap-2">
              <ConfirmDialog
                trigger={
                  <Button type="button" variant="outline" disabled={session.rows.length === 0}>
                    Clear session
                  </Button>
                }
                title="Clear this session?"
                description="The queue and the session defaults are removed. Books already saved stay in your library."
                confirmLabel="Clear session"
                onConfirm={() => {
                  dispatch({ type: 'clear' })
                  setDefaultsKey((k) => k + 1) // remount the defaults form with the cleared values
                }}
                onCloseAutoFocus={(event) => {
                  event.preventDefault()
                  scanInput.current?.focus()
                }}
              />
              <Button
                type="button"
                disabled={copiesToSave === 0 || saveBatch.isPending}
                onClick={() => void save()}
              >
                {saveBatch.isPending
                  ? 'Saving…'
                  : `Save ${String(copiesToSave)} ${copiesToSave === 1 ? 'book' : 'books'}`}
              </Button>
            </div>
          </div>
          <FormAlert message={saveError} />
          {rows.length === 0 ? (
            <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">
              Scanned books appear here. Nothing is saved until you press Save.
            </p>
          ) : (
            <ul aria-label="Queue" className="flex flex-col gap-2">
              {rows.map(({ row, lookup, status }) => (
                <li key={row.key}>
                  <QueueItem
                    row={row}
                    status={status}
                    lookup={lookup?.data}
                    onQuantity={(quantity) => {
                      dispatch({ type: 'setQuantity', key: row.key, quantity })
                      refocus()
                    }}
                    onAddAnother={(addAnother) => {
                      dispatch({ type: 'setAddAnother', key: row.key, addAnother })
                      refocus()
                    }}
                    onRemove={() => {
                      dispatch({ type: 'remove', key: row.key })
                      refocus()
                    }}
                    onEnterManually={() => {
                      if (row.kind === 'isbn') setManualIsbn(row.isbn13)
                    }}
                    onRetry={() => {
                      void lookup?.refetch()
                      refocus()
                    }}
                  />
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>

      <ManualEditionDialog
        isbn13={manualIsbn}
        onClose={() => setManualIsbn(null)}
        onCloseAutoFocus={(event) => {
          event.preventDefault()
          scanInput.current?.focus()
        }}
      />
    </section>
  )
}
