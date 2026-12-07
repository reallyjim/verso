import { useSyncExternalStore } from 'react'

export interface ToastMessage {
  id: number
  title: string
  description?: string
  variant: 'default' | 'destructive'
}

/**
 * A tiny store for toast messages, outside React, so any code (a mutation callback, a page) can call
 * `toast(...)` without passing anything down. Toasts are UI feedback, not server data, so this is not a
 * second cache. `useToasts` connects a component to the store with useSyncExternalStore: React calls
 * `subscribe` once and re-renders whenever the store says it changed.
 */
let toasts: ToastMessage[] = []
let nextId = 1
const listeners = new Set<() => void>()

function emit() {
  for (const listener of listeners) listener()
}

export function toast(message: Omit<ToastMessage, 'id' | 'variant'> & { variant?: ToastMessage['variant'] }) {
  toasts = [...toasts, { variant: 'default', ...message, id: nextId++ }]
  emit()
}

export function dismissToast(id: number) {
  toasts = toasts.filter((t) => t.id !== id)
  emit()
}

function subscribe(listener: () => void) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

export function useToasts(): ToastMessage[] {
  return useSyncExternalStore(subscribe, () => toasts)
}

/** For tests: start each test with no toasts. */
export function clearToasts() {
  toasts = []
  emit()
}
