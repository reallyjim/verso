import {
  Toast,
  ToastClose,
  ToastDescription,
  ToastProvider,
  ToastTitle,
  ToastViewport,
} from '@/components/ui/toast'
import { dismissToast, useToasts } from '@/lib/toast'

/**
 * Renders the toasts raised with `toast(...)` from '@/lib/toast'. Mounted once, in App. Radix announces
 * each toast to screen readers, pauses the timer while hovered or focused, and closes on Escape or swipe.
 */
export function Toaster() {
  const toasts = useToasts()
  return (
    <ToastProvider duration={5000} swipeDirection="right">
      {toasts.map((t) => (
        <Toast
          key={t.id}
          variant={t.variant}
          defaultOpen
          onOpenChange={(open) => {
            if (!open) dismissToast(t.id)
          }}
        >
          <div className="grid gap-1">
            <ToastTitle>{t.title}</ToastTitle>
            {t.description && <ToastDescription>{t.description}</ToastDescription>}
          </div>
          <ToastClose />
        </Toast>
      ))}
      <ToastViewport />
    </ToastProvider>
  )
}
