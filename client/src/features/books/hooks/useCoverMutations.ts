import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { restartCoverPolling } from '@/features/books/cover-polling'
import { attentionKeys } from '@/features/attention/hooks/attention-keys'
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
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: copyKeys.all }),
        // A new or removed photo changes the Needs attention "No cover" list.
        queryClient.invalidateQueries({ queryKey: attentionKeys.all }),
      ]),
  })
}

export function useRemoveCopyCover(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => unwrap(api.DELETE('/api/copies/{id}/cover', { params: { path: { id } } })),
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: copyKeys.all }),
        // A new or removed photo changes the Needs attention "No cover" list.
        queryClient.invalidateQueries({ queryKey: attentionKeys.all }),
      ]),
  })
}

/** Uploads the picture of a signed copy's signature page (POST /api/copies/{id}/signature-image). */
export function useSetSignatureImage(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (file: File) =>
      unwrap(
        api.POST('/api/copies/{id}/signature-image', {
          params: { path: { id } },
          // Same multipart trick as the cover photo above.
          body: { file: file.name },
          bodySerializer: () => {
            const form = new FormData()
            form.append('file', file)
            return form
          },
        }),
      ),
    // Only the copy changes; the signature image is on its page, not on cards, and not in Needs attention.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: copyKeys.all }),
  })
}

export function useRemoveSignatureImage(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => unwrap(api.DELETE('/api/copies/{id}/signature-image', { params: { path: { id } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: copyKeys.all }),
  })
}

/**
 * "Refresh cover" (docs/SPEC.md 10.4): asks the server to look the edition's cover up again. The answer is
 * the edition, now Pending; the copy's detail query (which polls while Pending) shows the new cover when it
 * arrives, so the mutation only has to mark the copy queries stale and give them a fresh polling window.
 */
export function useRefreshEditionCover(editionId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () =>
      unwrap(api.POST('/api/editions/{id}/cover/refresh', { params: { path: { id: editionId } } })),
    onSuccess: () => {
      restartCoverPolling(queryClient, copyKeys.all)
      return Promise.all([
        queryClient.invalidateQueries({ queryKey: copyKeys.all }),
        queryClient.invalidateQueries({ queryKey: attentionKeys.all }),
      ])
    },
  })
}

/** "Find missing covers" on the library page (docs/SPEC.md 10.4). Resolves to how many editions were queued. */
export function useFindMissingCovers() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => unwrap(api.POST('/api/covers/find-missing')),
    onSuccess: () => {
      restartCoverPolling(queryClient, copyKeys.all)
      return Promise.all([
        queryClient.invalidateQueries({ queryKey: copyKeys.all }),
        queryClient.invalidateQueries({ queryKey: attentionKeys.all }),
      ])
    },
  })
}
