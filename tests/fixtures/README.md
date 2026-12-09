# Recorded book-provider responses

Tests never call Open Library or Google Books (docs/SPEC.md 17). They read these files instead:

- the backend tests through `RecordedBookApis` (tests/Verso.Integration.Tests/BookProviders), which maps a
  request URL to a file here;
- the end-to-end tests through a static web server that serves `openlibrary/` in place of
  https://openlibrary.org (`OPENLIBRARY_BASE_URL`) and `openlibrary/covers/` in place of
  https://covers.openlibrary.org (`OPENLIBRARY_COVERS_BASE_URL`; see README "Tests").

The folder layout mirrors the providers' URL paths.

| File | Source |
|---|---|
| `openlibrary/isbn/9780547928227.json` | Recorded from `https://openlibrary.org/isbn/9780547928227.json` (The Hobbit, 2012 Mariner edition), December 2026. Open Library answers with a redirect to `/books/OL33891995M.json`; the file is the final body. |
| `openlibrary/works/OL27482W.json` | Recorded from `https://openlibrary.org/works/OL27482W.json`, December 2026. |
| `openlibrary/authors/OL26320A.json` | Recorded from `https://openlibrary.org/authors/OL26320A.json`, December 2026. |
| `openlibrary/books/OL33891995M.json` | The same record as `openlibrary/isbn/9780547928227.json`, at the path the cover chain reads it from (`/books/{olid}.json`). |
| `openlibrary/works/OL27482W/editions.json` | **Written by hand** in the shape of `/works/{id}/editions.json`: three editions of The Hobbit (no usable cover; French with cover 777; English paperback with cover 888), to exercise "another edition" (docs/SPEC.md 10.1 step 5). |
| `openlibrary/covers/b/isbn/9780547928227-L.jpg` | **Generated**, not recorded: a plain 300×450 JPEG (a green card with a band) standing in for the cover, so no copyrighted cover art is kept in the repository. Served where `https://covers.openlibrary.org/b/isbn/9780547928227-L.jpg` would be. The copies under `covers/b/id/` (12003329, 777, 888) and `covers/b/olid/OL33891995M-L.jpg` are the same picture, so each step of the chain has a file to find. The Google Books and LibraryThing cover hosts are answered with it too (`RecordedBookApis`). |
| `googlebooks/quota-exceeded.json` | Recorded: Google Books' answer (HTTP 429) to a request without an API key, December 2026. |
| `googlebooks/isbn-9780441013593.json` | **Written by hand** in the shape of a `volumes?q=isbn:` response (Google refuses keyless requests), with HTML in the description to exercise the clean-up. Not a real record. |

To refresh a recording, fetch the URL with `curl -L` and pretty-print it with `python3 -m json.tool`.
