import { CheckIcon, CopyIcon } from 'lucide-react'
import { useRef, useState } from 'react'
import type { components } from '@/api/generated/schema'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

type CreatedInvitation = components['schemas']['CreatedInvitation']

/**
 * The link for a new invitation (docs/SPEC.md 7). Verso sends no email, so the admin copies it and sends
 * it themselves. The server shows it only once: it holds the token, and only a hash of that is stored.
 *
 * The clipboard API needs a secure context (HTTPS or localhost). On plain http on a home network it is
 * missing, so the button then selects the link for the user to copy with Ctrl+C or ⌘C.
 */
export function InviteLink({ created }: { created: CreatedInvitation }) {
  const input = useRef<HTMLInputElement>(null)
  const [copied, setCopied] = useState(false)
  const canUseClipboard = window.isSecureContext

  async function copy() {
    input.current?.select()
    if (!canUseClipboard) return
    await navigator.clipboard.writeText(created.link)
    setCopied(true)
  }

  return (
    <Alert>
      <AlertTitle>Invitation for {created.invitation.email} created</AlertTitle>
      <AlertDescription className="flex w-full flex-col gap-2">
        <p>
          Send this link to them. It works once and expires in 7 days. It is not shown again, but you can
          create a new invitation at any time.
        </p>
        <Label htmlFor="invite-link" className="sr-only">
          Invitation link
        </Label>
        <div className="flex w-full gap-2">
          <Input
            id="invite-link"
            ref={input}
            readOnly
            value={created.link}
            onFocus={(event) => event.currentTarget.select()}
            className="font-mono text-xs"
          />
          <Button type="button" variant="outline" onClick={() => void copy()}>
            {copied ? <CheckIcon aria-hidden="true" /> : <CopyIcon aria-hidden="true" />}
            {copied ? 'Copied' : canUseClipboard ? 'Copy link' : 'Select link'}
          </Button>
        </div>
      </AlertDescription>
    </Alert>
  )
}
