import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { copyKeys } from '@/features/books/hooks/book-keys'

/** Uploads the user's own photo of a copy, shown instead of the edition's cover. */
export function useSetCopyCover(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (file: File) =>
      unwrap(
        api.POST('/api/copies/{id}/cover', {
          params: { path: { id } },
          // The generated types describe the file as a string (OpenAPI's "binary"); what is actually sent
          // is the FormData built by bodySerializer, which the browser encodes as multipart/form-data.
          body: { file: file.name },
          bodySerializer: () => {
            const form = new FormData()
            form.append('file', file)
            return form
          },
        }),
      ),
    // The copy (detail and lists) now has a different picture and version.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: copyKeys.all }),
  })
}

export function useRemoveCopyCover(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => unwrap(api.DELETE('/api/copies/{id}/cover', { params: { path: { id } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: copyKeys.all }),
  })
}
