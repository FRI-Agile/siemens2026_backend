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
  tokens,
} from '@fluentui/react-components'
import {
  ChevronLeftRegular,
  EditRegular,
} from '@fluentui/react-icons'
import { zodResolver } from '@hookform/resolvers/zod'
import { useState, type ReactNode } from 'react'
import { useForm } from 'react-hook-form'
import { Link, useNavigate, useParams } from 'react-router'
import {
  applicationStatusLabels,
  useCreateManualApplication,
  useJobPostApplications,
  visibleApplicationStatuses,
  type ApplicationListItem,
  type ApplicationStatus,
} from '../../../features/recruitment/applications.ts'
import { JobPostFormFields } from '../../../features/recruitment/jobPostForm/JobPostFormFields.tsx'
import {
  staffJobPostFormSchema,
  useHiringManagers,
  useRecruiters,
  type StaffJobPostForm,
} from '../../../features/recruitment/jobPosts.ts'
import {
  FilterChecks,
  FilterChoice,
  JobPostListToolbar,
  JobPostPager,
  ListTable,
  type ListColumn,
} from '../../../features/recruitment/jobPostList/JobPostList.tsx'
import {
  listParam,
  useJobPostListParams,
} from '../../../features/recruitment/jobPostList/useJobPostListParams.ts'
import {
  canManageJobPost,
  useCloseManagedJobPost,
  useManagedJobPost,
  useReopenManagedJobPost,
  useUpdateManagedJobPost,
  type ManagedJobPost,
} from '../../../features/recruitment/managedJobPosts.ts'
import {
  ApplicationStatusBadge,
  JobPostStatusBadge,
} from '../../../features/recruitment/StatusBadge.tsx'
import {
  employmentTypeLabels,
  formatEuros,
  paymentFrequencyLabels,
} from '../../../features/recruitment/vocabulary.ts'
import { ApiError } from '../../../shared/api/http.ts'
import {
  problemFieldErrors,
  problemMessage,
} from '../../../shared/api/problem.ts'
import { useCurrentStaff } from '../../../shared/auth/useCurrentStaff.ts'

const useStyles = makeStyles({
  // A div, not <main>: the global `main` rule centres its content, and this page is aligned left as in the design.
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
    margin: '20px 0 0',
    color: tokens.colorNeutralForeground1,
    fontSize: '26px',
    lineHeight: '34px',
    fontWeight: 700,
  },
  subtitle: {
    margin: '14px 0 20px',
    color: tokens.colorNeutralForeground3,
    fontSize: '13px',
  },
  card: {
    display: 'grid',
    gap: '36px',
    padding: '36px 20px 40px',
    backgroundColor: tokens.colorNeutralBackground1,
    border: `1px solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusLarge,
    boxShadow: tokens.shadow2,
  },
  titleRow: {
    display: 'flex',
    flexWrap: 'wrap',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: '16px',
    padding: '0 16px',
  },
  title: {
    margin: 0,
    color: tokens.colorNeutralForeground1,
    fontSize: '38px',
    lineHeight: 1.2,
    fontWeight: 700,
  },
  titleActions: {
    display: 'flex',
    alignItems: 'center',
    gap: '12px',
  },
  facts: {
    display: 'grid',
    gridTemplateColumns: 'repeat(3, minmax(0, 1fr))',
    gap: '20px',
    margin: 0,
    padding: '0 20px',
    '@media (max-width: 700px)': {
      gridTemplateColumns: 'minmax(0, 1fr)',
    },
  },
  fact: {
    display: 'grid',
    gap: '6px',
    margin: 0,
  },
  factLabel: {
    color: tokens.colorNeutralForeground2,
    fontSize: '12px',
  },
  factValue: {
    margin: 0,
    color: tokens.colorNeutralForeground1,
    fontSize: '13px',
    fontWeight: 600,
  },
  description: {
    padding: '0 20px',
  },
  descriptionHeading: {
    margin: 0,
    color: tokens.colorNeutralForeground1,
    fontSize: '18px',
    fontWeight: 600,
  },
  descriptionText: {
    margin: '4px 0 0',
    color: tokens.colorNeutralForeground1,
    fontSize: '13px',
    lineHeight: 1.5,
    // The description is plain text; its line breaks are its paragraphs.
    whiteSpace: 'pre-line',
  },
  applicants: {
    display: 'grid',
    gap: '16px',
    paddingTop: '16px',
    borderTop: `1px solid ${tokens.colorNeutralStroke2}`,
  },
  filterTabs: {
    display: 'flex',
    alignItems: 'center',
    gap: '8px',
  },
  filterTabActive: {
    backgroundColor: '#EA580C',
    color: '#FFFFFF',
    fontWeight: 600,
    borderRadius: '6px',
    padding: '6px 16px',
    fontSize: '13px',
    borderTopWidth: '0px',
    borderBottomWidth: '0px',
    borderLeftWidth: '0px',
    borderRightWidth: '0px',
    cursor: 'pointer',
    ':hover': {
      backgroundColor: '#C2410C',
      color: '#FFFFFF',
    },
  },
  filterTabInactive: {
    backgroundColor: '#FFFFFF',
    color: '#334155',
    fontWeight: 500,
    borderRadius: '6px',
    padding: '6px 16px',
    fontSize: '13px',
    borderTopWidth: '1px',
    borderTopStyle: 'solid',
    borderTopColor: '#E2E8F0',
    borderBottomWidth: '1px',
    borderBottomStyle: 'solid',
    borderBottomColor: '#E2E8F0',
    borderLeftWidth: '1px',
    borderLeftStyle: 'solid',
    borderLeftColor: '#E2E8F0',
    borderRightWidth: '1px',
    borderRightStyle: 'solid',
    borderRightColor: '#E2E8F0',
    cursor: 'pointer',
    ':hover': {
      backgroundColor: '#F8FAFC',
    },
  },
  newCandidateButton: {
    backgroundColor: '#EA580C',
    color: '#FFFFFF',
    fontWeight: 600,
    borderRadius: '6px',
    borderTopWidth: '0px',
    borderBottomWidth: '0px',
    borderLeftWidth: '0px',
    borderRightWidth: '0px',
    ':hover': {
      backgroundColor: '#C2410C',
      color: '#FFFFFF',
    },
    ':active': {
      backgroundColor: '#9A3412',
      color: '#FFFFFF',
    },
  },
  name: {
    color: tokens.colorNeutralForeground1,
    fontWeight: 600,
  },
  actionIcon: {
    display: 'inline-flex',
    alignItems: 'center',
    justifyContent: 'center',
    width: '32px',
    height: '32px',
    borderRadius: '6px',
    color: '#475569',
    fontSize: '20px',
    textDecoration: 'none',
    ':hover': {
      color: '#1F2933',
      backgroundColor: '#F1F3F5',
    },
  },
  actionButtons: {
    display: 'inline-flex',
    alignItems: 'center',
    gap: '4px',
  },
})

function Fact({ label, children }: { label: string; children: ReactNode }) {
  const styles = useStyles()
  return (
    <div className={styles.fact}>
      <dt className={styles.factLabel}>{label}</dt>
      <dd className={styles.factValue}>{children}</dd>
    </div>
  )
}

export function StaffJobPostDetailPage() {
  const styles = useStyles()
  const { jobPostId = '' } = useParams()
  const { data: post, error, isPending, refetch } = useManagedJobPost(jobPostId)
  const { data: me } = useCurrentStaff()
  const [isEditOpen, setIsEditOpen] = useState(false)

  const back = (
    <Link className={styles.back} to="/staff/jobs">
      <ChevronLeftRegular aria-hidden="true" /> Späť na pracovné pozície
    </Link>
  )

  if (isPending) {
    return (
      <div className={styles.page}>
        {back}
        <p className={styles.subtitle}>Načítava sa…</p>
      </div>
    )
  }
  if (error || !post) {
    return (
      <div className={styles.page}>
        {back}
        <h1 className={styles.heading}>Podrobnosti pracovnej pozície</h1>
        <MessageBar intent="error" style={{ marginTop: 20 }}>
          <MessageBarBody>
            {error
              ? 'Pracovnú pozíciu sa nepodarilo načítať.'
              : 'Pracovná pozícia nebola nájdená.'}
          </MessageBarBody>
        </MessageBar>
      </div>
    )
  }

  return (
    <div className={styles.page}>
      {back}
      <h1 className={styles.heading}>Podrobnosti pracovnej pozície</h1>
      <p className={styles.subtitle}>
        Detailný popis pracovnej pozície a jej uchádzači.
      </p>
      <section className={styles.card} aria-labelledby="job-post-title">
        <div className={styles.titleRow}>
          <h2 id="job-post-title" className={styles.title}>
            {post.title}
          </h2>
          <div className={styles.titleActions}>
            <JobPostStatusBadge status={post.status} />
            {canManageJobPost(me, post) && (
              <Button
                icon={<EditRegular />}
                onClick={() => setIsEditOpen(true)}
              >
                Upraviť
              </Button>
            )}
          </div>
        </div>
        <dl className={styles.facts}>
          <Fact label="Lokalita">{post.location}</Fact>
          <Fact label="Typ úväzku">
            {employmentTypeLabels[post.employmentType]}
          </Fact>
          <Fact label="Oddelenie">{post.department}</Fact>
        </dl>
        <div className={styles.description}>
          <h3 className={styles.descriptionHeading}>
            Podrobnosti pracovnej pozície
          </h3>
          <p className={styles.descriptionText}>{post.description}</p>
        </div>
        <dl className={styles.facts}>
          <Fact label="Výška mzdy">od {formatEuros(post.salary)}</Fact>
          <Fact label="Frekvencia vyplácania">
            {paymentFrequencyLabels[post.paymentType]}
          </Fact>
          <Fact label="Počet otvorených miest">{post.openPositions}</Fact>
        </dl>
        <Applicants post={post} />
      </section>
      {isEditOpen && (
        <EditJobPostDialog
          key={post.id}
          post={post}
          open={isEditOpen}
          onClose={() => setIsEditOpen(false)}
          onSuccess={() => {
            setIsEditOpen(false)
            void refetch()
          }}
        />
      )}
    </div>
  )
}

/** Applicants per page. */
const PAGE_SIZE = 20

/** `+421905123456` as people read it, `+421 905 123 456`; another country's number as stored. */
function formatPhone(phone: string | null) {
  if (!phone) return '—'
  const slovak = /^\+421(\d{3})(\d{3})(\d{3})$/.exec(phone)
  return slovak ? `+421 ${slovak[1]} ${slovak[2]} ${slovak[3]}` : phone
}

/**
 * The post's applicants: searched by name (forgiving accents and a typo) or e-mail, filtered by state, newest or
 * oldest first, a page at a time. The search, filter and page are in the URL, like the job post list's. A hiring
 * manager never sees `nová žiadosť` on a post they only manage, so the filter does not offer it either.
 */
function Applicants({ post }: { post: ManagedJobPost }) {
  const styles = useStyles()
  const navigate = useNavigate()
  const { data: me } = useCurrentStaff()
  const [isCreateOpen, setIsCreateOpen] = useState(false)
  const jobPostId = post.id
  const allowedStatuses = visibleApplicationStatuses(me, post)
  const statusOptions = allowedStatuses.map((status) => ({
    value: status,
    label: applicationStatusLabels[status],
  }))
  // Recruiters and admins add applicants by hand (roles-permissions.md §3); the API enforces it, here it shapes the UI.
  const canManageCandidates =
    me?.roles.includes('Admin') ||
    (me?.roles.includes('Recruiter') && (!post.recruiterId || post.recruiterId === me.id))
  const canCreateApplicant = post.status === 'published' && canManageCandidates
  // The applicant list has no best-match sort, only newest or oldest first.
  const list = useJobPostListParams({ relevance: false })

  const activeGroupStatuses: ApplicationStatus[] = [
    'nová žiadosť',
    'predvýber',
    'pohovor',
    'ponuka',
  ]
  const closedGroupStatuses: ApplicationStatus[] = ['prijatý', 'odmietnutý']

  // If no specific 'stav' filter is in URL, default to active candidate statuses
  const rawStatuses = listParam(list.params, 'stav', allowedStatuses)
  const isFilterExplicit = list.params.has('stav')
  const statuses = isFilterExplicit
    ? rawStatuses
    : activeGroupStatuses.filter((s) => allowedStatuses.includes(s))
  const requestedApplicationSort = list.params.get('zoradenie')
  const applicationSort =
    requestedApplicationSort === 'priezvisko'
      ? 'lastName'
      : requestedApplicationSort === 'najstarsie'
        ? 'oldest'
        : 'newest'
  const applicationSortOptions = [
    { value: 'newest', label: 'Najnovšie' },
    { value: 'oldest', label: 'Najstaršie' },
    { value: 'lastName', label: 'Priezvisko A – Z' },
  ] as const

  const { data, error, isPending, isPlaceholderData, refetch } = useJobPostApplications(
    jobPostId,
    {
      offset: (list.page - 1) * PAGE_SIZE,
      limit: PAGE_SIZE,
      search: list.search || undefined,
      statuses,
      sort: applicationSort,
    },
  )

  const activeFilters = statuses.length + Number(applicationSort !== 'newest')
  const message = isPending
    ? 'Načítava sa…'
    : error
      ? 'Uchádzačov sa nepodarilo načítať.'
      : data.items.length > 0
        ? undefined
        : data.total > 0
          ? 'Na tejto strane už nie sú žiadni uchádzači.'
          : list.search || statuses.length > 0
            ? 'Nenašli sa žiadni uchádzači.'
            : 'Na túto pozíciu sa zatiaľ nikto neprihlásil.'

  const setGroupStatuses = (group: 'active' | 'closed') => {
    const targetStatuses =
      group === 'active' ? activeGroupStatuses : closedGroupStatuses
    const nextStatuses = targetStatuses.filter((s) => allowedStatuses.includes(s))
    list.update({
      stav: nextStatuses,
    })
  }

  const isCurrentActive =
    statuses.length > 0 &&
    statuses.every((s) => activeGroupStatuses.includes(s)) &&
    activeGroupStatuses
      .filter((s) => allowedStatuses.includes(s))
      .every((s) => statuses.includes(s))

  const isCurrentClosed =
    statuses.length > 0 &&
    statuses.every((s) => closedGroupStatuses.includes(s)) &&
    closedGroupStatuses
      .filter((s) => allowedStatuses.includes(s))
      .every((s) => statuses.includes(s))

  const columns: ListColumn<ApplicationListItem>[] = [
    {
      header: 'Meno',
      render: (a) => <span className={styles.name}>{a.firstName}</span>,
    },
    {
      header: 'Priezvisko',
      render: (a) => <span className={styles.name}>{a.lastName}</span>,
    },
    { header: 'E-mail', render: (a) => a.email },
    { header: 'Telefón', render: (a) => formatPhone(a.phoneNumber) },
    {
      header: 'Stav',
      render: (a) => <ApplicationStatusBadge status={a.status} />,
    },
  ]

  return (
    <div className={styles.applicants}>
      <JobPostListToolbar
        searchInput={list.searchInput}
        onSearchInput={list.setSearchInput}
        searchPlaceholder="Hľadať podľa mena alebo e-mailu"
        searchLabel="Hľadať uchádzačov"
        sticky={false}
        narrowSearch
        action={
          canCreateApplicant && (
            <Button
              className={styles.newCandidateButton}
              size="large"
              onClick={() => setIsCreateOpen(true)}
            >
              Nový kandidát
            </Button>
          )
        }
        activeFilters={activeFilters}
        onClearFilters={() => list.clearFilters({ stav: undefined })}
      >
        <FilterChecks
          label="Stav"
          values={statuses}
          options={statusOptions}
          onToggle={(status) => list.toggle('stav', allowedStatuses, status)}
        />
        <FilterChoice
          label="Zoradiť"
          value={applicationSort}
          options={applicationSortOptions}
          onChange={(sort) =>
            list.update({
              zoradenie:
                sort === 'lastName'
                  ? 'priezvisko'
                  : sort === 'oldest'
                    ? 'najstarsie'
                    : undefined,
            })
          }
        />
      </JobPostListToolbar>

      <div className={styles.filterTabs}>
        <button
          type="button"
          className={
            isCurrentActive ? styles.filterTabActive : styles.filterTabInactive
          }
          onClick={() => setGroupStatuses('active')}
        >
          Aktívni
        </button>
        <button
          type="button"
          className={
            isCurrentClosed ? styles.filterTabActive : styles.filterTabInactive
          }
          onClick={() => setGroupStatuses('closed')}
        >
          Uzavretí
        </button>
      </div>

      <ListTable
        columns={columns}
        items={data?.items ?? []}
        onRowClick={(a) => void navigate(`/staff/jobs/${jobPostId}/kandidati/${a.id}`)}
        message={message}
        busy={isPlaceholderData}
      />
      {data && (
        <JobPostPager
          page={list.page}
          offset={data.offset}
          shown={data.items.length}
          total={data.total}
          disabled={isPlaceholderData}
          onPage={list.setPage}
        />
      )}
      {canCreateApplicant && isCreateOpen && (
        <CreateCandidateDialog
          post={post}
          open={isCreateOpen}
          onClose={() => setIsCreateOpen(false)}
          onSuccess={() => {
            setIsCreateOpen(false)
            void refetch()
          }}
        />
      )}
    </div>
  )
}

const editFormFields = [
  'title',
  'location',
  'department',
  'description',
  'employmentType',
  'salary',
  'paymentType',
  'openPositions',
  'recruiterId',
  'hiringManagerId',
] as const satisfies readonly (keyof StaffJobPostForm)[]

function getEditFormValues(post: ManagedJobPost): StaffJobPostForm {
  return {
    title: post.title,
    location: post.location,
    department: post.department,
    description: post.description,
    openPositions: post.openPositions,
    salary: post.salary,
    paymentType: post.paymentType,
    employmentType: post.employmentType,
    recruiterId: post.recruiterId,
    hiringManagerId: post.hiringManagerId,
  }
}

function EditJobPostDialog({
  post,
  open,
  onClose,
  onSuccess,
}: {
  post: ManagedJobPost
  open: boolean
  onClose: () => void
  onSuccess: () => void
}) {
  const { data: me } = useCurrentStaff()
  const recruiters = useRecruiters(me)
  const isAdmin = me?.roles.includes('Admin') ?? false
  const hiringManagers = useHiringManagers(isAdmin)
  const update = useUpdateManagedJobPost()
  const close = useCloseManagedJobPost()
  const reopen = useReopenManagedJobPost()
  const [failure, setFailure] = useState<string | null>(null)

  const canManage = canManageJobPost(me, post)
  const editable = canManage && post.status !== 'closed'
  const busy = update.isPending || close.isPending || reopen.isPending

  const form = useForm<StaffJobPostForm>({
    resolver: zodResolver(staffJobPostFormSchema),
    defaultValues: getEditFormValues(post),
  })
  const { handleSubmit, setError } = form

  const onFailure = (commandError: Error) =>
    setFailure(problemMessage(commandError))

  function submit(values: StaffJobPostForm, publish: boolean) {
    setFailure(null)
    update.mutate(
      {
        ...values,
        hiringManagerId: isAdmin ? values.hiringManagerId : undefined,
        id: post.id,
        status: publish || post.status !== 'draft' ? 'published' : 'draft',
        version: post.version,
      },
      {
        onSuccess,
        onError: (submitError) => {
          const fields = problemFieldErrors(submitError)
          for (const name of editFormFields) {
            if (fields[name]) setError(name, { message: fields[name] })
          }
          onFailure(submitError)
        },
      },
    )
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(_, data) => {
        if (!data.open && !busy) onClose()
      }}
    >
      <DialogSurface style={{ maxWidth: '720px', width: '92vw', padding: 0, overflow: 'hidden' }}>
        <form
          noValidate
          onSubmit={(event) => {
            const submitter = (event.nativeEvent as SubmitEvent).submitter
            const publish = submitter?.getAttribute('name') === 'publish'
            void handleSubmit((values) => submit(values, publish))(event)
          }}
        >
          <DialogBody style={{ gap: 0 }}>
            <DialogTitle
              style={{
                backgroundColor: '#F8FAFC',
                borderBottom: '1px solid #E2E8F0',
                padding: '18px 24px',
              }}
            >
              Upraviť pracovnú pozíciu
            </DialogTitle>
            <DialogContent
              style={{
                display: 'grid',
                gap: '16px',
                padding: '20px 24px',
                maxHeight: '70vh',
                overflowY: 'auto',
              }}
            >
              {post.status === 'closed' && canManage && (
                <MessageBar intent="info">
                  <MessageBarBody>
                    Pozícia je uzavretá; ak ju chcete upraviť, najprv ju znovu otvorte.
                  </MessageBarBody>
                </MessageBar>
              )}
              {failure && (
                <MessageBar intent="error">
                  <MessageBarBody>{failure}</MessageBarBody>
                </MessageBar>
              )}
              <JobPostFormFields
                form={form}
                recruiters={recruiters}
                hiringManagers={hiringManagers}
                showHiringManager={isAdmin}
                disabled={!editable}
                current={post}
              />
            </DialogContent>
            <DialogActions
              style={{
                backgroundColor: '#F8FAFC',
                borderTop: '1px solid #E2E8F0',
                padding: '14px 24px',
              }}
            >
              {editable && post.status === 'published' && (
                <Button
                  type="button"
                  appearance="secondary"
                  size="small"
                  style={{
                    backgroundColor: '#FEE2E2',
                    color: '#B91C1C',
                    border: 'none',
                    fontWeight: 600,
                    marginRight: 'auto',
                    padding: '4px 12px',
                  }}
                  disabled={busy}
                  onClick={() => {
                    setFailure(null)
                    close.mutate(
                      { jobPostId: post.id, version: post.version },
                      { onSuccess, onError: onFailure },
                    )
                  }}
                >
                  Uzatvoriť pozíciu
                </Button>
              )}
              {canManage && post.status === 'closed' && (
                <Button
                  type="button"
                  appearance="secondary"
                  size="small"
                  style={{ marginRight: 'auto', padding: '4px 12px' }}
                  disabled={busy}
                  onClick={() => {
                    setFailure(null)
                    reopen.mutate(
                      { jobPostId: post.id, version: post.version },
                      { onSuccess, onError: onFailure },
                    )
                  }}
                >
                  Znovu otvoriť
                </Button>
              )}
              <Button
                type="button"
                appearance="secondary"
                size="small"
                style={{ padding: '4px 12px' }}
                disabled={busy}
                onClick={onClose}
              >
                Zrušiť
              </Button>
              {editable && (
                <Button
                  type="submit"
                  name="save"
                  appearance="primary"
                  size="small"
                  style={{
                    backgroundColor: '#C2410C',
                    color: '#FFFFFF',
                    border: 'none',
                    fontWeight: 600,
                    padding: '4px 12px',
                  }}
                  disabled={busy}
                >
                  {update.isPending ? 'Ukladá sa…' : 'Uložiť zmeny'}
                </Button>
              )}
              {editable && post.status === 'draft' && (
                <Button
                  type="submit"
                  name="publish"
                  appearance="secondary"
                  size="small"
                  style={{ padding: '4px 12px' }}
                  disabled={busy}
                >
                  Zverejniť
                </Button>
              )}
            </DialogActions>
          </DialogBody>
        </form>
      </DialogSurface>
    </Dialog>
  )
}

const candidateEmailPattern = /^[^@\s]+@[^@\s]+\.[^@\s]+$/
const candidatePhonePattern = /^\+[1-9][0-9]{6,14}$/

function CreateCandidateDialog({
  post,
  open,
  onClose,
  onSuccess,
}: {
  post: ManagedJobPost
  open: boolean
  onClose: () => void
  onSuccess: () => void
}) {
  const createApplication = useCreateManualApplication()
  const [values, setValues] = useState({
    firstName: '',
    lastName: '',
    email: '',
    phoneNumber: '',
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
    if (!email || email.length > 254 || !candidateEmailPattern.test(email))
      nextErrors.email = 'Zadajte platnú e-mailovú adresu.'
    if (phone && !candidatePhonePattern.test(phone))
      nextErrors.phoneNumber = 'Telefón zadajte vo formáte +421905123456 bez medzier.'

    setErrors(nextErrors)
    return Object.keys(nextErrors).length === 0
  }

  async function handleSubmit() {
    setSubmitError(null)
    if (!validate()) return

    try {
      await createApplication.mutateAsync({
        jobPostId: post.id,
        firstName: values.firstName.trim(),
        lastName: values.lastName.trim(),
        email: values.email.trim(),
        phoneNumber: values.phoneNumber.trim() || null,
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
    <Dialog
      open={open}
      onOpenChange={(_, data) => {
        if (!data.open && !createApplication.isPending) onClose()
      }}
    >
      <DialogSurface style={{ maxWidth: '580px', width: '92vw', padding: 0, overflow: 'hidden' }}>
        <form
          noValidate
          onSubmit={(event) => {
            event.preventDefault()
            void handleSubmit()
          }}
        >
          <DialogBody style={{ gap: 0 }}>
            <DialogTitle
              style={{
                backgroundColor: '#F8FAFC',
                borderBottom: '1px solid #E2E8F0',
                padding: '18px 24px',
              }}
            >
              Nový kandidát
            </DialogTitle>
            <DialogContent style={{ display: 'grid', gap: '16px', padding: '20px 24px' }}>
              <div style={{ fontSize: '13px', color: '#64748B' }}>
                Pracovná pozícia: {post.title}
              </div>

              {submitError && (
                <MessageBar intent="error">
                  <MessageBarBody>{submitError}</MessageBarBody>
                </MessageBar>
              )}

              <div
                style={{
                  display: 'grid',
                  gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
                  gap: '16px',
                }}
              >
                <Field
                  label={
                    <span
                      style={{
                        fontSize: '11px',
                        fontWeight: 700,
                        color: '#64748B',
                        letterSpacing: '0.04em',
                      }}
                    >
                      MENO *
                    </span>
                  }
                  validationMessage={errors.firstName}
                >
                  <Input
                    placeholder="Zadajte hodnotu"
                    value={values.firstName}
                    onChange={(_, data) =>
                      setValues((v) => ({ ...v, firstName: data.value }))
                    }
                    disabled={createApplication.isPending}
                  />
                </Field>
                <Field
                  label={
                    <span
                      style={{
                        fontSize: '11px',
                        fontWeight: 700,
                        color: '#64748B',
                        letterSpacing: '0.04em',
                      }}
                    >
                      PRIEZVISKO *
                    </span>
                  }
                  validationMessage={errors.lastName}
                >
                  <Input
                    placeholder="Zadajte hodnotu"
                    value={values.lastName}
                    onChange={(_, data) =>
                      setValues((v) => ({ ...v, lastName: data.value }))
                    }
                    disabled={createApplication.isPending}
                  />
                </Field>
                <Field
                  label={
                    <span
                      style={{
                        fontSize: '11px',
                        fontWeight: 700,
                        color: '#64748B',
                        letterSpacing: '0.04em',
                      }}
                    >
                      E-MAIL *
                    </span>
                  }
                  validationMessage={errors.email}
                >
                  <Input
                    type="email"
                    placeholder="Zadajte hodnotu"
                    value={values.email}
                    onChange={(_, data) =>
                      setValues((v) => ({ ...v, email: data.value }))
                    }
                    disabled={createApplication.isPending}
                  />
                </Field>
                <Field
                  label={
                    <span
                      style={{
                        fontSize: '11px',
                        fontWeight: 700,
                        color: '#64748B',
                        letterSpacing: '0.04em',
                      }}
                    >
                      TELEFÓNNE ČÍSLO
                    </span>
                  }
                  validationMessage={errors.phoneNumber}
                >
                  <Input
                    type="tel"
                    placeholder="Zadajte hodnotu"
                    value={values.phoneNumber}
                    onChange={(_, data) =>
                      setValues((v) => ({ ...v, phoneNumber: data.value }))
                    }
                    disabled={createApplication.isPending}
                  />
                </Field>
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
                type="button"
                appearance="secondary"
                size="small"
                style={{ padding: '4px 12px' }}
                onClick={onClose}
                disabled={createApplication.isPending}
              >
                Zrušiť
              </Button>
              <Button
                type="submit"
                appearance="primary"
                size="small"
                style={{
                  backgroundColor: '#C2410C',
                  color: '#FFFFFF',
                  border: 'none',
                  fontWeight: 600,
                  padding: '4px 12px',
                }}
                disabled={createApplication.isPending}
              >
                {createApplication.isPending ? 'Vytvára sa…' : 'Vytvoriť kandidáta'}
              </Button>
            </DialogActions>
          </DialogBody>
        </form>
      </DialogSurface>
    </Dialog>
  )
}
