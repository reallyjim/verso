/**
 * Short tones for scan results (docs/SPEC.md 8.5.5), synthesized with the Web Audio API, so there are no
 * audio files. The user's eyes are on the book, so the three outcomes sound clearly different:
 * - success: two quick rising beeps;
 * - already owned: one middle beep, twice as long;
 * - not found or invalid: a low buzz.
 */
export type Tone = 'success' | 'owned' | 'problem'

interface Note {
  frequency: number
  start: number
  duration: number
  wave: OscillatorType
}

const tones: Record<Tone, Note[]> = {
  success: [
    { frequency: 880, start: 0, duration: 0.08, wave: 'sine' },
    { frequency: 1320, start: 0.1, duration: 0.1, wave: 'sine' },
  ],
  owned: [{ frequency: 660, start: 0, duration: 0.22, wave: 'triangle' }],
  problem: [{ frequency: 180, start: 0, duration: 0.35, wave: 'square' }],
}

let context: AudioContext | null = null

export function playTone(tone: Tone) {
  if (isMuted() || typeof window.AudioContext === 'undefined') return
  // One context for the page. Browsers only let it make sound after the user has interacted with the
  // page, which a scan (keystrokes) is.
  context ??= new window.AudioContext()
  const now = context.currentTime
  for (const note of tones[tone]) {
    const oscillator = context.createOscillator()
    const gain = context.createGain()
    oscillator.type = note.wave
    oscillator.frequency.value = note.frequency
    // A quick fade in and out avoids clicks at the start and end of the note.
    gain.gain.setValueAtTime(0, now + note.start)
    gain.gain.linearRampToValueAtTime(0.2, now + note.start + 0.01)
    gain.gain.linearRampToValueAtTime(0, now + note.start + note.duration)
    oscillator.connect(gain).connect(context.destination)
    oscillator.start(now + note.start)
    oscillator.stop(now + note.start + note.duration + 0.02)
  }
}

// The mute switch, remembered in the browser (8.5.5). A tiny store that React reads with
// useSyncExternalStore (see useMuted), so every component showing it agrees.
const MUTED_KEY = 'verso.bulk-add.muted'
const listeners = new Set<() => void>()

export function isMuted(): boolean {
  return window.localStorage.getItem(MUTED_KEY) === 'true'
}

export function setMuted(muted: boolean) {
  window.localStorage.setItem(MUTED_KEY, String(muted))
  listeners.forEach((listener) => listener())
}

export function subscribeToMuted(listener: () => void): () => void {
  listeners.add(listener)
  return () => listeners.delete(listener)
}
