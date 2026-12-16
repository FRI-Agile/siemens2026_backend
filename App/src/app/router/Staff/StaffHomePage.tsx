import { makeStyles } from '@fluentui/react-components'
import { useState } from 'react'
import { Link } from 'react-router'
import {
  applicationStatuses,
  useDashboardSummary,
  useJobPostApplications,
  type ApplicationStatus,
} from '../../../features/recruitment/applications.ts'
import {
  useManagedJobPosts,
  type ManagedJobPost,
} from '../../../features/recruitment/managedJobPosts.ts'
import { JobPostStatusBadge } from '../../../features/recruitment/StatusBadge.tsx'
import { ApplicationStatusBadge } from '../../../features/recruitment/StatusBadge.tsx'
import { employmentTypeLabels } from '../../../features/recruitment/vocabulary.ts'
import { ApiError } from '../../../shared/api/http.ts'
import { useCurrentStaff } from '../../../shared/auth/useCurrentStaff.ts'

const useStyles = makeStyles({
  main: {
    display: 'block',
    justifyItems: 'stretch',
    width: '100%',
    boxSizing: 'border-box',
    padding: '32px 32px 64px',
  },
  header: {
    textAlign: 'center',
    marginBottom: '28px',
  },
  heading: {
    margin: 0,
    color: '#0F172A',
    fontSize: '28px',
    fontWeight: 700,
  },
  subtitle: {
    margin: '8px 0 0',
    color: '#64748B',
    fontSize: '14px',
  },
  statsGrid: {
    display: 'grid',
    gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
    gap: '20px',
    marginBottom: '32px',
    '@media (max-width: 700px)': {
      gridTemplateColumns: '1fr',
    },
  },
  statCard: {
    padding: '24px',
    backgroundColor: '#FFFFFF',
    border: '1px solid #E2E8F0',
    borderRadius: '12px',
    boxShadow: '0 2px 8px rgba(15, 23, 42, 0.03)',
    display: 'grid',
    gap: '12px',
    alignContent: 'start',
  },
  statLabel: {
    margin: 0,
    color: '#0F172A',
    fontSize: '13px',
    fontWeight: 700,
  },
  statValue: {
    fontSize: '32px',
    fontWeight: 700,
    color: '#0F172A',
    lineHeight: 1.1,
  },
  statLink: {
    color: '#C2410C',
    fontSize: '13px',
    fontWeight: 600,
    textDecoration: 'none',
    ':hover': {
      textDecoration: 'underline',
    },
  },
  statButton: {
    justifySelf: 'start',
    padding: 0,
    border: 0,
    backgroundColor: 'transparent',
    color: '#C2410C',
    fontSize: '13px',
    fontWeight: 600,
    textDecoration: 'underline',
    cursor: 'pointer',
  },
  statusList: {
    display: 'grid',
    gap: '10px',
    marginTop: '4px',
  },
  statusRow: {
    display: 'flex',
    justifyContent: 'space-between',
    alignItems: 'center',
    gap: '12px',
  },
  sectionHeading: {
    margin: '0 0 16px',
    color: '#0F172A',
    fontSize: '18px',
    fontWeight: 700,
  },
  positionsList: {
    display: 'grid',
    gap: '16px',
  },
  positionCard: {
    padding: '20px 24px',
    backgroundColor: '#FFFFFF',
    border: '1px solid #E2E8F0',
    borderRadius: '12px',
    boxShadow: '0 2px 8px rgba(15, 23, 42, 0.03)',
    display: 'grid',
    gap: '16px',
  },
  positionHeader: {
    display: 'flex',
    justifyContent: 'space-between',
    alignItems: 'flex-start',
    gap: '16px',
    flexWrap: 'wrap',
  },
  positionTitle: {
    margin: 0,
    color: '#0F172A',
    fontSize: '16px',
    fontWeight: 700,
  },
  positionMeta: {
    margin: '4px 0 0',
    color: '#64748B',
    fontSize: '13px',
  },
  positionActions: {
    display: 'flex',
    alignItems: 'center',
    gap: '16px',
  },
  progressBox: {
    backgroundColor: '#F8FAFC',
    borderRadius: '8px',
    padding: '12px 16px',
    display: 'grid',
    gap: '8px',
  },
  progressText: {
    display: 'flex',
    alignItems: 'center',
    gap: '12px',
    fontSize: '13px',
  },
  progressTrack: {
    width: '220px',
    maxWidth: '100%',
    height: '6px',
    backgroundColor: '#E2E8F0',
    borderRadius: '999px',
    overflow: 'hidden',
  },
  error: {
    color: '#C62828',
  },
})

export function StaffHomePage() {
  const styles = useStyles()
  const { data: me, error, isPending } = useCurrentStaff()
  const openPosts = useManagedJobPosts({
    offset: 0,
    limit: 100,
    statuses: ['published'],
  })
  const dashboardSummary = useDashboardSummary()
  const [isStatusBreakdownOpen, setIsStatusBreakdownOpen] = useState(false)

  if (isPending) return <main className={styles.main}>Načítava sa…</main>

  if (error) {
    const status = error instanceof ApiError ? error.status : undefined
    return (
      <main className={styles.main}>
        <p className={styles.error}>
          {status === 403
            ? 'Ste prihlásený, ale váš účet nemá pridelenú Healthy Hires rolu.'
            : status === 401
              ? 'API neprijal vaše prihlásenie. Odhláste sa a prihláste znova.'
              : 'API nie je dostupné.'}
        </p>
      </main>
    )
  }

  const isAdmin = me.roles.includes('Admin')
  const openCount = dashboardSummary.data?.openJobPostCount ?? openPosts.data?.total ?? 0
  const items = openPosts.data?.items ?? []

  return (
    <main className={styles.main}>
      <header className={styles.header}>
        <h1 className={styles.heading}>Hlavný prehľad</h1>
        <p className={styles.subtitle}>
          {isAdmin
            ? 'Prehľad náboru za celý systém.'
            : 'Prehľad vašich pridelených pracovných pozícií.'}
        </p>
      </header>

      <div className={styles.statsGrid}>
        <section className={styles.statCard}>
          <h2 className={styles.statLabel}>Otvorené pracovné pozície</h2>
          <div className={styles.statValue}>
            {openPosts.isPending ? '…' : openCount}
          </div>
          <Link className={styles.statLink} to="/staff/jobs?stav=published">
            Zobraziť otvorené pozície
          </Link>
        </section>

        <section className={styles.statCard}>
          <h2 className={styles.statLabel}>Kandidáti na otvorených pozíciách</h2>
          <div className={styles.statValue}>
            {dashboardSummary.isPending ? '…' : dashboardSummary.error ? '—' : dashboardSummary.data.candidateCount}
          </div>
          <button
            className={styles.statButton}
            type="button"
            aria-expanded={isStatusBreakdownOpen}
            onClick={() => setIsStatusBreakdownOpen((open) => !open)}
          >
            {isStatusBreakdownOpen ? 'Skryť rozpis stavov' : 'Zobraziť rozpis stavov'}
          </button>
          {isStatusBreakdownOpen && (
            <CandidateStatusBreakdown counts={dashboardSummary.data?.candidatesByStatus ?? []} styles={styles} />
          )}
        </section>
      </div>

      <h2 className={styles.sectionHeading}>Obsadzovanie otvorených pozícií</h2>
      {openPosts.isPending ? (
        <p style={{ color: '#64748B', fontSize: '14px' }}>Načítava sa…</p>
      ) : items.length === 0 ? (
        <p style={{ color: '#64748B', fontSize: '14px' }}>
          Momentálne nemáte žiadne otvorené pracovné pozície.
        </p>
      ) : (
        <div className={styles.positionsList}>
          {items.map((post) => (
            <OpenPositionCard key={post.id} post={post} styles={styles} />
          ))}
        </div>
      )}
    </main>
  )
}

function CandidateStatusBreakdown({
  counts,
  styles,
}: {
  counts: { status: ApplicationStatus; count: number }[]
  styles: ReturnType<typeof useStyles>
}) {
  return (
    <div className={styles.statusList}>
      {applicationStatuses.map((status) => (
        <div className={styles.statusRow} key={status}>
          <ApplicationStatusBadge status={status} />
          <strong>{counts.find((item) => item.status === status)?.count ?? 0}</strong>
        </div>
      ))}
    </div>
  )
}

function OpenPositionCard({
  post,
  styles,
}: {
  post: ManagedJobPost
  styles: ReturnType<typeof useStyles>
}) {
  const { data: acceptedData } = useJobPostApplications(post.id, {
    offset: 0,
    limit: 100,
    statuses: ['prijatý'],
  })

  const acceptedCount = acceptedData?.total ?? 0
  const acceptedItems = acceptedData?.items ?? []
  const remaining = Math.max(0, post.openPositions - acceptedCount)
  const progressPercent =
    post.openPositions > 0
      ? Math.min(100, (acceptedCount / post.openPositions) * 100)
      : 0

  return (
    <section className={styles.positionCard}>
      <div className={styles.positionHeader}>
        <div>
          <h3 className={styles.positionTitle}>{post.title}</h3>
          <p className={styles.positionMeta}>
            {post.location} · {employmentTypeLabels[post.employmentType]}
          </p>
        </div>
        <div className={styles.positionActions}>
          <JobPostStatusBadge status={post.status} />
          <Link className={styles.statLink} to={`/staff/jobs/${post.id}`}>
            Detail pozície
          </Link>
        </div>
      </div>
      <div className={styles.progressBox}>
        <div className={styles.progressText}>
          <span style={{ color: '#64748B' }}>Obsadené</span>
          <strong style={{ color: '#0F172A' }}>
            {acceptedCount} z {post.openPositions}
          </strong>
          {remaining === 0 ? (
            <span style={{ color: '#0B9877', fontWeight: 600 }}>
              Všetky miesta obsadené
            </span>
          ) : (
            <span style={{ color: '#C2410C', fontWeight: 600 }}>
              Zostáva obsadiť {remaining}{' '}
              {remaining === 1
                ? 'miesto'
                : remaining < 5
                  ? 'miesta'
                  : 'miest'}
            </span>
          )}
        </div>
        <div className={styles.progressTrack}>
          <div
            style={{
              width: `${progressPercent}%`,
              height: '100%',
              backgroundColor: remaining === 0 ? '#0B9877' : '#C2410C',
              borderRadius: '999px',
              transition: 'width 0.2s ease',
            }}
          />
        </div>
      </div>
      {acceptedItems.length > 0 && (
        <div style={{ display: 'grid', gap: '6px' }}>
          <span style={{ fontSize: '12px', fontWeight: 700, color: '#334155' }}>
            Prijatí kandidáti
          </span>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '12px' }}>
            {acceptedItems.map((candidate) => (
              <Link
                key={candidate.id}
                className={styles.statLink}
                to={`/staff/jobs/${post.id}/kandidati/${candidate.id}`}
              >
                {candidate.firstName} {candidate.lastName}
              </Link>
            ))}
          </div>
        </div>
      )}
    </section>
  )
}
