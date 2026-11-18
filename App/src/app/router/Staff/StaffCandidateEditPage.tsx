import {
  Button,
  Field,
  Input,
  makeStyles,
  MessageBar,
  MessageBarBody,
  tokens,
} from '@fluentui/react-components'
import { ChevronLeftRegular } from '@fluentui/react-icons'
import type { ReactNode } from 'react'
import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import {
  applicationStatusLabels as _applicationStatusLabels,
  useApplication,
  useUpdateApplication,
  type ApplicationDetail,
} from '../../../features/recruitment/applications.ts'
import { ApplicationStatusBadge } from '../../../features/recruitment/StatusBadge.tsx'
import { ApiError } from '../../../shared/api/http.ts'
import { problemFieldErrors, problemMessage } from '../../../shared/api/problem.ts'
import { useCurrentStaff } from '../../../shared/auth/useCurrentStaff.ts'

const emailPattern = /^[^@\s]+@[^@\s]+\.[^@\s]+$/
const phonePattern = /^\+[1-9][0-9]{6,14}$/

const useStyles = makeStyles({
  page: {
    width: '100%',
    boxSizing: 'border-box',
    padding: '28px 28px 48px',
  },
  back: {
    display: 'inline-flex',
    alignItems: 'center',
    gap: '6px',
    padding: '5px 12px',
    color: tokens.colorNeutralForeground1,
    fontSize: '12px',
    fontWeight: 600,
    textDecoration: 'none',
    backgroundColor: tokens.colorNeutralBackground1,
    border: `1px solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusMedium,
    ':hover': {
      backgroundColor: tokens.colorNeutralBackground3,
    },
  },
  heading: {
    margin: '20px 0 8px',
    color: tokens.colorNeutralForeground1,
    fontSize: '26px',
    lineHeight: '34px',
    fontWeight: 700,
  },
  subtitle: {
    margin: 0,
    color: tokens.colorNeutralForeground3,
    fontSize: '13px',
  },
  card: {
    display: 'grid',
    gap: '24px',
    maxWidth: '900px',
    marginTop: '20px',
    padding: '24px',
    backgroundColor: tokens.colorNeutralBackground1,
    border: `1px solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusLarge,
    boxShadow: tokens.shadow2,
  },
  cardHeading: {
    margin: 0,
    color: tokens.colorNeutralForeground1,
    fontSize: '18px',
    fontWeight: 600,
  },
  fields: {
    display: 'grid',
    gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
    gap: '18px 20px',
    '@media (max-width: 700px)': {
      gridTemplateColumns: '1fr',
    },
  },
  input: {
    width: '100%',
  },
  statusRow: {
    display: 'flex',
    flexWrap: 'wrap',
    alignItems: 'center',
    gap: '16px',
  },
  statusLabel: {
    display: 'grid',
    gap: '4px',
  },
  statusLabelText: {
    fontSize: '12px',
    fontWeight: 600,
    color: tokens.colorNeutralForeground2,
  },
  statusButtons: {
    display: 'flex',
    gap: '10px',
    flexWrap: 'wrap',
  },
  actions: {
    display: 'flex',
    gap: '10px',
    marginTop: '8px',
    flexWrap: 'wrap',
  },
})

export function StaffCandidateEditPage() {
  const styles = useStyles()
  const { jobPostId = '', applicationId = '' } = useParams()
  const { data: application, error, isPending } = useApplication(applicationId)

  const back = (
    <Link className={styles.back} to={`/staff/jobs/${jobPostId}`}>
      <ChevronLeftRegular aria-hidden="true" /> Späť na pracovnú pozíciu
    </Link>
  )

  if (isPending) {
    return (
      <div className={styles.page}>
        {back}
        <p className={styles.subtitle} style={{ marginTop: 20 }}>
          Načítava sa…
        </p>
      </div>
    )
  }

  if (error || !application) {
    return (
      <div className={styles.page}>
        {back}
        <h1 className={styles.heading}>Úprava kandidáta</h1>
        <MessageBar intent="error" style={{ marginTop: 16, maxWidth: 900 }}>
          <MessageBarBody>
            {error
              ? 'Kandidáta sa nepodarilo načítať.'
              : 'Kandidát nebol nájdený.'}
          </MessageBarBody>
        </MessageBar>
      </div>
    )
  }

  return (
    <EditCandidateForm
      key={application.id + String(application.version)}
      application={application}
      jobPostId={jobPostId}
      back={back}
    />
  )
}

function EditCandidateForm({
  application,
  jobPostId,
  back,
}: {
  application: ApplicationDetail
  jobPostId: string
  back: ReactNode
}) {
  const styles = useStyles()
  const navigate = useNavigate()
  const { data: me } = useCurrentStaff()
  const updateApplication = useUpdateApplication()

  // Permission check: only Admin or the recruiter assigned to this post's job may edit.
  // The backend enforces it via `JobPostAccess.Recruitable`; here it only shapes the UI.
  const canEdit =
    me?.roles.includes('Admin') ||
    (me?.roles.includes('Recruiter') &&
      // The recruiter_id is not on the application response – the API 404s if they don't have access,
      // so the page only renders when they do. We still guard against HiringManager who can read but not edit.
      !me.roles.every((r) => r === 'HiringManager')) === true

  // Extra guard: HiringManager only reads – deny even if above passes somehow.
  const isHiringManagerOnly =
    me !== undefined &&
    !me.roles.includes('Admin') &&
    !me.roles.includes('Recruiter')

  const readOnly = isHiringManagerOnly || !canEdit

  const isFinal =
    application.status === 'prijatý' || application.status === 'odmietnutý'
  const canAdvance = application.status === 'nová žiadosť' && !isFinal
  const canReject = !isFinal

  const [values, setValues] = useState({
    firstName: application.firstName,
    lastName: application.lastName,
    email: application.email,
    phoneNumber: application.phoneNumber ?? '',
  })
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [saved, setSaved] = useState<string | null>(null)

  function validate() {
    const nextErrors: Record<string, string> = {}
    const firstName = values.firstName.trim()
    const lastName = values.lastName.trim()
    const email = values.email.trim()
    const phone = values.phoneNumber.trim()
    if (!firstName || firstName.length > 100)
      nextErrors.firstName = 'Meno je povinné a musí mať najviac 100 znakov.'
    if (!lastName || lastName.length > 100)
      nextErrors.lastName =
        'Priezvisko je povinné a musí mať najviac 100 znakov.'
    if (!email || email.length > 254 || !emailPattern.test(email))
      nextErrors.email = 'Zadajte platnú e-mailovú adresu.'
    if (phone && !phonePattern.test(phone))
      nextErrors.phoneNumber =
        'Telefón zadajte vo formáte +421905123456 bez medzier.'
    setErrors(nextErrors)
    return Object.keys(nextErrors).length === 0
  }

  async function save() {
    setSaved(null)
    setSubmitError(null)
    if (!validate()) return
    try {
      await updateApplication.mutateAsync({
        id: application.id,
        firstName: values.firstName.trim(),
        lastName: values.lastName.trim(),
        email: values.email.trim(),
        phoneNumber: values.phoneNumber.trim() || null,
        version: application.version,
      })
      setSaved('Údaje kandidáta boli úspešne uložené.')
    } catch (error) {
      if (error instanceof ApiError) {
        const fieldErrors = problemFieldErrors(error)
        if (Object.keys(fieldErrors).length > 0) {
          setErrors(fieldErrors)
          return
        }
      }
      setSubmitError(problemMessage(error as Error))
    }
  }

  const busy = updateApplication.isPending

  return (
    <div className={styles.page}>
      {back}
      <h1 className={styles.heading}>Úprava kandidáta</h1>
      <p className={styles.subtitle}>
        Zmeňte údaje potrebné na úpravu kandidáta.
      </p>

      {readOnly && me && (
        <MessageBar intent="warning" style={{ marginTop: 16, maxWidth: 900 }}>
          <MessageBarBody>
            Kandidáta môže upraviť iba Recruiter priradený k tejto pozícii alebo
            Admin.
          </MessageBarBody>
        </MessageBar>
      )}

      {submitError && (
        <MessageBar intent="error" style={{ marginTop: 16, maxWidth: 900 }}>
          <MessageBarBody>{submitError}</MessageBarBody>
        </MessageBar>
      )}

      {saved && (
        <MessageBar intent="success" style={{ marginTop: 16, maxWidth: 900 }}>
          <MessageBarBody>{saved}</MessageBarBody>
        </MessageBar>
      )}

      {/* Basic info card */}
      <div className={styles.card}>
        <h2 className={styles.cardHeading}>Základné informácie</h2>
        <div className={styles.fields}>
          <Field
            label="Meno"
            required
            validationMessage={errors.firstName}
          >
            <Input
              className={styles.input}
              placeholder="Zadajte meno"
              value={values.firstName}
              disabled={readOnly || busy}
              onChange={(event) =>
                setValues({ ...values, firstName: event.target.value })
              }
            />
          </Field>
          <Field
            label="Priezvisko"
            required
            validationMessage={errors.lastName}
          >
            <Input
              className={styles.input}
              placeholder="Zadajte priezvisko"
              value={values.lastName}
              disabled={readOnly || busy}
              onChange={(event) =>
                setValues({ ...values, lastName: event.target.value })
              }
            />
          </Field>
          <Field label="E-mail" required validationMessage={errors.email}>
            <Input
              className={styles.input}
              type="email"
              placeholder="Zadajte e-mail"
              value={values.email}
              disabled={readOnly || busy}
              onChange={(event) =>
                setValues({ ...values, email: event.target.value })
              }
            />
          </Field>
          <Field
            label="Telefónne číslo"
            validationMessage={errors.phoneNumber}
          >
            <Input
              className={styles.input}
              type="tel"
              placeholder="+421 ..."
              value={values.phoneNumber}
              disabled={readOnly || busy}
              onChange={(event) =>
                setValues({ ...values, phoneNumber: event.target.value })
              }
            />
          </Field>
        </div>
      </div>

      {/* Status card */}
      <div className={styles.card}>
        <h2 className={styles.cardHeading}>Zmena stavu kandidáta</h2>
        <div className={styles.statusRow}>
          <div className={styles.statusLabel}>
            <span className={styles.statusLabelText}>
              Aktuálny stav kandidáta
            </span>
            <ApplicationStatusBadge status={application.status} />
          </div>
          {!readOnly && !isFinal && (
            <div className={styles.statusButtons}>
              {canAdvance && (
                <Button
                  appearance="outline"
                  style={{ borderColor: '#16A34A', color: '#16A34A' }}
                  disabled={busy}
                  onClick={() => {
                    // Status advance is not yet a separate endpoint (roles-permissions.md §7).
                    // The backend's UpdateApplication does not change status, so we navigate back
                    // and show a message until the transition feature is implemented.
                    setSubmitError(
                      'Zmena stavu nie je zatiaľ implementovaná na serveri.',
                    )
                  }}
                >
                  Posunúť ďalej
                </Button>
              )}
              {canReject && (
                <Button
                  appearance="outline"
                  style={{ borderColor: '#DC2626', color: '#DC2626' }}
                  disabled={busy}
                  onClick={() => {
                    setSubmitError(
                      'Zmena stavu nie je zatiaľ implementovaná na serveri.',
                    )
                  }}
                >
                  Odmietnuť
                </Button>
              )}
            </div>
          )}
          {isFinal && (
            <span style={{ fontSize: '13px', color: tokens.colorNeutralForeground3 }}>
              Kandidát je v konečnom stave a jeho stav nie je možné zmeniť.
            </span>
          )}
        </div>
      </div>

      {/* Page actions */}
      <div className={styles.actions}>
        <Button
          type="button"
          disabled={busy}
          onClick={() => void navigate(`/staff/jobs/${jobPostId}`)}
        >
          Zrušiť
        </Button>
        {!readOnly && (
          <Button
            appearance="primary"
            disabled={busy}
            onClick={() => void save()}
          >
            {busy ? 'Ukladá sa…' : 'Upraviť'}
          </Button>
        )}
      </div>
    </div>
  )
}
