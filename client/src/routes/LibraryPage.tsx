/** The library page (route "/"). A placeholder until slice (d) adds the book list. */
export function LibraryPage() {
  return (
    <section aria-labelledby="library-heading" className="space-y-2">
      <h1 id="library-heading" className="font-heading text-2xl font-semibold">
        Library
      </h1>
      <p className="text-muted-foreground">Your books will appear here.</p>
    </section>
  )
}
