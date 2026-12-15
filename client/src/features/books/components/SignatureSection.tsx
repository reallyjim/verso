import { useRef, useState } from 'react'
import { ImageUpIcon, Trash2Icon } from 'lucide-react'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { useCanEdit } from '@/features/auth/hooks/useCanEdit'
import { useRemoveSignatureImage, useSetSignatureImage } from '@/features/books/hooks/useCoverMutations'
import type { Copy } from '@/features/books/hooks/useCopies'
import { acceptedImageTypes, imageProblem } from '@/features/books/image-upload'
import { toast } from '@/lib/toast'

/**
 * The "Signature" part of a signed book's page: the signed notes and, optionally, a picture of the signature
 * page (docs/SPEC.md 10.6). The picture is separate from the cover. Anyone can look at it; Members and Admins
 * can add, replace or remove it. A book that is not signed shows nothing here.
 */
export function SignatureSection({ copy }: { copy: Copy }) {
  const canEdit = useCanEdit()
  const hasImage = copy.signatureImageId !== null
  if (!copy.isSigned || (!copy.signedNotes && !hasImage && !canEdit)) return null

  return (
    <section aria-labelledby="signed-heading" className="flex flex-col gap-2">
      <h2 id="signed-heading" className="font-heading font-semibold">
        Signature
      </h2>
      {copy.signedNotes && <p className="whitespace-pre-line italic">{copy.signedNotes}</p>}
      {copy.signatureImageId && (
        <ZoomableSignature imageId={copy.signatureImageId} title={copy.edition.title} />
      )}
      {canEdit && <SignatureImageControls copy={copy} />}
    </section>
  )
}

/** The picture as a thumbnail that opens full size in a popup, like the cover on the same page. */
function ZoomableSignature({ imageId, title }: { imageId: string; title: string }) {
  // Whether the popup is open is ephemeral UI state, so useState, not the URL.
  const [open, setOpen] = useState(false)
  const alt = `Signature page of ${title}`

  return (
    <>
      <button
        type="button"
        onClick={() => {
          setOpen(true)
        }}
        aria-label={`View larger signature page of ${title}`}
        className="w-fit cursor-zoom-in rounded-md focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
      >
        <img
          src={`/api/covers/${imageId}`}
          alt={alt}
          className="max-h-64 max-w-full rounded-md border object-contain"
        />
      </button>
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent
          showCloseButton={false}
          className="w-auto max-w-none gap-0 bg-transparent p-0 ring-0 sm:max-w-none"
        >
          <DialogTitle className="sr-only">{alt}</DialogTitle>
          <DialogDescription className="sr-only">Select the picture to close it.</DialogDescription>
          <button
            type="button"
            onClick={() => {
              setOpen(false)
            }}
            aria-label="Close signature page"
            className="cursor-zoom-out rounded-md focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
          >
            <img
              src={`/api/covers/${imageId}`}
              alt={alt}
              className="block max-h-[92vh] max-w-[95vw] rounded-md object-contain"
            />
          </button>
        </DialogContent>
      </Dialog>
    </>
  )
}

/** Add, replace or remove the picture. Like the cover photo: a hidden file input opened from a button through a ref. */
function SignatureImageControls({ copy }: { copy: Copy }) {
  const fileInput = useRef<HTMLInputElement>(null)
  const setImage = useSetSignatureImage(copy.id)
  const removeImage = useRemoveSignatureImage(copy.id)
  const hasImage = copy.signatureImageId !== null
  const busy = setImage.isPending || removeImage.isPending

  function upload(file: File) {
    const problem = imageProblem(file)
    if (problem) {
      toast({ variant: 'destructive', title: problem })
      return
    }
    setImage.mutate(file, {
      onSuccess: () => {
        toast({ title: hasImage ? 'Signature image replaced' : 'Signature image added' })
      },
      onError: (error) => {
        toast({
          variant: 'destructive',
          title: 'Could not upload the signature image',
          description: error.message,
        })
      },
    })
  }

  return (
    <div className="flex flex-wrap gap-2">
      <input
        ref={fileInput}
        type="file"
        accept={acceptedImageTypes.join(',')}
        aria-label="Picture of the signature page"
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
        {setImage.isPending ? 'Uploading…' : hasImage ? 'Replace signature image' : 'Add signature image'}
      </Button>
      {hasImage && (
        <ConfirmDialog
          trigger={
            <Button variant="ghost" size="sm" disabled={busy}>
              <Trash2Icon aria-hidden="true" />
              Remove signature image
            </Button>
          }
          title="Remove the signature image?"
          description="The picture is deleted. The signed notes stay."
          confirmLabel="Remove image"
          onConfirm={() => {
            removeImage.mutate(undefined, {
              onSuccess: () => {
                toast({ title: 'Signature image removed' })
              },
              onError: (error) => {
                toast({
                  variant: 'destructive',
                  title: 'Could not remove the signature image',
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
