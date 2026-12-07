import { z } from 'zod'

/**
 * Zod schemas describe each form's fields and rules once; React Hook Form uses them to validate on the
 * client, and `z.infer` derives the TypeScript type, so the rules and the type cannot drift apart. The
 * server still validates everything; these checks just give faster feedback.
 */

// The API's policy (docs/SPEC.md 7): at least 12 characters, no other composition rules.
const newPassword = z.string().min(12, 'Use at least 12 characters.')

export const loginSchema = z.object({
  email: z.email('Enter a valid email address.'),
  password: z.string().min(1, 'Enter your password.'),
})
export type LoginValues = z.infer<typeof loginSchema>

export const changePasswordSchema = z
  .object({
    currentPassword: z.string().min(1, 'Enter your current password.'),
    newPassword,
    confirmPassword: z.string(),
  })
  .refine((v) => v.newPassword === v.confirmPassword, {
    path: ['confirmPassword'],
    error: 'The passwords do not match.',
  })
  .refine((v) => v.newPassword !== v.currentPassword, {
    path: ['newPassword'],
    error: 'Choose a password different from the current one.',
  })
export type ChangePasswordValues = z.infer<typeof changePasswordSchema>

export const acceptInviteSchema = z
  .object({ password: newPassword, confirmPassword: z.string() })
  .refine((v) => v.password === v.confirmPassword, {
    path: ['confirmPassword'],
    error: 'The passwords do not match.',
  })
export type AcceptInviteValues = z.infer<typeof acceptInviteSchema>
