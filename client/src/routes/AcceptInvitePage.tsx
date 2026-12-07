import { Link, useNavigate, useSearchParams } from 'react-router'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { Button } from '@/components/ui/button'
import { ApiError } from '@/api/client'
import { AcceptInviteForm } from '@/features/auth/components/AcceptInviteForm'
import { AuthCard } from '@/features/auth/components/AuthCard'
import { useInvitation } from '@/features/auth/hooks/useInvitation'

/** /accept-invite?token=: check the invitation, then let the invitee choose a password. */
export function AcceptInvitePage() {
  const [searchParams] = useSearchParams()
  const token = searchParams.get('token') ?? ''
  const invitation = useInvitation(token)
  const navigate = useNavigate()

  if (!token || invitation.isError) {
    const detail = invitation.error instanceof ApiError ? invitation.error.problem.detail : null
    return (
      <AuthCard title="Invitation not valid">
        <div className="flex flex-col gap-4">
          <ErrorState
            title="This link can't be used"
            message={`${detail ?? 'The invitation link is incomplete or not valid.'} Ask the person who invited you for a new link.`}
          />
          <Button variant="outline" asChild>
            <Link to="/login">Go to sign in</Link>
          </Button>
        </div>
      </AuthCard>
    )
  }

  if (invitation.isPending) {
    return (
      <AuthCard title="Checking your invitation">
        <LoadingState />
      </AuthCard>
    )
  }

  return (
    <AuthCard
      title="Create your account"
      description={
        <>
          You were invited as <strong className="text-foreground">{invitation.data.email}</strong>. Choose a
          password to finish.
        </>
      }
    >
      <AcceptInviteForm
        token={token}
        email={invitation.data.email}
        onAccepted={() => void navigate('/', { replace: true })}
      />
    </AuthCard>
  )
}
