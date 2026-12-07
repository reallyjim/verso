import { useRef } from 'react'
import { ImageUpIcon, Trash2Icon } from 'lucide-react'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { Button } from '@/components/ui/button'
import type { Copy } from '@/features/books/hooks/useCopies'
import { useRemoveCopyCover, useSetCopyCover } from '@/features/books/hooks/useCoverMutations'
import { toast } from '@/lib/toast'

const acceptedTypes = ['image/jpeg', 'image/png', 'image/webp']
const maxBytes = 5 * 1024 * 1024 // the server's limit too (docs/SPEC.md 10)

/**
 * Add, replace or remove your own photo of this copy (for example the signed title page).
 *
 * The file input is hidden and opened from a normal button through a ref: `useRef` gives a handle to the
 * real DOM element, like holding a reference to a WinForms control, without causing re-renders. The
 * quick type and size check here only saves a pointless upload; the server checks the content properly.
 */
export function CoverPhotoControls({ copy }: { copy: Copy }) {
  const fileInput = useRef<HTMLInputElement>(null)
  const setCover = useSetCopyCover(copy.id)
  const removeCover = useRemoveCopyCover(copy.id)
  const hasPhoto = copy.userCoverImageId !== null
  const busy = setCover.isPending || removeCover.isPending

  function upload(file: File) {
    if (!acceptedTypes.includes(file.type)) {
      toast({ variant: 'destructive', title: 'Use a JPEG, PNG or WebP picture' })
      return
    }
    if (file.size > maxBytes) {
      toast({ variant: 'destructive', title: 'The picture is larger than 5 MB' })
      return
    }
    setCover.mutate(file, {
      onSuccess: () => {
        toast({ title: hasPhoto ? 'Photo replaced' : 'Photo added' })
      },
      onError: (error) => {
        toast({ variant: 'destructive', title: 'Could not upload the photo', description: error.message })
      },
    })
  }

  return (
    <div className="flex flex-col gap-2">
      <input
        ref={fileInput}
        type="file"
        accept={acceptedTypes.join(',')}
        aria-label="Photo of your copy"
        className="sr-only"
        tabIndex={-1}
        onChange={(event) => {
          const file = event.target.files?.[0]
          event.target.value = '' // so choosing the same file again still counts as a change
          if (file) upload(file)
        }}
      />
      <Button variant="outline" size="sm" disabled={busy} onClick={() => fileInput.current?.click()}>
        <ImageUpIcon aria-hidden="true" />
        {setCover.isPending ? 'Uploading…' : hasPhoto ? 'Replace photo' : 'Add your photo'}
      </Button>
      {hasPhoto && (
        <ConfirmDialog
          trigger={
            <Button variant="ghost" size="sm" disabled={busy}>
              <Trash2Icon aria-hidden="true" />
              Remove photo
            </Button>
          }
          title="Remove your photo?"
          description="The book's own cover is shown again. Your photo is deleted."
          confirmLabel="Remove photo"
          onConfirm={() => {
            removeCover.mutate(undefined, {
              onSuccess: () => {
                toast({ title: 'Photo removed' })
              },
              onError: (error) => {
                toast({
                  variant: 'destructive',
                  title: 'Could not remove the photo',
                  description: error.message,
                })
              },
            })
          }}
        />
      )}
    </div>
  )
}
