import {
  Button,
  Field,
  Input,
  makeStyles,
  Select,
  Text,
} from '@fluentui/react-components'
import {
  AddRegular,
  ArrowLeftRegular,
  DeleteRegular,
} from '@fluentui/react-icons'
import { useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { ApiError, request } from '../../../shared/api/http.ts'
import { useCommand } from '../../../shared/api/useCommand.ts'

const useStyles = makeStyles({
  main: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    width: '100%',
    boxSizing: 'border-box',
    padding: '48px 32px 88px',
    backgroundColor: '#F8FAFC',
    minHeight: '100vh',
  },
  back: {
    width: 'min(100%, 900px)',
    marginBottom: '24px',
    alignSelf: 'center',
  },
  card: {
    width: 'min(100%, 900px)',
    boxSizing: 'border-box',
    padding: '40px',
    border: '1px solid #E2E8F0',
    borderRadius: '16px',
    backgroundColor: '#FFFFFF',
    boxShadow: '0 4px 20px rgba(0, 0, 0, 0.04)',
  },
  heading: {
    margin: '0 0 32px',
    color: '#0F172A',
    fontSize: '32px',
    lineHeight: 1.2,
    fontWeight: 800,
    textAlign: 'center',
  },
  section: {
    display: 'grid',
    gap: '20px',
    marginTop: '24px',
    padding: '24px',
    border: '1px solid #E2E8F0',
    borderRadius: '12px',
    backgroundColor: '#FFFFFF',
  },
  sectionHeading: {
    margin: 0,
    color: '#0F172A',
    fontSize: '18px',
    fontWeight: 700,
  },
  fields: {
    display: 'grid',
    gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
    gap: '20px',
  },
  input: {
    width: '100%',
    boxSizing: 'border-box',
  },
  documentRow: {
    display: 'grid',
    gridTemplateColumns: '260px 1fr auto',
    gap: '16px',
    alignItems: 'end',
    '@media (max-width: 700px)': {
      gridTemplateColumns: '1fr',
      alignItems: 'start',
    },
  },
  selectCol: {
    display: 'flex',
    flexDirection: 'column',
    gap: '6px',
  },
  dropzoneCol: {
    display: 'flex',
    flexDirection: 'column',
    gap: '6px',
  },
  fieldLabelBold: {
    fontSize: '13px',
    fontWeight: 700,
    color: '#0F172A',
  },
  uploadDropzone: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    justifyContent: 'center',
    gap: '6px',
    minHeight: '80px',
    padding: '16px 20px',
    borderTopWidth: '1.5px',
    borderRightWidth: '1.5px',
    borderBottomWidth: '1.5px',
    borderLeftWidth: '1.5px',
    borderTopStyle: 'dashed',
    borderRightStyle: 'dashed',
    borderBottomStyle: 'dashed',
    borderLeftStyle: 'dashed',
    borderTopColor: '#CBD5E1',
    borderRightColor: '#CBD5E1',
    borderBottomColor: '#CBD5E1',
    borderLeftColor: '#CBD5E1',
    borderRadius: '8px',
    backgroundColor: '#F8FAFC',
    cursor: 'pointer',
    textAlign: 'center',
    boxSizing: 'border-box',
    transitionProperty: 'border-color, background-color',
    transitionDuration: '0.15s',
    ':hover': {
      borderTopColor: '#94A3B8',
      borderRightColor: '#94A3B8',
      borderBottomColor: '#94A3B8',
      borderLeftColor: '#94A3B8',
      backgroundColor: '#F1F5F9',
    },
  },
  uploadDropzoneFilled: {
    borderTopStyle: 'solid',
    borderRightStyle: 'solid',
    borderBottomStyle: 'solid',
    borderLeftStyle: 'solid',
    borderTopColor: '#E2E8F0',
    borderRightColor: '#E2E8F0',
    borderBottomColor: '#E2E8F0',
    borderLeftColor: '#E2E8F0',
    backgroundColor: '#FFFFFF',
  },
  dropzoneText: {
    color: '#0F172A',
    fontSize: '13px',
    fontWeight: 600,
  },
  dropzoneSubtext: {
    color: '#64748B',
    fontSize: '11px',
  },
  hiddenFileInput: {
    display: 'none',
  },
  removeRowBtn: {
    color: '#64748B',
    marginBottom: '8px',
    ':hover': {
      color: '#DC2626',
    },
  },
  addDocumentBtn: {
    display: 'inline-flex',
    alignItems: 'center',
    justifyContent: 'center',
    width: '44px',
    height: '44px',
    margin: '12px auto 0',
    borderTopWidth: '1.5px',
    borderRightWidth: '1.5px',
    borderBottomWidth: '1.5px',
    borderLeftWidth: '1.5px',
    borderTopStyle: 'dashed',
    borderRightStyle: 'dashed',
    borderBottomStyle: 'dashed',
    borderLeftStyle: 'dashed',
    borderTopColor: '#CBD5E1',
    borderRightColor: '#CBD5E1',
    borderBottomColor: '#CBD5E1',
    borderLeftColor: '#CBD5E1',
    borderRadius: '10px',
    backgroundColor: '#FFFFFF',
    color: '#64748B',
    cursor: 'pointer',
    transitionProperty: 'all',
    transitionDuration: '0.15s',
    ':hover': {
      borderTopColor: '#EA580C',
      borderRightColor: '#EA580C',
      borderBottomColor: '#EA580C',
      borderLeftColor: '#EA580C',
      color: '#EA580C',
      backgroundColor: '#FFF7ED',
    },
  },
  actions: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    gap: '12px',
    marginTop: '32px',
  },
  submitBtn: {
    backgroundColor: '#EA580C',
    color: '#FFFFFF',
    fontWeight: 700,
    fontSize: '15px',
    padding: '12px 32px',
    borderRadius: '8px',
    border: 'none',
    boxShadow: '0 2px 4px rgba(234, 88, 12, 0.2)',
    ':hover': {
      backgroundColor: '#C2410C',
      color: '#FFFFFF',
    },
    ':active': {
      backgroundColor: '#9A3412',
      color: '#FFFFFF',
    },
  },
  error: {
    color: '#DC2626',
    fontSize: '12px',
  },
  submitError: {
    color: '#DC2626',
    margin: 0,
    textAlign: 'center',
    fontSize: '14px',
  },
  '@media (max-width: 700px)': {
    main: {
      padding: '24px 16px 48px',
    },
    card: {
      padding: '24px 16px',
    },
    fields: {
      gridTemplateColumns: '1fr',
    },
  },
})

interface UploadIntent {
  fileId: string
  uploadUrl: string
  uploadHeaders: Record<string, string>
  expiresAt: string
}

interface AltchaChallenge {
  algorithm: string
  challenge: string
  maxnumber: number
  salt: string
  signature: string
}

interface SubmitApplicationBody {
  firstName: string
  lastName: string
  email: string
  phoneNumber: string | null
  cvFileId: string
  coverLetterFileId: string | null
  otherFileIds: string[]
}

interface SubmitApplicationResponse {
  id: string
  jobPostId: string
  status: string
  createdAt: string
}

type DocumentCategory = 'resume' | 'motivation' | 'other'

interface DocumentEntry {
  id: string
  type: DocumentCategory
  file: File | null
  error?: string
}

const documentTypeOptions: { value: DocumentCategory; label: string }[] = [
  { value: 'resume', label: 'Životopis (CV)' },
  { value: 'motivation', label: 'Motivačný list' },
  { value: 'other', label: 'Ostatné dokumenty' },
]

export function JobApplicationPage() {
  const styles = useStyles()
  const navigate = useNavigate()
  const { offerId = '' } = useParams()

  const [documentEntries, setDocumentEntries] = useState<DocumentEntry[]>([
    { id: crypto.randomUUID(), type: 'resume', file: null },
  ])
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)

  const acceptedFileTypes = '.doc,.docx,.pdf,.jpg,.jpeg,.png'
  const maxDocumentBytes = 10 * 1024 * 1024
  const contentTypes: Record<string, string> = {
    pdf: 'application/pdf',
    doc: 'application/msword',
    docx: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
    jpg: 'image/jpeg',
    jpeg: 'image/jpeg',
    png: 'image/png',
  }

  const submitApplication = useCommand(
    async (
      variables: {
        body: SubmitApplicationBody
        altcha: string
      },
      idempotencyKey,
    ) =>
      request<SubmitApplicationResponse>(
        `/api/v1/recruitment/job-posts/${encodeURIComponent(offerId)}/applications`,
        {
          method: 'POST',
          headers: {
            'Content-Type': 'application/json',
            'X-Altcha': variables.altcha,
          },
          body: JSON.stringify(variables.body),
          idempotencyKey,
        },
      ),
  )

  function documentContentType(file: File) {
    const allowedTypes = new Set(Object.values(contentTypes))
    if (allowedTypes.has(file.type)) return file.type
    const extension = file.name.split('.').pop()?.toLowerCase() ?? ''
    return contentTypes[extension] ?? null
  }

  function handleFileSelect(entryId: string, selectedFile: File | null) {
    if (!selectedFile) return

    let error: string | undefined
    if (selectedFile.size > maxDocumentBytes) {
      error = 'Súbor môže mať najviac 10 MB.'
    } else if (!documentContentType(selectedFile)) {
      error = 'Povolené sú iba súbory DOC, DOCX, PDF, JPG a PNG.'
    } else {
      const isDuplicate = documentEntries.some(
        (entry) =>
          entry.id !== entryId &&
          entry.file &&
          entry.file.name === selectedFile.name &&
          entry.file.size === selectedFile.size &&
          entry.file.lastModified === selectedFile.lastModified,
      )
      if (isDuplicate) {
        error = 'Tento súbor už bol vybraný.'
      }
    }

    setDocumentEntries((prev) =>
      prev.map((entry) =>
        entry.id === entryId
          ? { ...entry, file: error ? null : selectedFile, error }
          : entry,
      ),
    )
  }

  function handleTypeChange(entryId: string, newType: DocumentCategory) {
    setDocumentEntries((prev) =>
      prev.map((entry) =>
        entry.id === entryId ? { ...entry, type: newType, error: undefined } : entry,
      ),
    )
  }

  function addDocumentRow() {
    setSubmitError(null)
    const currentTypes = documentEntries.map((e) => e.type)
    let nextType: DocumentCategory = 'other'
    if (!currentTypes.includes('resume')) {
      nextType = 'resume'
    } else if (!currentTypes.includes('motivation')) {
      nextType = 'motivation'
    }

    setDocumentEntries((prev) => [
      ...prev,
      { id: crypto.randomUUID(), type: nextType, file: null },
    ])
  }

  function removeDocumentRow(entryId: string) {
    setDocumentEntries((prev) => prev.filter((entry) => entry.id !== entryId))
  }

  function validateForm(form: HTMLFormElement) {
    const formData = new FormData(form)
    const nextFieldErrors: Record<string, string> = {}
    const firstName = String(formData.get('firstName') ?? '').trim()
    const lastName = String(formData.get('lastName') ?? '').trim()
    const email = String(formData.get('email') ?? '').trim()
    const phone = String(formData.get('phoneNumber') ?? '').trim()

    if (firstName.length < 1 || firstName.length > 100)
      nextFieldErrors.firstName = 'Meno musí mať 1 až 100 znakov.'
    if (lastName.length < 1 || lastName.length > 100)
      nextFieldErrors.lastName = 'Priezvisko musí mať 1 až 100 znakov.'
    if (email.length > 254 || !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email))
      nextFieldErrors.email = 'Zadajte platnú e-mailovú adresu.'
    if (phone && !/^\+[1-9][0-9]{6,14}$/.test(phone))
      nextFieldErrors.phoneNumber =
        'Telefón zadajte vo formáte +421905123456 bez medzier.'

    setFieldErrors(nextFieldErrors)

    // Validate documents
    let hasDocErrors = false
    const updatedEntries = documentEntries.map((entry) => {
      let rowError: string | undefined = entry.error
      if (!entry.file) {
        rowError = 'Vyberte súbor pre tento dokument.'
        hasDocErrors = true
      }
      return { ...entry, error: rowError }
    })

    // Kontroly limitov dokumentov:
    // 1. Životopis: práve 1 (presne jeden vybraný)
    // 2. Motivačný list: max 1
    // 3. Ostatné dokumenty: max 3
    const resumeEntries = updatedEntries.filter((e) => e.type === 'resume')
    const motivationEntries = updatedEntries.filter((e) => e.type === 'motivation')
    const otherEntries = updatedEntries.filter((e) => e.type === 'other')

    if (resumeEntries.length === 0) {
      setSubmitError('Musíte pridať práve jeden životopis (CV).')
      hasDocErrors = true
    } else if (resumeEntries.length > 1) {
      setSubmitError('Môžete mať vybraný práve jeden životopis (CV).')
      hasDocErrors = true
    } else if (!resumeEntries[0].file) {
      setSubmitError('Nahrajte súbor pre životopis (CV).')
      hasDocErrors = true
    } else if (motivationEntries.length > 1) {
      setSubmitError('Môžete nahrať najviac 1 motivačný list.')
      hasDocErrors = true
    } else if (otherEntries.length > 3) {
      setSubmitError('Môžete nahrať najviac 3 ostatné dokumenty.')
      hasDocErrors = true
    } else {
      setSubmitError(null)
    }

    setDocumentEntries(updatedEntries)

    return Object.keys(nextFieldErrors).length === 0 && !hasDocErrors
  }

  async function solveAltcha() {
    const challenge = await request<AltchaChallenge>('/api/v1/altcha/challenge')
    for (let number = 0; number <= challenge.maxnumber; number += 1) {
      const input = new TextEncoder().encode(`${challenge.salt}${number}`)
      const digest = await crypto.subtle.digest('SHA-256', input)
      const hash = Array.from(new Uint8Array(digest))
        .map((byte) => byte.toString(16).padStart(2, '0'))
        .join('')
      if (hash === challenge.challenge) {
        const payload = {
          algorithm: challenge.algorithm,
          challenge: challenge.challenge,
          number,
          salt: challenge.salt,
          signature: challenge.signature,
        }
        return btoa(JSON.stringify(payload))
      }
    }
    throw new Error('ALTCHA challenge nemá platné riešenie.')
  }

  async function uploadFile(file: File): Promise<string> {
    const contentType = documentContentType(file)
    if (!contentType)
      throw new Error(`Typ súboru ${file.name} nie je povolený.`)
    const intent = await request<UploadIntent>('/api/v1/files/uploads', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        purpose: 'application_document',
        fileName: file.name,
        contentType,
        sizeBytes: file.size,
      }),
      idempotencyKey: crypto.randomUUID(),
    })
    const response = await fetch(intent.uploadUrl, {
      method: 'PUT',
      headers: intent.uploadHeaders,
      body: file,
    })
    if (!response.ok) {
      throw new Error(
        `Nahrávanie súboru ${file.name} zlyhalo (${response.status}).`,
      )
    }
    return intent.fileId
  }

  async function handleSubmit(form: HTMLFormElement) {
    setSubmitError(null)
    if (!validateForm(form)) return
    setIsSubmitting(true)

    try {
      const formData = new FormData(form)

      // Upload files
      const uploadedEntries = await Promise.all(
        documentEntries
          .filter((e): e is DocumentEntry & { file: File } => Boolean(e.file))
          .map(async (entry) => ({
            type: entry.type,
            fileId: await uploadFile(entry.file),
          })),
      )

      const cvEntry = uploadedEntries.find((e) => e.type === 'resume')
      if (!cvEntry) throw new Error('Chýba nahraný životopis.')

      const coverLetterEntry = uploadedEntries.find(
        (e) => e.type === 'motivation',
      )
      const otherFileIds = uploadedEntries
        .filter((e) => e.type === 'other')
        .map((e) => e.fileId)

      const altcha = await solveAltcha()
      await submitApplication.mutateAsync({
        altcha,
        body: {
          firstName: String(formData.get('firstName') ?? '').trim(),
          lastName: String(formData.get('lastName') ?? '').trim(),
          email: String(formData.get('email') ?? '').trim(),
          phoneNumber: String(formData.get('phoneNumber') ?? '').trim() || null,
          cvFileId: cvEntry.fileId,
          coverLetterFileId: coverLetterEntry?.fileId ?? null,
          otherFileIds,
        },
      })
      navigate(`/aktualne-pozicie/${offerId}`)
    } catch (error) {
      const detail =
        error instanceof ApiError &&
        typeof error.problem === 'object' &&
        error.problem !== null &&
        'detail' in error.problem &&
        typeof error.problem.detail === 'string'
          ? error.problem.detail
          : error instanceof Error
            ? error.message
            : 'Žiadosť sa nepodarilo odoslať.'
      setSubmitError(detail)
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <main className={styles.main}>
      <Button
        appearance="subtle"
        className={styles.back}
        icon={<ArrowLeftRegular />}
        onClick={() => void navigate(`/aktualne-pozicie/${offerId}`)}
      >
        Späť na pracovnú pozíciu
      </Button>

      <article className={styles.card}>
        <h1 className={styles.heading}>Podanie žiadosti na pracovnú pozíciu</h1>
        <form
          noValidate
          onSubmit={(event) => {
            event.preventDefault()
            void handleSubmit(event.currentTarget)
          }}
        >
          {/* Základné informácie */}
          <section className={styles.section}>
            <h2 className={styles.sectionHeading}>
              Základné informácie o uchádzačovi
            </h2>
            <div className={styles.fields}>
              <Field label="Meno *" validationMessage={fieldErrors.firstName}>
                <Input
                  className={styles.input}
                  name="firstName"
                  placeholder="Zadajte meno (napr. Martin)"
                  required
                />
              </Field>
              <Field label="Priezvisko *" validationMessage={fieldErrors.lastName}>
                <Input
                  className={styles.input}
                  name="lastName"
                  placeholder="Zadajte priezvisko (napr. Kašuba)"
                  required
                />
              </Field>
              <Field label="E-mail *" validationMessage={fieldErrors.email}>
                <Input
                  className={styles.input}
                  name="email"
                  type="email"
                  placeholder="Zadajte e-mail (napr. kasuba7@stud.uniza.sk)"
                  required
                />
              </Field>
              <Field label="Telefónne číslo *" validationMessage={fieldErrors.phoneNumber}>
                <Input
                  className={styles.input}
                  name="phoneNumber"
                  type="tel"
                  placeholder="+421 ..."
                />
              </Field>
            </div>
          </section>

          {/* Dokumenty */}
          <section className={styles.section}>
            <h2 className={styles.sectionHeading}>Dokumenty</h2>
            <div style={{ display: 'grid', gap: '20px' }}>
              {documentEntries.map((entry) => {
                const inputId = `file-input-${entry.id}`
                return (
                  <div key={entry.id} className={styles.documentRow}>
                    <div className={styles.selectCol}>
                      <span className={styles.fieldLabelBold}>Vyberte typ dokumentu *</span>
                      <Select
                        value={entry.type}
                        onChange={(_, data) =>
                          handleTypeChange(
                            entry.id,
                            data.value as DocumentCategory,
                          )
                        }
                      >
                        {documentTypeOptions.map((opt) => (
                          <option key={opt.value} value={opt.value}>
                            {opt.label}
                          </option>
                        ))}
                      </Select>
                    </div>

                    <div className={styles.dropzoneCol}>
                      <label
                        htmlFor={inputId}
                        className={`${styles.uploadDropzone} ${
                          entry.file ? styles.uploadDropzoneFilled : ''
                        }`}
                      >
                        <input
                          id={inputId}
                          className={styles.hiddenFileInput}
                          type="file"
                          accept={acceptedFileTypes}
                          onChange={(e) => {
                            const file = e.target.files?.[0] ?? null
                            handleFileSelect(entry.id, file)
                            e.currentTarget.value = ''
                          }}
                        />
                        <span className={styles.dropzoneText}>
                          {entry.file
                            ? entry.file.name
                            : 'Kliknite pre výber súboru'}
                        </span>
                        <span className={styles.dropzoneSubtext}>
                          {entry.file
                            ? `${(entry.file.size / (1024 * 1024)).toFixed(2)} MB`
                            : 'PDF, DOCX, PNG, JPG (Max. 10 MB)'}
                        </span>
                      </label>
                      {entry.error && (
                        <span className={styles.error}>{entry.error}</span>
                      )}
                    </div>

                    {documentEntries.length > 1 && (
                      <Button
                        type="button"
                        appearance="subtle"
                        icon={<DeleteRegular />}
                        className={styles.removeRowBtn}
                        onClick={() => removeDocumentRow(entry.id)}
                        aria-label="Odstrániť dokument"
                      />
                    )}
                  </div>
                )
              })}

              <button
                type="button"
                className={styles.addDocumentBtn}
                onClick={addDocumentRow}
                title="Pridať ďalší dokument"
                aria-label="Pridať ďalší dokument"
              >
                <AddRegular fontSize={20} />
              </button>
            </div>
          </section>

          {/* Odoslanie */}
          <div className={styles.actions}>
            {submitError && (
              <Text className={styles.submitError}>{submitError}</Text>
            )}
            <Button
              type="submit"
              className={styles.submitBtn}
              disabled={isSubmitting}
            >
              {isSubmitting ? 'Odosielanie...' : 'Odoslať'}
            </Button>
          </div>
        </form>
      </article>
    </main>
  )
}
