import {
  Button,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Field,
  Input,
  makeStyles,
  MessageBar,
  MessageBarBody,
  Spinner,
  Tab,
  TabList,
  tokens,
} from '@fluentui/react-components'
import { useQueryClient } from '@tanstack/react-query'
import {
  ArrowDownloadRegular,
  ChevronLeftRegular,
  DeleteRegular,
  EyeRegular,
} from '@fluentui/react-icons'
import { useEffect, useRef, useState } from 'react'
import { Link, useParams } from 'react-router'
import { renderAsync } from 'docx-preview'
import {
  useAddApplicationDocument,
  useApplication,
  useApplicationEvaluations,
  useApplicationStatusHistory,
  useChangeApplicationStatus,
  useCorrectApplicationStatus,
  useDeleteApplicationDocument,
  useDeleteApplicationEvaluation,
  useEvaluateApplication,
  useUpdateApplicationEvaluation,
  useFileDownloadUrl,
  useUpdateApplication,
  applicationStatuses,
  type ApplicationDetail,
  type ApplicationStatus,
  type EvaluationRecommendation,
} from '../../../features/recruitment/applications.ts'
import { useManagedJobPost } from '../../../features/recruitment/managedJobPosts.ts'
import { ApplicationStatusBadge } from '../../../features/recruitment/StatusBadge.tsx'
import {
  employmentTypeLabels,
  formatEuros,
  paymentFrequencyLabels,
} from '../../../features/recruitment/vocabulary.ts'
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
  header: {
    display: 'flex',
    flexWrap: 'wrap',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: '16px',
    marginTop: '20px',
  },
  name: {
    margin: 0,
    color: tokens.colorNeutralForeground1,
    fontSize: '28px',
    lineHeight: '36px',
    fontWeight: 700,
  },
  subtitle: {
    margin: '4px 0 16px',
    color: tokens.colorNeutralForeground3,
    fontSize: '13px',
  },
  tabList: {
    borderBottom: `1px solid ${tokens.colorNeutralStroke2}`,
    marginBottom: '20px',
  },
  card: {
    display: 'grid',
    gap: '24px',
    padding: '28px 32px 36px',
    backgroundColor: tokens.colorNeutralBackground1,
    border: `1px solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusLarge,
    boxShadow: tokens.shadow2,
  },
  cardHeader: {
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: '16px',
  },
  cardHeading: {
    margin: 0,
    color: tokens.colorNeutralForeground1,
    fontSize: '22px',
    fontWeight: 700,
  },
  primaryButton: {
    backgroundColor: '#C2410C',
    color: '#ffffff',
    border: 'none',
    borderRadius: '6px',
    fontWeight: 600,
    ':hover': {
      backgroundColor: '#9A3412',
      color: '#ffffff',
    },
    ':active': {
      backgroundColor: '#7C2D12',
      color: '#ffffff',
    },
  },
  sectionTitle: {
    margin: '12px 0 4px',
    color: tokens.colorNeutralForeground1,
    fontSize: '18px',
    fontWeight: 700,
  },
  factsGrid: {
    display: 'grid',
    gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
    gap: '16px 32px',
    paddingBottom: '20px',
    borderBottom: `1px solid ${tokens.colorNeutralStroke3}`,
    '@media (max-width: 600px)': {
      gridTemplateColumns: '1fr',
    },
  },
  factsGridThree: {
    display: 'grid',
    gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
    gap: '16px 32px',
    '@media (max-width: 600px)': {
      gridTemplateColumns: '1fr',
    },
  },
  factItem: {
    display: 'grid',
    gap: '4px',
  },
  factLabel: {
    color: tokens.colorNeutralForeground3,
    fontSize: '12px',
  },
  factValue: {
    margin: 0,
    color: tokens.colorNeutralForeground1,
    fontSize: '14px',
    fontWeight: 600,
  },
  // Documents table styling
  table: {
    width: '100%',
    borderCollapse: 'separate',
    borderSpacing: '0 8px',
  },
  th: {
    textAlign: 'left',
    padding: '8px 14px',
    color: tokens.colorNeutralForeground3,
    fontSize: '11px',
    fontWeight: 700,
    letterSpacing: '0.05em',
    textTransform: 'uppercase',
  },
  tr: {
    backgroundColor: '#F8FAFC',
  },
  td: {
    padding: '14px',
    fontSize: '13px',
    color: tokens.colorNeutralForeground1,
    verticalAlign: 'middle',
    ':first-child': {
      borderTopLeftRadius: '8px',
      borderBottomLeftRadius: '8px',
    },
    ':last-child': {
      borderTopRightRadius: '8px',
      borderBottomRightRadius: '8px',
    },
  },
  docName: {
    fontWeight: 600,
    color: tokens.colorNeutralForeground1,
  },
  docMeta: {
    fontSize: '11px',
    color: tokens.colorNeutralForeground3,
    marginTop: '2px',
  },
  processingMessage: {
    display: 'inline-block',
    width: '12ch',
    whiteSpace: 'pre',
  },
  docActions: {
    display: 'flex',
    gap: '8px',
    flexWrap: 'wrap',
  },
  actionBtn: {
    width: '36px',
    height: '32px',
    padding: 0,
    fontSize: '16px',
    borderRadius: '6px',
    border: '1px solid #E2E8F0',
    backgroundColor: '#FFFFFF',
    color: '#334155',
    cursor: 'pointer',
    textDecoration: 'none',
    display: 'inline-flex',
    alignItems: 'center',
    justifyContent: 'center',
    ':hover': {
      backgroundColor: '#F1F5F9',
    },
  },
  // Dialog popup styling
  dialogForm: {
    display: 'grid',
    gap: '16px',
    padding: '8px 0',
  },
  emptyState: {
    padding: '32px 0',
    textAlign: 'center',
    color: tokens.colorNeutralForeground3,
    fontSize: '13px',
  },
  docxContainer: {
    width: '100%',
    maxHeight: '75vh',
    overflowY: 'auto',
    backgroundColor: '#F8FAFC',
    padding: '16px',
    borderRadius: '8px',
    boxSizing: 'border-box',
    '& .docx-wrapper': {
      backgroundColor: 'transparent',
      padding: '0',
    },
    '& .docx': {
      boxShadow: '0 2px 8px rgba(0,0,0,0.1)',
      margin: '0 auto 16px',
    },
  },
})

function formatPhone(phone: string | null) {
  if (!phone) return '—'
  const slovak = /^\+421(\d{3})(\d{3})(\d{3})$/.exec(phone)
  return slovak ? `+421 ${slovak[1]} ${slovak[2]} ${slovak[3]}` : phone
}

function formatBytes(bytes: number) {
  if (!bytes || bytes === 0) return '0 B'
  const k = 1024
  const sizes = ['B', 'KB', 'MB', 'GB']
  const i = Math.floor(Math.log(bytes) / Math.log(k))
  return `${parseFloat((bytes / Math.pow(k, i)).toFixed(1))} ${sizes[i]}`
}

function formatDate(iso: string) {
  if (!iso) return '—'
  try {
    const d = new Date(iso)
    return d.toLocaleDateString('sk-SK')
  } catch {
    return iso
  }
}

const docTypeLabels: Record<string, string> = {
  životopis: 'Životopis (CV)',
  cv: 'Životopis (CV)',
  motivačný_list: 'Motivačný list',
  motivacny_list: 'Motivačný list',
  iné: 'Iné',
  ine: 'Iné',
}

const applicationStatusLabels: Record<ApplicationStatus, string> = {
  'nová žiadosť': 'Nová žiadosť',
  predvýber: 'Predvýber',
  pohovor: 'Pohovor',
  ponuka: 'Ponuka',
  prijatý: 'Prijatý',
  odmietnutý: 'Odmietnutý',
}

export function StaffCandidateDetailPage() {
  const styles = useStyles()
  const { jobPostId = '', applicationId = '' } = useParams()
  const { data: application, error, isPending, refetch } = useApplication(applicationId)
  const [isHistoryOpen, setIsHistoryOpen] = useState(false)
  const { data: statusHistory, error: historyError, isPending: historyPending } =
    useApplicationStatusHistory(applicationId, isHistoryOpen)
  const { data: post } = useManagedJobPost(jobPostId)
  const { data: me } = useCurrentStaff()
  const queryClient = useQueryClient()
  const changeApplicationStatus = useChangeApplicationStatus()
  const correctApplicationStatus = useCorrectApplicationStatus()
  const [activeTab, setActiveTab] = useState<'info' | 'documents' | 'evaluations'>('info')
  const [isEditOpen, setIsEditOpen] = useState(false)
  const [isUploadOpen, setIsUploadOpen] = useState(false)
  const [recentUploadNames, setRecentUploadNames] = useState<Record<string, string>>({})
  const [isAdvanceOpen, setIsAdvanceOpen] = useState(false)
  const [isRejectOpen, setIsRejectOpen] = useState(false)
  const [isStatusEditOpen, setIsStatusEditOpen] = useState(false)
  const [statusTarget, setStatusTarget] = useState<ApplicationStatus | null>(null)
  const [statusError, setStatusError] = useState<string | null>(null)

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
        <h1 className={styles.name} style={{ marginTop: 20 }}>Detail kandidáta</h1>
        <MessageBar intent="error" style={{ marginTop: 16, maxWidth: 900 }}>
          <MessageBarBody>
            {error instanceof ApiError && error.status === 404
              ? 'Kandidát nebol nájdený alebo nemáte oprávnenie na zobrazenie jeho detailu.'
              : 'Kandidáta sa nepodarilo načítať.'}
          </MessageBarBody>
        </MessageBar>
      </div>
    )
  }

  // Recruiter assigned to this post or Admin can edit candidate
  const canEdit =
    Boolean(me?.roles.includes('Admin')) ||
    (Boolean(me?.roles.includes('Recruiter')) &&
      Boolean(post?.recruiterId) &&
      post?.recruiterId === me?.id)
  const canCorrectStatus = application.canCorrectStatus
  const allowedStatuses = application.allowedStatuses
  const canChangeStatus = allowedStatuses.length > 0
  const nextStatus = allowedStatuses.find((status) => status !== 'odmietnutý')
  const currentApplicationId = application.id
  const currentApplicationVersion = application.version

  async function saveStatus(status: ApplicationStatus) {
    setStatusError(null)
    try {
      const command = {
        applicationId: currentApplicationId,
        status,
        version: currentApplicationVersion,
      }
      if (canCorrectStatus) await correctApplicationStatus.mutateAsync(command)
      else await changeApplicationStatus.mutateAsync(command)
      setIsAdvanceOpen(false)
      setIsRejectOpen(false)
      setIsStatusEditOpen(false)
      setStatusTarget(null)
      await Promise.all([
        refetch(),
        queryClient.invalidateQueries({
          queryKey: ['recruitment', 'job-posts', jobPostId, 'applications'],
        }),
      ])
    } catch (error) {
      setStatusError(problemMessage(error as Error))
      if (error instanceof ApiError && error.status === 409) void refetch()
    }
  }

  return (
    <div className={styles.page}>
      {back}

      <div className={styles.header}>
        <h1 className={styles.name}>
          {application.firstName} {application.lastName}
        </h1>
        <ApplicationStatusBadge status={application.status} />
      </div>

      <p className={styles.subtitle}>
        Pracovná pozícia: {application.jobPost?.title ?? post?.title ?? '—'}
      </p>

      <TabList
        className={styles.tabList}
        selectedValue={activeTab}
        onTabSelect={(_, data) =>
          setActiveTab(data.value as 'info' | 'documents' | 'evaluations')
        }
      >
        <Tab value="info">Základné informácie</Tab>
        <Tab value="documents">Dokumenty</Tab>
        <Tab value="evaluations">Hodnotenia</Tab>
      </TabList>

      {activeTab === 'info' && (canEdit || canChangeStatus || canCorrectStatus) && (
        <div
          style={{
            display: 'flex',
            flexWrap: 'wrap',
            alignItems: 'center',
            gap: '8px',
            marginBottom: '20px',
          }}
        >
          {(application.canCorrectStatus || me?.roles.includes('HiringManager') || me?.roles.includes('Recruiter')) ? <Button
            appearance="secondary"
            size="small"
            style={{ padding: '5px 12px', borderRadius: '6px' }}
            onClick={() => setIsHistoryOpen(true)}
          >
            História stavu
          </Button> : null}
          {canCorrectStatus && (
            <Button
              appearance="primary"
              size="small"
              style={{
                backgroundColor: '#C2410C',
                color: '#FFFFFF',
                border: 'none',
                fontWeight: 600,
                padding: '5px 12px',
                borderRadius: '6px',
              }}
              onClick={() => {
                setStatusError(null)
                setIsStatusEditOpen(true)
              }}
            >
              Opraviť stav
            </Button>
          )}
          {!canCorrectStatus && canChangeStatus && nextStatus && (
              <Button
                appearance="primary"
                size="small"
                style={{
                  backgroundColor: '#0B9877',
                  color: '#FFFFFF',
                  border: 'none',
                  fontWeight: 600,
                  padding: '5px 12px',
                  borderRadius: '6px',
                }}
                onClick={() => {
                  setStatusError(null)
                  setStatusTarget(nextStatus)
                  setIsAdvanceOpen(true)
                }}
              >
                Posunúť ďalej
              </Button>
          )}
          {!canCorrectStatus && allowedStatuses.includes('odmietnutý') && (
              <Button
                appearance="secondary"
                size="small"
                style={{
                  backgroundColor: '#FEE2E2',
                  color: '#B91C1C',
                  border: 'none',
                  fontWeight: 600,
                  padding: '5px 12px',
                  borderRadius: '6px',
                }}
                onClick={() => {
                  setStatusError(null)
                  setIsRejectOpen(true)
                }}
              >
                Odmietnuť
              </Button>
          )}
          <Button
            appearance="secondary"
            size="small"
            style={{ padding: '5px 12px', borderRadius: '6px' }}
          >
            Pohovory
          </Button>
        </div>
      )}

      {activeTab === 'info' && (
        <div className={styles.card}>
          <div className={styles.cardHeader}>
            <h2 className={styles.cardHeading}>Údaje kandidáta</h2>
            {canEdit && (
              <Button
                className={styles.primaryButton}
                onClick={() => setIsEditOpen(true)}
              >
                Upraviť údaje
              </Button>
            )}
          </div>

          <h3 className={styles.sectionTitle}>Osobné údaje</h3>
          <div className={styles.factsGrid}>
            <div className={styles.factItem}>
              <span className={styles.factLabel}>E-mail</span>
              <span className={styles.factValue}>{application.email}</span>
            </div>
            <div className={styles.factItem}>
              <span className={styles.factLabel}>Telefónne číslo</span>
              <span className={styles.factValue}>
                {formatPhone(application.phoneNumber)}
              </span>
            </div>
          </div>

          <h3 className={styles.sectionTitle}>Údaje k pracovnej pozícii</h3>
          <div className={styles.factsGridThree}>
            <div className={styles.factItem}>
              <span className={styles.factLabel}>Typ úväzku</span>
              <span className={styles.factValue}>
                {post ? employmentTypeLabels[post.employmentType] : '—'}
              </span>
            </div>
            <div className={styles.factItem}>
              <span className={styles.factLabel}>Lokalita</span>
              <span className={styles.factValue}>{post?.location ?? '—'}</span>
            </div>
            <div className={styles.factItem}>
              <span className={styles.factLabel}>Oddelenie</span>
              <span className={styles.factValue}>{post?.department ?? '—'}</span>
            </div>
            <div className={styles.factItem}>
              <span className={styles.factLabel}>Počet otvorených miest</span>
              <span className={styles.factValue}>{post?.openPositions ?? '—'}</span>
            </div>
            <div className={styles.factItem}>
              <span className={styles.factLabel}>Výška mzdy</span>
              <span className={styles.factValue}>
                {post ? `od ${formatEuros(post.salary)}` : '—'}
              </span>
            </div>
            <div className={styles.factItem}>
              <span className={styles.factLabel}>Frekvencia vyplácania</span>
              <span className={styles.factValue}>
                {post ? paymentFrequencyLabels[post.paymentType] : '—'}
              </span>
            </div>
          </div>
        </div>
      )}

      {activeTab === 'documents' && (
        <div className={styles.card}>
          <div className={styles.cardHeader}>
            <h2 className={styles.cardHeading}>Priradené dokumenty</h2>
            {canEdit && (
              <Button
                className={styles.primaryButton}
                onClick={() => setIsUploadOpen(true)}
              >
                Nahrať nový dokument
              </Button>
            )}
          </div>

          {application.documents.length === 0 ? (
            <div className={styles.emptyState}>
              Kandidát nemá priradené žiadne dokumenty.
            </div>
          ) : (
            <table className={styles.table}>
              <thead>
                <tr>
                  <th className={styles.th}>Názov súboru</th>
                  <th className={styles.th}>Typ</th>
                  <th className={styles.th}>Dátum nahratia</th>
                  <th className={styles.th}>Akcie</th>
                </tr>
              </thead>
              <tbody>
                {application.documents.map((doc) => (
                  <DocumentRow
                    key={doc.id}
                    applicationId={application.id}
                    doc={doc}
                    styles={styles}
                    canEdit={canEdit}
                    fallbackFileName={recentUploadNames[doc.fileId]}
                    onDeleted={() => void refetch()}
                  />
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}

      {activeTab === 'evaluations' && (
        <CandidateEvaluationsCard
          applicationId={application.id}
          canEvaluate={
            Boolean(me?.roles.includes('Admin')) ||
            (Boolean(me?.roles.includes('Recruiter')) &&
              Boolean(post?.recruiterId) &&
              post?.recruiterId === me?.id) ||
            (Boolean(me?.roles.includes('HiringManager')) &&
              Boolean(post?.hiringManagerId) &&
              post?.hiringManagerId === me?.id)
          }
          styles={styles}
        />
      )}

      {isEditOpen && (
        <EditCandidateDialog
          application={application}
          open={isEditOpen}
          onClose={() => setIsEditOpen(false)}
          onSuccess={() => {
            setIsEditOpen(false)
            void refetch()
          }}
        />
      )}

      {canEdit && isUploadOpen && (
        <UploadDocumentDialog
          applicationId={application.id}
          documents={application.documents}
          open={isUploadOpen}
          onClose={() => setIsUploadOpen(false)}
          onSuccess={(fileId, fileName) => {
            setRecentUploadNames((current) => ({ ...current, [fileId]: fileName }))
            setIsUploadOpen(false)
            void refetch()
            void queryClient.invalidateQueries({ queryKey: ['files'] })
          }}
          styles={styles}
        />
      )}

      {!canCorrectStatus && canChangeStatus && isAdvanceOpen && statusTarget && (
        <Dialog
          open={isAdvanceOpen}
          onOpenChange={(_, data) => {
            if (!data.open) setIsAdvanceOpen(false)
          }}
        >
          <DialogSurface style={{ maxWidth: '460px', width: '90vw', padding: 0, overflow: 'hidden' }}>
            <DialogBody style={{ gap: 0 }}>
              <DialogTitle
                style={{
                  backgroundColor: '#F8FAFC',
                  borderBottom: '1px solid #E2E8F0',
                  padding: '18px 24px',
                }}
              >
                Posunúť kandidáta
              </DialogTitle>
              <DialogContent style={{ display: 'grid', gap: '12px', padding: '20px 24px' }}>
                {statusError && (
                  <MessageBar intent="error"><MessageBarBody>{statusError}</MessageBarBody></MessageBar>
                )}
                <div style={{ display: 'grid', gap: '4px' }}>
                  <span style={{ fontSize: '12px', fontWeight: 700, color: '#334155' }}>
                    Aktuálny stav
                  </span>
                  <span style={{ fontSize: '14px', color: '#475569' }}>
                    {applicationStatusLabels[application.status]}
                  </span>
                </div>
                <div style={{ display: 'grid', gap: '4px' }}>
                  <span style={{ fontSize: '12px', fontWeight: 700, color: '#334155' }}>
                    Nasledujúci stav
                  </span>
                  <span style={{ fontSize: '15px', fontWeight: 700, color: '#0F172A' }}>
                    {applicationStatusLabels[statusTarget]}
                  </span>
                </div>
              </DialogContent>
              <DialogActions
                style={{
                  backgroundColor: '#F8FAFC',
                  borderTop: '1px solid #E2E8F0',
                  padding: '14px 24px',
                }}
              >
                <Button
                  appearance="secondary"
                  size="small"
                  style={{ minHeight: '28px', padding: '0 10px', lineHeight: '20px' }}
                  onClick={() => {
                    setIsAdvanceOpen(false)
                    setStatusTarget(null)
                  }}
                  disabled={changeApplicationStatus.isPending}
                >
                  Zrušiť
                </Button>
                <Button
                  appearance="primary"
                  size="small"
                  style={{
                    backgroundColor: '#C2410C',
                    color: '#FFFFFF',
                    border: 'none',
                    fontWeight: 600,
                    minHeight: '28px',
                    padding: '0 10px',
                    lineHeight: '20px',
                  }}
                  onClick={() => void saveStatus(statusTarget)}
                  disabled={changeApplicationStatus.isPending}
                >
                  {changeApplicationStatus.isPending ? 'Ukladá sa…' : 'Potvrdiť posun'}
                </Button>
              </DialogActions>
            </DialogBody>
          </DialogSurface>
        </Dialog>
      )}

      {!canCorrectStatus && allowedStatuses.includes('odmietnutý') && isRejectOpen && (
        <Dialog
          open={isRejectOpen}
          onOpenChange={(_, data) => {
            if (!data.open) setIsRejectOpen(false)
          }}
        >
          <DialogSurface style={{ maxWidth: '480px', width: '90vw', padding: 0, overflow: 'hidden' }}>
            <DialogBody style={{ gap: 0 }}>
              <DialogTitle
                style={{
                  backgroundColor: '#F8FAFC',
                  borderBottom: '1px solid #E2E8F0',
                  padding: '18px 24px',
                }}
              >
                Odmietnuť kandidáta?
              </DialogTitle>
              <DialogContent style={{ display: 'grid', gap: '12px', padding: '20px 24px' }}>
                {statusError && (
                  <MessageBar intent="error"><MessageBarBody>{statusError}</MessageBarBody></MessageBar>
                )}
                <p style={{ margin: 0, fontSize: '13px', color: '#64748B', lineHeight: 1.5 }}>
                  Kandidát sa vyradí z aktívneho náboru na túto pozíciu. Jeho profil a
                  história zostanú dostupné v sekcii Uzavretí.
                </p>
                <div style={{ fontSize: '14px', color: '#0F172A' }}>
                  Aktuálny stav: {applicationStatusLabels[application.status]}
                </div>
              </DialogContent>
              <DialogActions
                style={{
                  backgroundColor: '#F8FAFC',
                  borderTop: '1px solid #E2E8F0',
                  padding: '14px 24px',
                }}
              >
                <Button
                  appearance="secondary"
                  size="small"
                  style={{ padding: '2px 12px' }}
                  onClick={() => setIsRejectOpen(false)}
                  disabled={changeApplicationStatus.isPending}
                >
                  Zrušiť
                </Button>
                <Button
                  appearance="secondary"
                  size="small"
                  style={{
                    backgroundColor: '#FEE2E2',
                    color: '#B91C1C',
                    border: 'none',
                    fontWeight: 600,
                    padding: '2px 12px',
                  }}
                  onClick={() => void saveStatus('odmietnutý')}
                  disabled={changeApplicationStatus.isPending}
                >
                  {changeApplicationStatus.isPending ? 'Ukladá sa…' : 'Potvrdiť odmietnutie'}
                </Button>
              </DialogActions>
            </DialogBody>
          </DialogSurface>
        </Dialog>
      )}

      {canCorrectStatus && isStatusEditOpen && (
        <Dialog
          open={isStatusEditOpen}
          onOpenChange={(_, data) => {
            if (!data.open && !correctApplicationStatus.isPending) {
              setIsStatusEditOpen(false)
            }
          }}
        >
          <DialogSurface style={{ maxWidth: '560px', width: '90vw', padding: 0, overflow: 'hidden' }}>
            <DialogBody style={{ gap: 0 }}>
              <DialogTitle
                style={{
                  backgroundColor: '#F8FAFC',
                  borderBottom: '1px solid #E2E8F0',
                  padding: '18px 24px',
                }}
              >
                Opraviť stav kandidáta
              </DialogTitle>
              <DialogContent style={{ display: 'grid', gap: '8px', padding: '20px 24px' }}>
                <p style={{ margin: '0 0 4px', fontSize: '13px', color: '#64748B' }}>
                  Vyberte cieľový stav. Kliknutím uložíte opravu do histórie.
                </p>
                <strong style={{ fontSize: '14px', color: '#0F172A' }}>
                  {applicationStatusLabels[application.status]}
                </strong>
                {statusError && (
                  <MessageBar intent="error">
                    <MessageBarBody>{statusError}</MessageBarBody>
                  </MessageBar>
                )}
                <div style={{ display: 'grid', justifyItems: 'start', gap: '8px' }}>
                  {applicationStatuses
                    .filter((status) => status !== application.status)
                    .map((status) => (
                      <Button
                        key={status}
                        appearance="secondary"
                        onClick={() => void saveStatus(status)}
                        disabled={correctApplicationStatus.isPending}
                      >
                        {applicationStatusLabels[status]}
                      </Button>
                    ))}
                </div>
              </DialogContent>
              <DialogActions
                style={{
                  backgroundColor: '#F8FAFC',
                  borderTop: '1px solid #E2E8F0',
                  padding: '14px 24px',
                }}
              >
                <Button
                  appearance="secondary"
                  onClick={() => setIsStatusEditOpen(false)}
                  disabled={changeApplicationStatus.isPending}
                >
                  Zrušiť
                </Button>
              </DialogActions>
            </DialogBody>
          </DialogSurface>
        </Dialog>
      )}

      <Dialog open={isHistoryOpen} onOpenChange={(_, data) => setIsHistoryOpen(data.open)}>
        <DialogSurface style={{ maxWidth: '600px', width: '90vw', padding: 0 }}>
          <DialogBody style={{ gap: 0 }}>
            <DialogTitle style={{ backgroundColor: '#F8FAFC', borderBottom: '1px solid #E2E8F0', padding: '18px 24px' }}>
              História stavu
            </DialogTitle>
            <DialogContent style={{ display: 'grid', gap: '10px', padding: '20px 24px' }}>
              {historyPending && <Spinner label="Načítava sa história…" />}
              {historyError && <MessageBar intent="error"><MessageBarBody>{problemMessage(historyError as Error)}</MessageBarBody></MessageBar>}
              {!historyPending && !historyError && statusHistory?.items.length === 0 && (
                <p style={{ margin: 0, color: '#64748B' }}>Zatiaľ bez zmien stavu.</p>
              )}
              {statusHistory?.items.map((item) => (
                <div key={item.id} style={{ display: 'grid', gap: '6px', padding: '12px', borderRadius: '8px', backgroundColor: '#F1F5F9' }}>
                  <strong>{applicationStatusLabels[item.fromStatus]} → {applicationStatusLabels[item.toStatus]}</strong>
                  <span style={{ fontSize: '13px', color: '#64748B' }}>
                    {new Date(item.changedAt).toLocaleString('sk-SK')} · {item.changedByName} · {item.changedByRole}{item.isCorrection ? ' · oprava' : ''}
                  </span>
                </div>
              ))}
            </DialogContent>
            <DialogActions style={{ justifyContent: 'flex-end', padding: '14px 24px', backgroundColor: '#F8FAFC' }}>
              <Button appearance="secondary" onClick={() => setIsHistoryOpen(false)}>Zavrieť</Button>
            </DialogActions>
          </DialogBody>
        </DialogSurface>
      </Dialog>
    </div>
  )
}

function DocumentRow({
  applicationId,
  doc,
  styles,
  canEdit,
  fallbackFileName,
  onDeleted,
}: {
  applicationId: string
  doc: { id: string; type: string; fileId: string; createdAt: string }
  styles: ReturnType<typeof useStyles>
  canEdit: boolean
  fallbackFileName?: string
  onDeleted: () => void
}) {
  const { data: fileInfo } = useFileDownloadUrl(doc.fileId)
  const deleteDocument = useDeleteApplicationDocument()
  const [viewing, setViewing] = useState(false)
  const [docxBlob, setDocxBlob] = useState<Blob | null>(null)
  const [isDocxOpen, setIsDocxOpen] = useState(false)
  const [isDeleteOpen, setIsDeleteOpen] = useState(false)
  const [deleteError, setDeleteError] = useState<string | null>(null)
  const [processingDots, setProcessingDots] = useState(0)

  useEffect(() => {
    if (fileInfo) return
    const timer = window.setInterval(() => {
      setProcessingDots((dots) => (dots + 1) % 4)
    }, 500)
    return () => window.clearInterval(timer)
  }, [fileInfo])

  const isDocx =
    fileInfo?.fileName?.toLowerCase().endsWith('.docx') ||
    fileInfo?.contentType?.includes('wordprocessingml')

  async function handleView() {
    if (!fileInfo?.url) return
    setViewing(true)
    try {
      const response = await fetch(fileInfo.url)
      const blob = await response.blob()

      if (isDocx) {
        setDocxBlob(blob)
        setIsDocxOpen(true)
        return
      }

      const effectiveType = fileInfo.contentType || blob.type || 'application/pdf'
      const viewBlob = new Blob([blob], { type: effectiveType })
      const objectUrl = URL.createObjectURL(viewBlob)
      window.open(objectUrl, '_blank')
    } catch {
      window.open(fileInfo.url, '_blank')
    } finally {
      setViewing(false)
    }
  }

  async function handleConfirmDelete() {
    setDeleteError(null)
    try {
      await deleteDocument.mutateAsync({
        applicationId,
        documentId: doc.id,
      })
      setIsDeleteOpen(false)
      onDeleted()
    } catch (error) {
      setDeleteError(problemMessage(error as Error))
    }
  }

  const displayFileName = fileInfo?.fileName ?? fallbackFileName ?? `${doc.type}.pdf`

  return (
    <>
      <tr className={styles.tr}>
        <td className={styles.td}>
          <div className={styles.docName}>{displayFileName}</div>
          {fileInfo?.sizeBytes && (
            <div className={styles.docMeta}>{formatBytes(fileInfo.sizeBytes)}</div>
          )}
        </td>
        <td className={styles.td}>{docTypeLabels[doc.type] ?? doc.type}</td>
        <td className={styles.td}>{formatDate(doc.createdAt)}</td>
        <td className={styles.td}>
          <div className={styles.docActions}>
            {fileInfo?.url && (
              <>
                <button
                  type="button"
                  className={styles.actionBtn}
                  onClick={() => void handleView()}
                  disabled={viewing}
                  aria-label="Zobraziť dokument"
                  title="Zobraziť"
                >
                  {viewing ? <Spinner size="extra-tiny" /> : <EyeRegular />}
                </button>
                <a
                  className={styles.actionBtn}
                  href={fileInfo.url}
                  download={fileInfo.fileName}
                  aria-label="Stiahnuť dokument"
                  title="Stiahnuť"
                >
                  <ArrowDownloadRegular />
                </a>
                {canEdit && (
                  <button
                    type="button"
                    className={styles.actionBtn}
                    onClick={() => {
                      setDeleteError(null)
                      setIsDeleteOpen(true)
                    }}
                    aria-label="Odstrániť dokument"
                    title="Odstrániť"
                  >
                    <DeleteRegular />
                  </button>
                )}
              </>
            )}
            {!fileInfo?.url && (
              <>
                <span className={styles.processingMessage} style={{ fontSize: '12px', color: tokens.colorNeutralForeground3 }}>
                  {'Spracováva sa'}{'.'.repeat(processingDots)}
                </span>
                {canEdit && (
                  <button
                    type="button"
                    className={styles.actionBtn}
                    onClick={() => {
                      setDeleteError(null)
                      setIsDeleteOpen(true)
                    }}
                    aria-label="Odstrániť dokument"
                    title="Odstrániť"
                  >
                    <DeleteRegular />
                  </button>
                )}
              </>
            )}
          </div>
        </td>
      </tr>

      {isDocxOpen && docxBlob && (
        <DocxPreviewDialog
          fileName={fileInfo?.fileName ?? 'dokument.docx'}
          blob={docxBlob}
          open={isDocxOpen}
          onClose={() => setIsDocxOpen(false)}
          downloadUrl={fileInfo?.url}
          styles={styles}
        />
      )}

      {canEdit && isDeleteOpen && (
        <Dialog
          open={isDeleteOpen}
          onOpenChange={(_, data) => {
            if (!data.open && !deleteDocument.isPending) {
              setIsDeleteOpen(false)
            }
          }}
        >
          <DialogSurface
            backdrop={{
              style: {
                top: 'var(--app-header-height, 72px)',
                height: 'calc(100% - var(--app-header-height, 72px))',
              },
            }}
          >
            <DialogBody>
              <DialogTitle>Odstrániť dokument</DialogTitle>
              <DialogContent>
                {deleteError && (
                  <MessageBar intent="error" style={{ marginBottom: 12 }}>
                    <MessageBarBody>{deleteError}</MessageBarBody>
                  </MessageBar>
                )}
                <p style={{ margin: '4px 0 0' }}>
                  Naozaj chcete odstrániť dokument <strong>{displayFileName}</strong>?
                  Táto akcia je nevratná.
                </p>
              </DialogContent>
              <DialogActions>
                <Button
                  appearance="secondary"
                  onClick={() => setIsDeleteOpen(false)}
                  disabled={deleteDocument.isPending}
                >
                  Zrušiť
                </Button>
                <Button
                  appearance="primary"
                  style={{
                    backgroundColor: '#DC2626',
                    color: '#FFFFFF',
                    border: 'none',
                  }}
                  onClick={() => void handleConfirmDelete()}
                  disabled={deleteDocument.isPending}
                >
                  {deleteDocument.isPending ? 'Odstraňuje sa…' : 'Odstrániť'}
                </Button>
              </DialogActions>
            </DialogBody>
          </DialogSurface>
        </Dialog>
      )}
    </>
  )
}

function DocxPreviewDialog({
  fileName,
  blob,
  open,
  onClose,
  downloadUrl,
  styles,
}: {
  fileName: string
  blob: Blob
  open: boolean
  onClose: () => void
  downloadUrl?: string
  styles: ReturnType<typeof useStyles>
}) {
  const containerRef = useRef<HTMLDivElement>(null)
  const [loading, setLoading] = useState(true)
  const [renderError, setRenderError] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    async function renderDocx() {
      if (!containerRef.current) return
      setLoading(true)
      setRenderError(null)
      try {
        containerRef.current.innerHTML = ''
        await renderAsync(blob, containerRef.current, undefined, {
          inWrapper: true,
          ignoreWidth: false,
          ignoreHeight: false,
        })
      } catch (err) {
        if (active) {
          setRenderError(
            err instanceof Error ? err.message : 'Náhľad dokumentu sa nepodarilo vykresliť.',
          )
        }
      } finally {
        if (active) {
          setLoading(false)
        }
      }
    }
    void renderDocx()
    return () => {
      active = false
    }
  }, [blob])

  return (
    <Dialog open={open} onOpenChange={(_, data) => !data.open && onClose()}>
      <DialogSurface style={{ maxWidth: '900px', width: '90vw' }}>
        <DialogBody>
          <DialogTitle
            action={
              <Button
                appearance="subtle"
                aria-label="Zavrieť"
                onClick={onClose}
              >
                ✕
              </Button>
            }
          >
            Náhľad: {fileName}
          </DialogTitle>
          <DialogContent style={{ padding: '12px 0' }}>
            {loading && (
              <div style={{ display: 'flex', justifyContent: 'center', padding: '40px' }}>
                <Spinner label="Načítava sa náhľad dokumentu…" />
              </div>
            )}
            {renderError && (
              <MessageBar intent="warning" style={{ marginBottom: 16 }}>
                <MessageBarBody>
                  {renderError}. Môžete si súbor stiahnuť a otvoriť v programe Microsoft Word.
                </MessageBarBody>
              </MessageBar>
            )}
            <div
              ref={containerRef}
              className={styles.docxContainer}
              style={{ display: loading ? 'none' : 'block' }}
            />
          </DialogContent>
          <DialogActions>
            {downloadUrl && (
              <Button as="a" href={downloadUrl} download={fileName} appearance="secondary">
                Stiahnuť
              </Button>
            )}
            <Button appearance="primary" onClick={onClose}>
              Zavrieť
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  )
}

function EditCandidateDialog({
  application,
  open,
  onClose,
  onSuccess,
}: {
  application: ApplicationDetail
  open: boolean
  onClose: () => void
  onSuccess: () => void
}) {
  const styles = useStyles()
  const updateApplication = useUpdateApplication()
  const [values, setValues] = useState({
    firstName: application.firstName,
    lastName: application.lastName,
    email: application.email,
    phoneNumber: application.phoneNumber ?? '',
  })
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [submitError, setSubmitError] = useState<string | null>(null)

  function validate() {
    const nextErrors: Record<string, string> = {}
    const firstName = values.firstName.trim()
    const lastName = values.lastName.trim()
    const email = values.email.trim()
    const phone = values.phoneNumber.trim()

    if (!firstName || firstName.length > 100)
      nextErrors.firstName = 'Meno je povinné a musí mať najviac 100 znakov.'
    if (!lastName || lastName.length > 100)
      nextErrors.lastName = 'Priezvisko je povinné a musí mať najviac 100 znakov.'
    if (!email || email.length > 254 || !emailPattern.test(email))
      nextErrors.email = 'Zadajte platnú e-mailovú adresu.'
    if (phone && !phonePattern.test(phone))
      nextErrors.phoneNumber = 'Telefón zadajte vo formáte +421905123456 bez medzier.'

    setErrors(nextErrors)
    return Object.keys(nextErrors).length === 0
  }

  async function handleSave() {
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
      onSuccess()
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

  return (
    <Dialog open={open} onOpenChange={(_, data) => !data.open && onClose()}>
      <DialogSurface>
        <DialogBody>
          <DialogTitle>Upraviť údaje kandidáta</DialogTitle>
          <DialogContent>
            {submitError && (
              <MessageBar intent="error" style={{ marginBottom: 12 }}>
                <MessageBarBody>{submitError}</MessageBarBody>
              </MessageBar>
            )}
            <div className={styles.dialogForm}>
              <Field label="Meno *" validationMessage={errors.firstName}>
                <Input
                  value={values.firstName}
                  onChange={(_, data) =>
                    setValues((v) => ({ ...v, firstName: data.value }))
                  }
                />
              </Field>
              <Field label="Priezvisko *" validationMessage={errors.lastName}>
                <Input
                  value={values.lastName}
                  onChange={(_, data) =>
                    setValues((v) => ({ ...v, lastName: data.value }))
                  }
                />
              </Field>
              <Field label="E-mail *" validationMessage={errors.email}>
                <Input
                  type="email"
                  value={values.email}
                  onChange={(_, data) =>
                    setValues((v) => ({ ...v, email: data.value }))
                  }
                />
              </Field>
              <Field label="Telefón" validationMessage={errors.phoneNumber}>
                <Input
                  type="tel"
                  placeholder="+421 ..."
                  value={values.phoneNumber}
                  onChange={(_, data) =>
                    setValues((v) => ({ ...v, phoneNumber: data.value }))
                  }
                />
              </Field>
            </div>
          </DialogContent>
          <DialogActions>
            <Button
              appearance="secondary"
              onClick={onClose}
              disabled={updateApplication.isPending}
            >
              Zrušiť
            </Button>
            <Button
              className={styles.primaryButton}
              onClick={() => void handleSave()}
              disabled={updateApplication.isPending}
            >
              {updateApplication.isPending ? 'Ukladá sa…' : 'Uložiť zmeny'}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  )
}

const ALLOWED_DOCUMENT_EXTENSIONS = ['.pdf', '.doc', '.docx', '.jpg', '.jpeg', '.png']
const MAX_DOCUMENT_SIZE_BYTES = 10 * 1024 * 1024

function UploadDocumentDialog({
  applicationId,
  documents,
  open,
  onClose,
  onSuccess,
  styles,
}: {
  applicationId: string
  documents: ApplicationDetail['documents']
  open: boolean
  onClose: () => void
  onSuccess: (fileId: string, fileName: string) => void
  styles: ReturnType<typeof useStyles>
}) {
  const addDocument = useAddApplicationDocument()
  const fileInputRef = useRef<HTMLInputElement>(null)
  const [docType, setDocType] = useState('')
  const [selectedFile, setSelectedFile] = useState<File | null>(null)
  const [validationError, setValidationError] = useState<string | null>(null)
  const documentCounts = {
    cv: documents.filter((document) => ['životopis', 'cv'].includes(document.type)).length,
    coverLetter: documents.filter((document) =>
      ['motivačný list', 'motivačný_list', 'motivacny_list'].includes(document.type),
    ).length,
    other: documents.filter((document) =>
      ['iné', 'ine', 'portfólio', 'portfolio'].includes(document.type),
    ).length,
  }

  function validateDocumentType(type: string): string | null {
    if (type === 'životopis' && documentCounts.cv >= 1) {
      return 'Kandidát už má priradený životopis. Najskôr odstráňte existujúci dokument.'
    }
    if (type === 'motivačný list' && documentCounts.coverLetter >= 1) {
      return 'Kandidát už má priradený motivačný list. Najskôr odstráňte existujúci dokument.'
    }
    if (type === 'iné' && documentCounts.other >= 3) {
      return 'Kandidát už má priradené 3 iné dokumenty. Najskôr niektorý odstráňte.'
    }
    return null
  }

  function validateFile(file: File): string | null {
    const lowerName = file.name.toLowerCase()
    const hasAllowedExt = ALLOWED_DOCUMENT_EXTENSIONS.some((ext) =>
      lowerName.endsWith(ext),
    )
    if (!hasAllowedExt) {
      return 'Nepodporovaný formát súboru. Povolené formáty sú: PDF, DOC, DOCX, JPG, PNG.'
    }
    if (file.size > MAX_DOCUMENT_SIZE_BYTES) {
      return 'Súbor je príliš veľký. Maximálna povolená veľkosť je 10 MB.'
    }
    return null
  }

  function handleFileChange(event: React.ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0] ?? null
    event.target.value = ''
    if (!file) return

    const err = validateFile(file)
    if (err) {
      setSelectedFile(null)
      setValidationError(err)
      return
    }

    setValidationError(null)
    setSelectedFile(file)
  }

  async function handleSave() {
    setValidationError(null)
    if (!docType) {
      setValidationError('Vyberte typ dokumentu.')
      return
    }
    const typeError = validateDocumentType(docType)
    if (typeError) {
      setValidationError(typeError)
      return
    }
    if (!selectedFile) {
      setValidationError('Vyberte súbor na nahratie.')
      return
    }

    const fileErr = validateFile(selectedFile)
    if (fileErr) {
      setValidationError(fileErr)
      return
    }

    try {
      const { fileId } = await addDocument.mutateAsync({
        applicationId,
        type: docType,
        file: selectedFile,
      })
      onSuccess(fileId, selectedFile.name)
    } catch (error) {
      setValidationError(problemMessage(error as Error))
    }
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(_, data) => {
        if (!data.open && !addDocument.isPending) onClose()
      }}
    >
      <DialogSurface style={{ maxWidth: '480px', width: '90vw' }}>
        <DialogBody>
          <DialogTitle>Nahrať nový dokument</DialogTitle>
          <DialogContent style={{ display: 'grid', gap: '16px', paddingTop: '12px' }}>
            {validationError && (
              <MessageBar intent="error">
                <MessageBarBody>{validationError}</MessageBarBody>
              </MessageBar>
            )}

            <div style={{ display: 'grid', gap: '6px' }}>
              <label
                htmlFor="upload-doc-type"
                style={{
                  fontSize: '11px',
                  fontWeight: 700,
                  color: '#64748B',
                  letterSpacing: '0.04em',
                }}
              >
                TYP DOKUMENTU *
              </label>
              <select
                id="upload-doc-type"
                value={docType}
                onChange={(e) => setDocType(e.target.value)}
                disabled={addDocument.isPending}
                style={{
                  padding: '8px 12px',
                  borderRadius: '6px',
                  backgroundColor: '#F1F5F9',
                  border: '1px solid #E2E8F0',
                  fontSize: '14px',
                  color: docType ? '#0F172A' : '#334155',
                  width: '100%',
                  boxSizing: 'border-box',
                }}
              >
                <option value="">Vyberte typ dokumentu</option>
                <option value="životopis" disabled={documentCounts.cv >= 1}>
                  Životopis (CV){documentCounts.cv >= 1 ? ' · limit dosiahnutý' : ''}
                </option>
                <option value="motivačný list" disabled={documentCounts.coverLetter >= 1}>
                  Motivačný list{documentCounts.coverLetter >= 1 ? ' · limit dosiahnutý' : ''}
                </option>
                <option value="iné" disabled={documentCounts.other >= 3}>
                  Iný dokument (napr. portfólio) · {documentCounts.other}/3
                </option>
              </select>
            </div>

            <div style={{ display: 'grid', gap: '6px' }}>
              <span
                style={{
                  fontSize: '11px',
                  fontWeight: 700,
                  color: '#64748B',
                  letterSpacing: '0.04em',
                }}
              >
                SÚBOR *
              </span>
              <input
                ref={fileInputRef}
                type="file"
                accept=".pdf,.doc,.docx,.jpg,.jpeg,.png"
                onChange={handleFileChange}
                style={{ display: 'none' }}
              />
              <button
                type="button"
                onClick={() => fileInputRef.current?.click()}
                disabled={addDocument.isPending}
                style={{
                  border: '1px dashed #CBD5E1',
                  borderRadius: '8px',
                  backgroundColor: '#F8FAFC',
                  padding: '24px 16px',
                  textAlign: 'center',
                  display: 'grid',
                  gap: '4px',
                  cursor: 'pointer',
                  width: '100%',
                }}
              >
                <span style={{ fontSize: '13px', fontWeight: 700, color: '#0F172A' }}>
                  {selectedFile ? selectedFile.name : 'Kliknite pre výber súboru'}
                </span>
                <span style={{ fontSize: '12px', color: '#64748B' }}>
                  {selectedFile
                    ? formatBytes(selectedFile.size)
                    : 'PDF, DOC, DOCX, JPG, PNG · max. 10 MB'}
                </span>
              </button>
            </div>
          </DialogContent>
          <DialogActions>
            <Button
              appearance="secondary"
              size="small"
              style={{ padding: '4px 11px' }}
              onClick={onClose}
              disabled={addDocument.isPending}
            >
              Zrušiť
            </Button>
            <Button
              className={styles.primaryButton}
              size="small"
              style={{ padding: '4px 11px' }}
              onClick={() => void handleSave()}
              disabled={addDocument.isPending}
            >
              {addDocument.isPending ? 'Nahráva sa…' : 'Uložiť dokument'}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  )
}

function CandidateEvaluationsCard({
  applicationId,
  canEvaluate,
  styles,
}: {
  applicationId: string
  canEvaluate: boolean
  styles: ReturnType<typeof useStyles>
}) {
  const { data, isPending, error, refetch } = useApplicationEvaluations(applicationId)
  const evaluate = useEvaluateApplication()
  const updateEvaluation = useUpdateApplicationEvaluation()
  const deleteEvaluation = useDeleteApplicationEvaluation()

  const [isFormOpen, setIsFormOpen] = useState(false)
  const [isDeleteOpen, setIsDeleteOpen] = useState(false)

  const [score, setScore] = useState<1 | 2 | 3 | 4 | 5 | null>(null)
  const [recommendation, setRecommendation] = useState<EvaluationRecommendation | ''>('')
  const [comment, setComment] = useState('')
  const [formError, setFormError] = useState<string | null>(null)
  const [deleteError, setDeleteError] = useState<string | null>(null)

  const evaluations = data?.items ?? []
  const myEvaluation = evaluations.find((e) => e.isMine)
  const averageScore =
    data?.averageRating != null ? data.averageRating.toFixed(1).replace('.', ',') : null
  const busy = evaluate.isPending || updateEvaluation.isPending

  function openCreateForm() {
    setScore(null)
    setRecommendation('')
    setComment('')
    setFormError(null)
    setIsFormOpen(true)
  }

  function openEditForm() {
    if (!myEvaluation) return
    setScore(myEvaluation.rating as 1 | 2 | 3 | 4 | 5)
    setRecommendation(myEvaluation.recommendation)
    setComment(myEvaluation.comment)
    setFormError(null)
    setIsFormOpen(true)
  }

  async function handleSaveEvaluation() {
    setFormError(null)
    if (!score) {
      setFormError('Vyberte číselné hodnotenie od 1 do 5.')
      return
    }
    if (!recommendation) {
      setFormError('Vyberte odporúčanie do ďalšieho kola.')
      return
    }
    if (!comment.trim()) {
      setFormError('Vyplňte slovné hodnotenie kandidáta.')
      return
    }

    try {
      if (myEvaluation) {
        await updateEvaluation.mutateAsync({
          applicationId,
          evaluationId: myEvaluation.id,
          rating: score,
          recommendation,
          comment: comment.trim(),
          version: myEvaluation.version,
        })
      } else {
        await evaluate.mutateAsync({
          applicationId,
          rating: score,
          recommendation,
          comment: comment.trim(),
        })
      }
      setIsFormOpen(false)
      void refetch()
    } catch (err) {
      setFormError(problemMessage(err as Error))
    }
  }

  async function handleDeleteEvaluation() {
    if (!myEvaluation) return
    setDeleteError(null)
    try {
      await deleteEvaluation.mutateAsync({
        applicationId,
        evaluationId: myEvaluation.id,
      })
      setIsDeleteOpen(false)
      void refetch()
    } catch (err) {
      setDeleteError(problemMessage(err as Error))
    }
  }

  return (
    <div className={styles.card}>
      <h2 className={styles.cardHeading}>Hodnotenia kandidáta</h2>

      {isPending ? (
        <div className={styles.emptyState}>Načítava sa…</div>
      ) : error ? (
        <MessageBar intent="error">
          <MessageBarBody>Hodnotenia sa nepodarilo načítať.</MessageBarBody>
        </MessageBar>
      ) : evaluations.length === 0 ? (
        <div className={styles.emptyState}>
          Kandidát zatiaľ nebol hodnotený.
        </div>
      ) : (
        <>
          <div style={{ display: 'flex', alignItems: 'baseline', gap: '12px' }}>
            <span style={{ fontSize: '26px', fontWeight: 700, color: '#C2410C' }}>
              {averageScore} / 5
            </span>
            <span style={{ fontSize: '13px', color: '#64748B' }}>
              Priemer hodnotení Recruiterov a HireManagerov
            </span>
          </div>

          <div style={{ display: 'grid', gap: '12px', minWidth: 0 }}>
            {evaluations.map((ev) => (
              <div
                key={ev.id}
                style={{
                  backgroundColor: '#F8FAFC',
                  borderRadius: '8px',
                  padding: '16px 20px',
                  display: 'grid',
                  gap: '8px',
                  minWidth: 0,
                  maxWidth: '100%',
                  boxSizing: 'border-box',
                }}
              >
                <div
                  style={{
                    display: 'flex',
                    justifyContent: 'space-between',
                    alignItems: 'center',
                    gap: '12px',
                    minWidth: 0,
                  }}
                >
                  <span style={{ fontWeight: 700, fontSize: '14px', color: '#0F172A' }}>
                    {ev.createdByName} {ev.isMine ? '(vy)' : ''}
                  </span>
                  <div style={{ display: 'flex', alignItems: 'center', gap: '16px', flexShrink: 0 }}>
                    <span style={{ fontSize: '12px', color: '#64748B' }}>
                      {ev.createdByRole === 'HiringManager' ? 'HireManager' : ev.createdByRole}
                    </span>
                    <span style={{ fontWeight: 700, fontSize: '14px', color: '#C2410C' }}>
                      {ev.rating} / 5
                    </span>
                  </div>
                </div>
                <p
                  style={{
                    margin: 0,
                    fontSize: '13px',
                    color: '#475569',
                    lineHeight: 1.5,
                    overflowWrap: 'anywhere',
                    wordBreak: 'break-word',
                  }}
                >
                  {ev.comment}
                </p>
              </div>
            ))}
          </div>
        </>
      )}

      {canEvaluate && !isPending && !error && (
        <div style={{ display: 'flex', gap: '10px', flexWrap: 'wrap' }}>
          {!myEvaluation ? (
            <Button
              className={styles.primaryButton}
              size="small"
              style={{ padding: '5px 14px' }}
              onClick={openCreateForm}
            >
              Pridať hodnotenie
            </Button>
          ) : (
            <>
              <Button
                appearance="secondary"
                size="small"
                style={{ padding: '5px 14px', borderRadius: '6px' }}
                onClick={openEditForm}
              >
                Upraviť moje hodnotenie
              </Button>
              <Button
                appearance="secondary"
                size="small"
                style={{
                  backgroundColor: '#FEE2E2',
                  color: '#B91C1C',
                  border: 'none',
                  fontWeight: 600,
                  padding: '5px 14px',
                  borderRadius: '6px',
                }}
                onClick={() => {
                  setDeleteError(null)
                  setIsDeleteOpen(true)
                }}
              >
                Odstrániť moje hodnotenie
              </Button>
            </>
          )}
        </div>
      )}

      {isFormOpen && (
        <Dialog
          open={isFormOpen}
          onOpenChange={(_, data) => {
            if (!data.open && !busy) setIsFormOpen(false)
          }}
        >
          <DialogSurface style={{ maxWidth: '500px', width: '92vw', padding: 0, overflow: 'hidden' }}>
            <DialogBody style={{ gap: 0 }}>
              <DialogTitle
                style={{
                  backgroundColor: '#F8FAFC',
                  borderBottom: '1px solid #E2E8F0',
                  padding: '18px 24px',
                }}
              >
                {myEvaluation ? 'Upraviť hodnotenie' : 'Pridať hodnotenie'}
              </DialogTitle>
              <DialogContent style={{ display: 'grid', gap: '16px', padding: '20px 24px' }}>
                {formError && (
                  <MessageBar intent="error">
                    <MessageBarBody>{formError}</MessageBarBody>
                  </MessageBar>
                )}

                <div style={{ display: 'grid', gap: '8px' }}>
                  <span
                    style={{
                      fontSize: '11px',
                      fontWeight: 700,
                      color: '#64748B',
                      letterSpacing: '0.04em',
                    }}
                  >
                    HODNOTENIE OD 1 DO 5 *
                  </span>
                  <div style={{ display: 'flex', gap: '8px' }}>
                    {([1, 2, 3, 4, 5] as const).map((num) => {
                      const active = score === num
                      return (
                        <button
                          key={num}
                          type="button"
                          disabled={busy}
                          onClick={() => setScore(num)}
                          style={{
                            width: '38px',
                            height: '38px',
                            borderRadius: '6px',
                            border: active ? '1px solid #C2410C' : '1px solid #E2E8F0',
                            backgroundColor: active ? '#FFF7ED' : '#FFFFFF',
                            color: active ? '#C2410C' : '#0F172A',
                            fontWeight: 700,
                            fontSize: '14px',
                            cursor: 'pointer',
                          }}
                        >
                          {num}
                        </button>
                      )
                    })}
                  </div>
                  <span style={{ fontSize: '12px', color: '#64748B' }}>
                    Vyberte známku od 1 (najmenej) do 5 (najviac).
                  </span>
                </div>

                <div style={{ display: 'grid', gap: '6px' }}>
                  <label
                    htmlFor="eval-recommendation"
                    style={{
                      fontSize: '11px',
                      fontWeight: 700,
                      color: '#64748B',
                      letterSpacing: '0.04em',
                    }}
                  >
                    ODPORÚČANIE DO ĎALŠIEHO KOLA *
                  </label>
                  <select
                    id="eval-recommendation"
                    value={recommendation}
                    disabled={busy}
                    onChange={(e) =>
                      setRecommendation(e.target.value as EvaluationRecommendation | '')
                    }
                    style={{
                      padding: '8px 12px',
                      borderRadius: '6px',
                      backgroundColor: '#FFFFFF',
                      border: '1px solid #E2E8F0',
                      fontSize: '14px',
                      color: '#0F172A',
                      width: '100%',
                      boxSizing: 'border-box',
                    }}
                  >
                    <option value="">Vyberte odporúčanie</option>
                    <option value="odporúčam pokračovať">Odporúčam pokračovať</option>
                    <option value="neodporúčam pokračovať">Neodporúčam pokračovať</option>
                  </select>
                </div>

                <div style={{ display: 'grid', gap: '6px' }}>
                  <label
                    htmlFor="eval-comment"
                    style={{
                      fontSize: '11px',
                      fontWeight: 700,
                      color: '#64748B',
                      letterSpacing: '0.04em',
                    }}
                  >
                    SLOVNÉ HODNOTENIE *
                  </label>
                  <textarea
                    id="eval-comment"
                    rows={4}
                    disabled={busy}
                    placeholder="Napíšte, ako hodnotíte kandidáta."
                    value={comment}
                    onChange={(e) => setComment(e.target.value)}
                    style={{
                      padding: '10px 12px',
                      borderRadius: '6px',
                      backgroundColor: '#FFFFFF',
                      border: '1px solid #E2E8F0',
                      fontSize: '14px',
                      color: '#0F172A',
                      width: '100%',
                      boxSizing: 'border-box',
                      resize: 'vertical',
                      fontFamily: 'inherit',
                    }}
                  />
                </div>
              </DialogContent>
              <DialogActions
                style={{
                  backgroundColor: '#F8FAFC',
                  borderTop: '1px solid #E2E8F0',
                  padding: '14px 24px',
                }}
              >
                <Button
                  appearance="secondary"
                  size="small"
                  style={{ padding: '3px 12px' }}
                  disabled={busy}
                  onClick={() => setIsFormOpen(false)}
                >
                  Zrušiť
                </Button>
                <Button
                  className={styles.primaryButton}
                  size="small"
                  style={{ padding: '3px 12px' }}
                  disabled={busy}
                  onClick={() => void handleSaveEvaluation()}
                >
                  {busy ? 'Ukladá sa…' : 'Uložiť hodnotenie'}
                </Button>
              </DialogActions>
            </DialogBody>
          </DialogSurface>
        </Dialog>
      )}

      {isDeleteOpen && (
        <Dialog
          open={isDeleteOpen}
          onOpenChange={(_, data) => {
            if (!data.open && !deleteEvaluation.isPending) setIsDeleteOpen(false)
          }}
        >
          <DialogSurface style={{ maxWidth: '460px', width: '90vw', padding: 0, overflow: 'hidden' }}>
            <DialogBody style={{ gap: 0 }}>
              <DialogTitle
                style={{
                  backgroundColor: '#F8FAFC',
                  borderBottom: '1px solid #E2E8F0',
                  padding: '18px 24px',
                }}
              >
                Odstrániť moje hodnotenie?
              </DialogTitle>
              <DialogContent style={{ padding: '20px 24px', display: 'grid', gap: '12px' }}>
                {deleteError && (
                  <MessageBar intent="error">
                    <MessageBarBody>{deleteError}</MessageBarBody>
                  </MessageBar>
                )}
                <p style={{ margin: 0, fontSize: '13px', color: '#64748B', lineHeight: 1.5 }}>
                  Naozaj chcete odstrániť svoje hodnotenie tohto kandidáta? Odstráni sa
                  známka aj slovné hodnotenie.
                </p>
              </DialogContent>
              <DialogActions
                style={{
                  backgroundColor: '#F8FAFC',
                  borderTop: '1px solid #E2E8F0',
                  padding: '14px 24px',
                }}
              >
                <Button
                  appearance="secondary"
                  size="small"
                  style={{
                    padding: '1px 14px',
                    minHeight: '22px',
                    height: '22px',
                    width: 'auto',
                    whiteSpace: 'nowrap',
                  }}
                  disabled={deleteEvaluation.isPending}
                  onClick={() => setIsDeleteOpen(false)}
                >
                  Zrušiť
                </Button>
                <Button
                  appearance="secondary"
                  size="small"
                  style={{
                    backgroundColor: '#FEE2E2',
                    color: '#B91C1C',
                    border: 'none',
                    fontWeight: 600,
                    padding: '1px 14px',
                    minHeight: '22px',
                    height: '22px',
                    width: 'auto',
                    maxWidth: 'none',
                    whiteSpace: 'nowrap',
                  }}
                  disabled={deleteEvaluation.isPending}
                  onClick={() => void handleDeleteEvaluation()}
                >
                  {deleteEvaluation.isPending ? 'Odstraňuje sa…' : 'Odstrániť hodnotenie'}
                </Button>
              </DialogActions>
            </DialogBody>
          </DialogSurface>
        </Dialog>
      )}
    </div>
  )
}
