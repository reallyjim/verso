/**
 * A small, stable number from a text (a "hash"): the same title always gets the same value, so a book
 * keeps its color between renders and visits. Plain 32-bit arithmetic; nothing here needs to be secure.
 */
export function hashText(text: string): number {
  let hash = 0
  for (const char of text) {
    hash = (Math.imul(hash, 31) + (char.codePointAt(0) ?? 0)) >>> 0
  }
  return hash
}
