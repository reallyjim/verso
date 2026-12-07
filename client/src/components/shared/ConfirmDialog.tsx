import type { ReactNode } from 'react'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from '@/components/ui/alert-dialog'

interface ConfirmDialogProps {
  /** The button that opens the dialog, e.g. <Button variant="destructive">Delete</Button>. */
  trigger: ReactNode
  title: string
  description: string
  confirmLabel: string
  onConfirm: () => void
  /** Where focus goes when the dialog closes; by default, back to the button that opened it. */
  onCloseAutoFocus?: (event: Event) => void
}

/**
 * Asks before a destructive action (docs/SPEC.md 12.4). Radix's AlertDialog traps focus inside the dialog,
 * starts on Cancel, closes on Escape and returns focus to the trigger, so keyboard users are safe by default.
 * The dialog keeps its own open/closed state; nothing outside needs to know.
 */
export function ConfirmDialog({
  trigger,
  title,
  description,
  confirmLabel,
  onConfirm,
  onCloseAutoFocus,
}: ConfirmDialogProps) {
  return (
    <AlertDialog>
      <AlertDialogTrigger asChild>{trigger}</AlertDialogTrigger>
      <AlertDialogContent onCloseAutoFocus={onCloseAutoFocus}>
        <AlertDialogHeader>
          <AlertDialogTitle>{title}</AlertDialogTitle>
          <AlertDialogDescription>{description}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>Cancel</AlertDialogCancel>
          <AlertDialogAction variant="destructive" onClick={onConfirm}>
            {confirmLabel}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
