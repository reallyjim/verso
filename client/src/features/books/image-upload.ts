/** What the browser accepts for a picture upload; the server's limit is the same (docs/SPEC.md 10). */
export const acceptedImageTypes = ['image/jpeg', 'image/png', 'image/webp']
export const maxImageBytes = 5 * 1024 * 1024

/**
 * A quick check before uploading, so an obviously wrong file does not travel to the server. The server
 * checks the content properly. Returns the message to show, or null if the file is fine.
 */
export function imageProblem(file: File): string | null {
  if (!acceptedImageTypes.includes(file.type)) return 'Use a JPEG, PNG or WebP picture'
  if (file.size > maxImageBytes) return 'The picture is larger than 5 MB'
  return null
}
