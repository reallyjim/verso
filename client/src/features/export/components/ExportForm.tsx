import { zodResolver } from '@hookform/resolvers/zod'
import { DownloadIcon } from 'lucide-react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { Button } from '@/components/ui/button'
import {
  Field,
  FieldContent,
  FieldDescription,
  FieldLabel,
  FieldLegend,
  FieldSet,
} from '@/components/ui/field'
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group'
import { exportUrl } from '@/features/export/export-url'
import { exportFormSchema, type ExportFormValues } from '@/features/export/schemas'
import type { FilterQuery } from '@/features/library/library-view'

interface ExportFormProps {
  /** The library page's search, filters and sort, from this page's URL. */
  filters: FilterQuery
  /** Labels of the filters in effect; empty when the library page was not narrowed. */
  filterLabels: string[]
  total: number
  /** How many books match the filters, once counted. */
  matching: number | undefined
}

const fileFormats = [
  {
    value: 'Json',
    label: 'JSON',
    description: 'Everything, nested as in Verso. Best for backups and other programs.',
  },
  { value: 'Csv', label: 'CSV', description: 'One row per book. Opens in Excel, Numbers or LibreOffice.' },
] as const

const books = (count: number) => `${String(count)} ${count === 1 ? 'book' : 'books'}`

/**
 * Choose the file and what goes in it; the download link follows the choices.
 *
 * There is no submit step: the export is a plain link, so the browser downloads it like any file. The form
 * still uses React Hook Form for its state, and `useWatch` re-renders this component when a choice changes,
 * so the link's address is always computed from the current values (derived during render, not stored).
 */
export function ExportForm({ filters, filterLabels, total, matching }: ExportFormProps) {
  const narrowed = filterLabels.length > 0
  const form = useForm<ExportFormValues>({
    resolver: zodResolver(exportFormSchema),
    defaultValues: { fileFormat: 'Json', scope: narrowed ? 'filtered' : 'all' },
  })
  const [fileFormat, scope] = useWatch({ control: form.control, name: ['fileFormat', 'scope'] })

  // The sort always applies, so the file lists books in the order the library page showed them. The
  // search and filters only apply when the user keeps them.
  const { sort, dir } = filters
  const href = exportUrl(scope === 'filtered' ? filters : { sort, dir }, fileFormat)
  const count = scope === 'filtered' ? matching : total

  return (
    <form
      noValidate
      aria-label="Export"
      className="flex flex-col gap-6"
      onSubmit={(event) => event.preventDefault()}
    >
      <Controller
        control={form.control}
        name="fileFormat"
        render={({ field }) => (
          <FieldSet>
            <FieldLegend>File format</FieldLegend>
            <RadioGroup name={field.name} value={field.value} onValueChange={field.onChange}>
              {fileFormats.map(({ value, label, description }) => (
                <Field key={value} orientation="horizontal">
                  <RadioGroupItem
                    id={`fileFormat-${value}`}
                    value={value}
                    aria-describedby={`fileFormat-${value}-hint`}
                  />
                  <FieldContent>
                    <FieldLabel htmlFor={`fileFormat-${value}`}>{label}</FieldLabel>
                    <FieldDescription id={`fileFormat-${value}-hint`}>{description}</FieldDescription>
                  </FieldContent>
                </Field>
              ))}
            </RadioGroup>
          </FieldSet>
        )}
      />

      {narrowed && (
        <Controller
          control={form.control}
          name="scope"
          render={({ field }) => (
            <FieldSet>
              <FieldLegend>Books</FieldLegend>
              <RadioGroup name={field.name} value={field.value} onValueChange={field.onChange}>
                <Field orientation="horizontal">
                  <RadioGroupItem
                    id="scope-filtered"
                    value="filtered"
                    aria-describedby="scope-filtered-hint"
                  />
                  <FieldContent>
                    <FieldLabel htmlFor="scope-filtered">
                      Only the current results{matching === undefined ? '' : ` (${books(matching)})`}
                    </FieldLabel>
                    <FieldDescription id="scope-filtered-hint">{filterLabels.join(' · ')}</FieldDescription>
                  </FieldContent>
                </Field>
                <Field orientation="horizontal">
                  <RadioGroupItem id="scope-all" value="all" />
                  <FieldLabel htmlFor="scope-all">The whole library ({books(total)})</FieldLabel>
                </Field>
              </RadioGroup>
            </FieldSet>
          )}
        />
      )}

      <div>
        <Button asChild>
          {/* `download` saves the response as a file instead of opening it; the server names the file. */}
          <a href={href} download>
            <DownloadIcon aria-hidden="true" />
            {count === undefined ? 'Download' : `Download ${books(count)}`}
          </a>
        </Button>
      </div>
    </form>
  )
}
