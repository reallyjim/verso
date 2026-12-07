import { z } from 'zod'
import type { components } from '@/api/generated/schema'

/**
 * The export form (route "/export"): which file, and whether to keep the library page's filters. Both are
 * picked from radio buttons, so the schema mostly gives the form its types.
 */
export const exportFormSchema = z.object({
  fileFormat: z.enum(['Json', 'Csv'] satisfies components['schemas']['ExportFileFormat'][]),
  scope: z.enum(['all', 'filtered']),
})

export type ExportFormValues = z.infer<typeof exportFormSchema>
