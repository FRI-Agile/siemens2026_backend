import {
  Button,
  Field,
  Input,
  makeStyles,
  MessageBar,
  MessageBarBody,
  tokens,
} from '@fluentui/react-components'
import { useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import {
  useCreateManualApplication,
  type CreateManualApplicationBody,
} from '../../../features/recruitment/applications.ts'
import {
  managedJobPostStatusLabels,
  useManagedJobPost,
} from '../../../features/recruitment/managedJobPosts.ts'
import { ApiError } from '../../../shared/api/http.ts'
import { useCurrentStaff } from '../../../shared/auth/useCurrentStaff.ts'

const useStyles = makeStyles({
  page: {
    width: '100%',
    boxSizing: 'border-box',
    padding: '28px 28px 48px',
  },
  back: {
    color: tokens.colorNeutralForeground2,
    fontSize: '13px',
    textDecoration: 'none',
  },
  heading: {
    margin: '20px 0 8px',
    color: tokens.colorNeutralForeground1,
    fontSize: '26px',
    lineHeight: '34px',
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
  actions: {
    display: 'flex',
    gap: '10px',
    marginTop: '4px',
  },
  error: {
    color: tokens.colorPaletteRedForeground1,
    fontSize: '13px',
  },
})

const emailPattern = /^[^@\s]+@[^@\s]+\.[^@\s]+$/
const phonePattern = /^\+[1-9][0-9]{6,14}$/

export function StaffManualCandidatePage() {
  const styles = useStyles()
  const navigate = useNavigate()
  const { jobPostId = '' } = useParams()
  const initialPost = useManagedJobPost(jobPostId)
  const { data: me } = useCurrentStaff()
  const createApplication = useCreateManualApplication()
  const [values, setValues] = useState({
    firstName: '',
    lastName: '',
    email: '',
    phoneNumber: '',
  })
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [submitError, setSubmitError] = useState<string | null>(null)

  const initialStatus = initialPost.data?.status
  const positionUnavailable =
    Boolean(initialStatus) && initialStatus !== 'published'
  const canCreateApplicant =
    me?.roles.some((role) => ['Recruiter', 'Admin'].includes(role)) ?? false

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
    if (initialPost.data?.status !== 'published')
      nextErrors.position =
        'Kandidáta možno priradiť iba k zverejnenej pracovnej pozícii.'
    setErrors(nextErrors)
    return Object.keys(nextErrors).length === 0
  }

  async function submit() {
    setSubmitError(null)
    if (!validate()) return
    const body: CreateManualApplicationBody = {
      jobPostId,
      firstName: values.firstName.trim(),
      lastName: values.lastName.trim(),
      email: values.email.trim(),
      phoneNumber: values.phoneNumber.trim() || null,
    }
    try {
      await createApplication.mutateAsync(body)
      void navigate(`/staff/jobs/${jobPostId}`)
    } catch (error) {
      const problem = error instanceof ApiError ? error.problem : null
      const detail =
        typeof problem === 'object' &&
        problem !== null &&
        'detail' in problem &&
        typeof problem.detail === 'string'
          ? problem.detail
          : 'Kandidáta sa nepodarilo vytvoriť. Skúste to znova.'
      setSubmitError(detail)
    }
  }

  return (
    <div className={styles.page}>
      <h1 className={styles.heading}>Manuálne vytvorenie kandidáta</h1>
      <p className={styles.subtitle}>
        Vyplňte údaje potrebné na vytvorenie kandidáta.
      </p>
      <form
        noValidate
        className={styles.card}
        onSubmit={(event) => {
          event.preventDefault()
          void submit()
        }}
      >
        <h2 className={styles.cardHeading}>Základné informácie</h2>
        {!canCreateApplicant && me && (
          <MessageBar intent="error">
            <MessageBarBody>
              Kandidáta môže manuálne vytvoriť iba Recruiter alebo Admin.
            </MessageBarBody>
          </MessageBar>
        )}
        {positionUnavailable && (
          <MessageBar intent="warning">
            <MessageBarBody>
              Kandidáta nemožno priradiť k pozícii so stavom{' '}
              {initialStatus
                ? managedJobPostStatusLabels[initialStatus]
                : 'neznámym stavom'}
              .
            </MessageBarBody>
          </MessageBar>
        )}
        {submitError && (
          <MessageBar intent="error">
            <MessageBarBody>{submitError}</MessageBarBody>
          </MessageBar>
        )}
        <div className={styles.fields}>
          <Field label="Meno" required validationMessage={errors.firstName}>
            <Input
              className={styles.input}
              placeholder="Zadajte meno"
              value={values.firstName}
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
              onChange={(event) =>
                setValues({ ...values, email: event.target.value })
              }
            />
          </Field>
          <Field label="Telefónne číslo" validationMessage={errors.phoneNumber}>
            <Input
              className={styles.input}
              type="tel"
              placeholder="+421 ..."
              value={values.phoneNumber}
              onChange={(event) =>
                setValues({ ...values, phoneNumber: event.target.value })
              }
            />
          </Field>
        </div>
        <div className={styles.actions}>
          <Button
            type="button"
            onClick={() => void navigate(`/staff/jobs/${jobPostId}`)}
          >
            Zrušiť
          </Button>
          <Button
            type="submit"
            appearance="primary"
            disabled={
              createApplication.isPending ||
              positionUnavailable ||
              !canCreateApplicant
            }
          >
            {createApplication.isPending ? 'Vytváranie...' : 'Vytvoriť'}
          </Button>
        </div>
      </form>
    </div>
  )
}
