export const MAX_PASTE = 100

/** A pasted list: one ISBN per line, or separated by commas or semicolons. Blank entries are skipped. */
export function splitList(text: string): string[] {
  return text
    .split(/[\n,;]+/)
    .map((entry) => entry.trim())
    .filter((entry) => entry !== '')
}
