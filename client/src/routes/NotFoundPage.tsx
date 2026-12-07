import { Link } from 'react-router'
import { Button } from '@/components/ui/button'

/** Shown for any path that matches no route (the "*" route). */
export function NotFoundPage() {
  return (
    <section aria-labelledby="not-found-heading" className="space-y-4">
      <h1 id="not-found-heading" className="font-heading text-2xl font-semibold">
        Page not found
      </h1>
      <p className="text-muted-foreground">There is nothing at this address.</p>
      {/* asChild makes the Button style a real <Link>, so it stays a normal, keyboard-accessible link. */}
      <Button asChild variant="outline">
        <Link to="/">Back to the library</Link>
      </Button>
    </section>
  )
}
