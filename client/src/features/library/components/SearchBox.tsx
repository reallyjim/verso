import { SearchIcon } from 'lucide-react'
import { useEffect, useEffectEvent, useState } from 'react'
import { Input } from '@/components/ui/input'

/** How long typing must pause before the search runs (docs/SPEC.md 9). */
export const SEARCH_DELAY_MS = 300

interface SearchBoxProps {
  /** The search in the URL ("" for none). */
  query: string
  onSearch: (query: string) => void
}

/**
 * The library's search field. It is a *controlled* input: React state (`text`) holds what is typed, so
 * each keystroke shows at once, while the URL, and so the API request, only changes once typing pauses
 * for 300 ms or Enter is pressed. That keeps the API from being asked for "h", "ho", "hob"...
 */
export function SearchBox({ query, onSearch }: SearchBoxProps) {
  const [text, setText] = useState(query)

  // When the URL's search changes from elsewhere (the back button, "Clear search and filters"), show it.
  // Comparing with the value seen on the previous render and setting state *during render* is React's
  // recommended way to adjust state when a prop changes; an effect would first paint the stale text.
  // Text that only differs by spaces is kept, so a space typed between words is not swallowed.
  const [shownQuery, setShownQuery] = useState(query)
  if (query !== shownQuery) {
    setShownQuery(query)
    if (text.trim() !== query) setText(query)
  }

  // Runs the search unless the URL already has it. An *effect event* always sees the latest props, so a
  // search that fires 300 ms after the last keystroke uses the URL as it is then (with any filter chosen
  // in the meantime), not as it was when the timer started.
  const searchNow = useEffectEvent((value: string) => {
    if (value.trim() !== query) onSearch(value.trim())
  })

  // An effect is right here: it keeps a timer (something outside React) in step with the typed text.
  // Each keystroke changes `text`, so React clears the previous timer (the cleanup) and starts a new one;
  // only a 300 ms pause lets one fire. Leaving the page clears a pending timer too.
  useEffect(() => {
    const timer = window.setTimeout(() => searchNow(text), SEARCH_DELAY_MS)
    return () => window.clearTimeout(timer)
  }, [text])

  return (
    <form
      role="search"
      onSubmit={(event) => {
        event.preventDefault() // stay on the page; Enter searches at once instead of waiting
        if (text.trim() !== query) onSearch(text.trim())
      }}
      className="relative w-full sm:max-w-sm"
    >
      <label htmlFor="library-search" className="sr-only">
        Search books
      </label>
      <SearchIcon
        aria-hidden="true"
        className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground"
      />
      <Input
        id="library-search"
        type="search"
        value={text}
        onChange={(event) => setText(event.target.value)}
        placeholder="Title, author, ISBN, tag or notes"
        autoComplete="off"
        maxLength={200}
        className="pl-8"
      />
    </form>
  )
}
