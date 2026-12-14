import { useState } from 'react'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { BookCover } from '@/features/books/components/BookCover'

interface ZoomableCoverProps {
  coverId?: string | null
  title: string
  author?: string | null
}

/**
 * A book cover that opens full size in a popup when clicked; clicking the large image closes it again.
 *
 * Only a real cover is zoomable: the generated placeholder has nothing more to show. The open flag is
 * ephemeral UI state, so it is `useState` rather than part of the URL (CLAUDE.md frontend rule 3).
 */
export function ZoomableCover({ coverId, title, author }: ZoomableCoverProps) {
  const [open, setOpen] = useState(false)

  if (!coverId) return <BookCover coverId={coverId} title={title} author={author} />

  return (
    <>
      {/* A real <button> gives keyboard and screen-reader access that a clickable <img> would not. */}
      <button
        type="button"
        onClick={() => {
          setOpen(true)
        }}
        aria-label={`View larger cover of ${title}`}
        className="cursor-zoom-in rounded-md focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
      >
        <BookCover coverId={coverId} title={title} author={author} />
      </button>
      <Dialog open={open} onOpenChange={setOpen}>
        {/* Radix requires a title; the picture itself is the visible content, so the title is for screen readers. */}
        <DialogContent
          showCloseButton={false}
          className="w-auto max-w-none gap-0 bg-transparent p-0 ring-0 sm:max-w-none"
        >
          <DialogTitle className="sr-only">Cover of {title}</DialogTitle>
          <DialogDescription className="sr-only">Select the cover to close it.</DialogDescription>
          <button
            type="button"
            onClick={() => {
              setOpen(false)
            }}
            aria-label="Close cover"
            className="cursor-zoom-out rounded-md focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
          >
            <img
              src={`/api/covers/${coverId}`}
              alt={`Cover of ${title}`}
              className="block max-h-[92vh] max-w-[95vw] rounded-md object-contain"
            />
          </button>
        </DialogContent>
      </Dialog>
    </>
  )
}
