import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { TextareaField } from '@/components/shared/TextareaField'
import { Button } from '@/components/ui/button'
import { MAX_PASTE, splitList } from '@/features/bulk-add/paste-list'

const pasteSchema = z.object({
  list: z
    .string()
    .refine((text) => splitList(text).length > 0, 'Paste at least one ISBN.')
    .refine(
      (text) => splitList(text).length <= MAX_PASTE,
      `Paste at most ${String(MAX_PASTE)} ISBNs at a time.`,
    ),
})

type PasteValues = z.infer<typeof pasteSchema>

/** Adds a pasted list to the queue (docs/SPEC.md 8.5.8); each entry is handled exactly like a scan. */
export function PasteList({ onAdd }: { onAdd: (entries: string[]) => void }) {
  const form = useForm<PasteValues>({ resolver: zodResolver(pasteSchema), defaultValues: { list: '' } })

  return (
    <form
      noValidate
      onSubmit={(event) =>
        void form.handleSubmit((values) => {
          onAdd(splitList(values.list))
          form.reset()
        })(event)
      }
      className="flex flex-col gap-2"
    >
      <TextareaField
        form={form}
        name="list"
        label="Paste ISBNs"
        description={`One per line, or separated by commas. Up to ${String(MAX_PASTE)}.`}
      />
      <Button type="submit" variant="outline" className="self-start">
        Add to queue
      </Button>
    </form>
  )
}
