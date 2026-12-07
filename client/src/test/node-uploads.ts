/// <reference types="node" />
import { Blob as NodeBlob, File as NodeFile } from 'node:buffer'

/**
 * Tests run on Node's fetch, but jsdom (the test "browser") brings its own File, Blob and FormData, and the
 * two do not mix: a jsdom file in Node's multipart body is sent with the wrong length, and jsdom's FormData
 * turns Node's files into the text "[object File]". A real browser uses one consistent set, so the tests
 * swap in Node's. Node's FormData is not exported by name; reading a form body hands us an instance of it.
 */
export async function nodeUploadClasses() {
  const form = await new Request('http://localhost', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: 'probe=1',
  }).formData()
  return { File: NodeFile, Blob: NodeBlob, FormData: form.constructor }
}
