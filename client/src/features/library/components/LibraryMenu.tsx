import { EllipsisVerticalIcon, ImageDownIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { useFindMissingCovers } from '@/features/books/hooks/useCoverMutations'
import { toast } from '@/lib/toast'

/**
 * The library page's "more" menu. For now one action, "Find missing covers" (docs/SPEC.md 10.4): the server
 * queues every book without a cover (not found over 7 days ago, or never finished) and says how many.
 */
export function LibraryMenu() {
  const findMissing = useFindMissingCovers()

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="outline" size="icon" aria-label="More library actions">
          <EllipsisVerticalIcon aria-hidden="true" />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        <DropdownMenuItem
          disabled={findMissing.isPending}
          onSelect={() => {
            findMissing.mutate(undefined, {
              onSuccess: ({ queued }) => {
                toast(
                  queued === 0
                    ? { title: 'No missing covers to look for' }
                    : {
                        title: `Looking for ${String(queued)} ${queued === 1 ? 'cover' : 'covers'}`,
                        description: 'They appear here as they are found.',
                      },
                )
              },
              onError: (error) => {
                toast({
                  variant: 'destructive',
                  title: 'Could not look for covers',
                  description: error.message,
                })
              },
            })
          }}
        >
          <ImageDownIcon aria-hidden="true" />
          Find missing covers
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
