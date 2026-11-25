import { Button, makeStyles } from '@fluentui/react-components'
import { AddRegular, ChevronRightRegular } from '@fluentui/react-icons'
import { Link } from 'react-router'
import {
  FilterChecks,
  FilterChoice,
  JobPostListToolbar,
  JobPostPager,
  JobPostTable,
} from '../../../features/recruitment/jobPostList/JobPostList.tsx'
import {
  employmentTypeOptions,
  listParam,
  sortOptions,
  useJobPostListParams,
} from '../../../features/recruitment/jobPostList/useJobPostListParams.ts'
import {
  managedJobPostStatuses,
  managedJobPostStatusLabels,
  useManagedJobPosts,
} from '../../../features/recruitment/managedJobPosts.ts'
import { JobPostStatusBadge } from '../../../features/recruitment/StatusBadge.tsx'
import { ApiError } from '../../../shared/api/http.ts'
import { useCurrentStaff } from '../../../shared/auth/useCurrentStaff.ts'

const useStyles = makeStyles({
  container: {
    display: 'block',
    justifyItems: 'stretch',
    width: '100%',
    maxWidth: '1200px',
    boxSizing: 'border-box',
    margin: '0 auto',
    padding: '40px 32px 64px',
    '@media (max-width: 700px)': {
      padding: '24px 16px 40px',
    },
  },
  header: {
    marginBottom: '28px',
  },
  heading: {
    margin: '0 0 8px 0',
    color: '#0F172A',
    fontSize: '28px',
    fontWeight: 700,
    lineHeight: 1.2,
  },
  intro: {
    margin: 0,
    color: '#64748B',
    fontSize: '15px',
    lineHeight: 1.5,
  },
  card: {
    backgroundColor: '#FFFFFF',
    borderRadius: '16px',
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
    boxShadow: '0 4px 20px rgba(0, 0, 0, 0.03)',
    padding: '24px 24px 28px',
    display: 'flex',
    flexDirection: 'column',
    gap: '20px',
  },
  toolbarWrapper: {
    '& .fui-Input': {
      boxShadow: 'none',
    },
    '& .fui-Button': {
      boxShadow: 'none',
    },
  },
  newButton: {
    alignSelf: 'flex-start',
    backgroundColor: '#EA580C',
    color: '#FFFFFF',
    fontWeight: 600,
    borderRadius: '8px',
    borderTopWidth: '0px',
    borderBottomWidth: '0px',
    borderLeftWidth: '0px',
    borderRightWidth: '0px',
    padding: '8px 16px',
    ':hover': {
      backgroundColor: '#C2410C',
      color: '#FFFFFF',
    },
    ':active': {
      backgroundColor: '#9A3412',
      color: '#FFFFFF',
    },
  },
  chevronLink: {
    color: '#64748B',
    fontSize: '20px',
    display: 'inline-flex',
    alignItems: 'center',
    justifyContent: 'center',
    textDecoration: 'none',
    width: '32px',
    height: '32px',
    borderRadius: '6px',
    ':hover': {
      color: '#1F2933',
      backgroundColor: '#F1F5F9',
    },
  },
})

const statusOptions = managedJobPostStatuses.map((status) => ({
  value: status,
  label: managedJobPostStatusLabels[status],
}))

/** Posts per page. */
const PAGE_SIZE = 20

export function StaffJobPostsPage() {
  const styles = useStyles()
  const list = useJobPostListParams()
  const statuses = listParam(list.params, 'stav', managedJobPostStatuses)
  const { data, error, isPending, isPlaceholderData } = useManagedJobPosts({
    offset: (list.page - 1) * PAGE_SIZE,
    limit: PAGE_SIZE,
    search: list.search || undefined,
    statuses,
    employmentTypes: list.employmentTypes,
    sort: list.sort,
  })
  const { data: me } = useCurrentStaff()
  const canManage =
    me?.roles.some((role) => ['HiringManager', 'Admin'].includes(role)) ?? false

  const activeFilters =
    statuses.length +
    list.employmentTypes.length +
    Number(list.sort !== list.defaultSort)
  const message = isPending
    ? 'Načítava sa…'
    : error
      ? error instanceof ApiError && error.status === 403
        ? 'Na správu pracovných ponúk nemáte oprávnenie.'
        : 'Pracovné ponuky sa nepodarilo načítať.'
      : data.items.length > 0
        ? undefined
        : data.total > 0
          ? 'Na tejto strane už nie sú žiadne pracovné ponuky.'
          : 'Nenašli sa žiadne pracovné ponuky.'

  return (
    <main className={styles.container}>
      <header className={styles.header}>
        <h1 className={styles.heading}>Pracovné pozície</h1>
        <p className={styles.intro}>Zoznam vytvorených pracovných pozícií.</p>
      </header>

      <div className={styles.card}>
        {canManage && (
          <Button
            as="a"
            href="/staff/jobs/new"
            className={styles.newButton}
            icon={<AddRegular />}
          >
            Nová pracovná pozícia
          </Button>
        )}

        <div className={styles.toolbarWrapper}>
          <JobPostListToolbar
            sticky={false}
            searchInput={list.searchInput}
            onSearchInput={list.setSearchInput}
            activeFilters={activeFilters}
            onClearFilters={() => list.clearFilters({ stav: undefined })}
          >
            <FilterChecks
              label="Stav"
              values={statuses}
              options={statusOptions}
              onToggle={(status) =>
                list.toggle('stav', managedJobPostStatuses, status)
              }
            />
            <FilterChecks
              label="Typ pracovného pomeru"
              values={list.employmentTypes}
              options={employmentTypeOptions}
              onToggle={list.toggleEmploymentType}
            />
            <FilterChoice
              label="Zoradiť"
              value={list.sort}
              options={sortOptions(Boolean(list.search))}
              onChange={list.setSort}
            />
          </JobPostListToolbar>
        </div>

        <JobPostTable
          items={data?.items ?? []}
          linkTo={(post) => `/staff/jobs/${post.id}`}
          extraColumn={{
            header: 'Stav',
            render: (post) => <JobPostStatusBadge status={post.status} />,
          }}
          actions={(post) => (
            <Link
              to={`/staff/jobs/${post.id}`}
              className={styles.chevronLink}
              aria-label={`Zobraziť detail pozície ${post.title}`}
              title="Zobraziť detail"
            >
              <ChevronRightRegular aria-hidden="true" />
            </Link>
          )}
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
      </div>
    </main>
  )
}
