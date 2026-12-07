import { useSyncExternalStore } from 'react'
import { isMuted, setMuted, subscribeToMuted } from '@/features/bulk-add/tones'

/** The remembered mute switch for scan tones. The value lives in local storage, outside React. */
export function useMuted() {
  const muted = useSyncExternalStore(subscribeToMuted, isMuted)
  return [muted, setMuted] as const
}
