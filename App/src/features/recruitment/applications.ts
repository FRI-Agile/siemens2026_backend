import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { ApiError, request } from '../../shared/api/http.ts'
import { useCommand } from '../../shared/api/useCommand.ts'
import { getAccessToken } from '../../shared/auth/staffAuth.ts'
import { useStaffAuth } from '../../shared/auth/StaffAuthContext.ts'
import type { CurrentStaff } from '../../shared/auth/useCurrentStaff.ts'

/** Where an application is in the pipeline; mirrors `ApplicationStatuses` in RecruitmentVocabulary.cs (Slovak codes). */
export const applicationStatuses = [
  'nová žiadosť',
  'predvýber',
  'pohovor',
  'ponuka',
  'prijatý',
  'odmietnutý',
] as const

export type ApplicationStatus = (typeof applicationStatuses)[number]

/**
 * Whether `staff` sees a post's candidates in `nová žiadosť`: an admin on every post, a recruiter on the posts
 * assigned to them. A hiring manager sees a candidate only once the recruiter has moved it to `predvýber`
 * (roles-permissions.md §3). The API enforces the same rule (`JobPostAccess.SeesNewApplicationsOf`); here it only
 * decides which states the filter offers.
 */
export function seesNewApplications(
  staff: CurrentStaff | undefined,
  post: { recruiterId: string },
): boolean {
  if (!staff) return false
  return (
    staff.roles.includes('Admin') ||
    (staff.roles.includes('Recruiter') && post.recruiterId === staff.id)
  )
}

/** The states `staff` can see on `post`, in pipeline order. */
export function visibleApplicationStatuses(
  staff: CurrentStaff | undefined,
  post: { recruiterId: string },
): readonly ApplicationStatus[] {
  return seesNewApplications(staff, post)
    ? applicationStatuses
    : applicationStatuses.filter((status) => status !== 'nová žiadosť')
}

export const applicationStatusLabels: Record<ApplicationStatus, string> = {
  'nová žiadosť': 'Nová žiadosť',
  predvýber: 'Predvýber',
  pohovor: 'Pohovor',
  ponuka: 'Ponuka',
  prijatý: 'Prijatý',
  odmietnutý: 'Odmietnutý',
}

/** One applicant in `POST /job-posts/{id}/applications/search`. */
export interface ApplicationListItem {
  id: string
  firstName: string
  lastName: string
  email: string
  /** E.164 (`+421…`); `null` when the applicant gave none. */
  phoneNumber: string | null
  status: ApplicationStatus
  /** Added by a recruiter or an admin by hand rather than submitted through the public form. */
  isManual: boolean
  createdAt: string
}

export interface ApplicationPage {
  items: ApplicationListItem[]
  /** How many applicants match across all pages. */
  total: number
  offset: number
  limit: number
}

export interface CreateManualApplicationBody {
  jobPostId: string
  firstName: string
  lastName: string
  email: string
  phoneNumber: string | null
}

export interface ManualApplication {
  id: string
  jobPostId: string
  firstName: string
  lastName: string
  email: string
  phoneNumber: string | null
  status: ApplicationStatus
  isManual: boolean
  createdAt: string
  createdBy: string
  version: number
}

/** `POST /api/v1/recruitment/applications`: a recruiter or admin adds a candidate without documents. */
export function useCreateManualApplication() {
  const auth = useStaffAuth()

  return useCommand(
    async (body: CreateManualApplicationBody, idempotencyKey) => {
      const accessToken = await getAccessToken(auth)
      return request<ManualApplication>('/api/v1/recruitment/applications', {
        method: 'POST',
        headers: {
          Authorization: `Bearer ${accessToken}`,
          'Content-Type': 'application/json',
        },
        body: JSON.stringify(body),
        idempotencyKey,
      })
    },
  )
}

/** The full detail of one application, returned by `GET /api/v1/recruitment/applications/{id}`. */
export interface ApplicationDetail {
  id: string
  firstName: string
  lastName: string
  email: string
  /** E.164 (`+421…`); `null` when not given. */
  phoneNumber: string | null
  jobPost: { id: string; title: string; status: string }
  status: ApplicationStatus
  isManual: boolean
  createdAt: string
  createdBy: string | null
  updatedAt: string | null
  version: number
  allowedStatuses: ApplicationStatus[]
  canCorrectStatus: boolean
  documents: { id: string; type: string; fileId: string; createdAt: string }[]
}

export interface ApplicationStatusHistory {
  applicationId: string
  status: ApplicationStatus
  items: {
    id: string
    fromStatus: ApplicationStatus
    toStatus: ApplicationStatus
    changedAt: string
    changedByName: string
    changedByRole: string
    isCorrection: boolean
  }[]
}

export function useApplicationStatusHistory(applicationId: string, enabled: boolean) {
  const auth = useStaffAuth()
  return useQuery({
    queryKey: ['recruitment', 'applications', applicationId, 'status-history'],
    queryFn: async ({ signal }) => request<ApplicationStatusHistory>(
      `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/status-history`,
      { headers: { Authorization: `Bearer ${await getAccessToken(auth)}` }, signal },
    ),
    enabled: Boolean(applicationId) && enabled,
  })
}

/** `GET /api/v1/recruitment/applications/{applicationId}` */
export function useApplication(applicationId: string) {
  const auth = useStaffAuth()

  return useQuery({
    queryKey: ['recruitment', 'applications', applicationId],
    queryFn: async ({ signal }) =>
      request<ApplicationDetail>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}`,
        {
          headers: {
            Authorization: `Bearer ${await getAccessToken(auth)}`,
          },
          signal,
        },
      ),
    enabled: Boolean(applicationId),
  })
}

/** File download URL metadata from `GET /api/v1/files/{fileId}/url`. */
export interface FileDownloadInfo {
  url: string
  fileName: string
  contentType: string
  sizeBytes: number
  expiresAt: string
}

/** `GET /api/v1/files/{fileId}/url` */
export function useFileDownloadUrl(fileId: string | null | undefined) {
  const auth = useStaffAuth()

  return useQuery({
    queryKey: ['files', fileId, 'url'],
    queryFn: async ({ signal }) => {
      if (!fileId) throw new Error('Chýba identifikátor súboru.')
      return request<FileDownloadInfo>(
        `/api/v1/files/${encodeURIComponent(fileId)}/url`,
        {
          headers: {
            Authorization: `Bearer ${await getAccessToken(auth)}`,
          },
          signal,
        },
      )
    },
    enabled: Boolean(fileId),
    staleTime: 0,
    refetchInterval: (query) =>
      query.state.data || (query.state.error && !(query.state.error instanceof ApiError && query.state.error.status === 404))
        ? false
        : 5000,
  })
}

/** The body of `PUT /api/v1/recruitment/applications/{applicationId}`. */
export interface UpdateApplicationBody {
  firstName: string
  lastName: string
  email: string
  phoneNumber: string | null
  version: number
}

/** The response from `PUT /api/v1/recruitment/applications/{applicationId}`. */
export interface UpdatedApplication {
  id: string
  jobPostId: string
  firstName: string
  lastName: string
  email: string
  phoneNumber: string | null
  status: ApplicationStatus
  updatedAt: string | null
  updatedBy: string | null
  version: number
}

/** `PUT /api/v1/recruitment/applications/{applicationId}/status`. */
export function useChangeApplicationStatus() {
  const auth = useStaffAuth()

  return useCommand(
    async (
      {
        applicationId,
        status,
        version,
      }: { applicationId: string; status: ApplicationStatus; version: number },
      idempotencyKey,
    ) => {
      const accessToken = await getAccessToken(auth)
      return request<{ id: string; status: ApplicationStatus; version: number }>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/status`,
        {
          method: 'PUT',
          headers: {
            Authorization: `Bearer ${accessToken}`,
            'Content-Type': 'application/json',
          },
          body: JSON.stringify({ status, version }),
          idempotencyKey,
        },
      )
    },
  )
}

/** `PUT /api/v1/recruitment/applications/{applicationId}/status/correction`. */
export function useCorrectApplicationStatus() {
  const auth = useStaffAuth()
  return useCommand(
    async ({ applicationId, status, version }: { applicationId: string; status: ApplicationStatus; version: number }, idempotencyKey) => {
      const accessToken = await getAccessToken(auth)
      return request<{ id: string; status: ApplicationStatus; version: number }>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/status/correction`,
        { method: 'PUT', headers: { Authorization: `Bearer ${accessToken}`, 'Content-Type': 'application/json' }, body: JSON.stringify({ status, version }), idempotencyKey },
      )
    },
  )
}

/** `PUT /api/v1/recruitment/applications/{applicationId}`: update a candidate's details. */
export function useUpdateApplication() {
  const auth = useStaffAuth()

  return useCommand(
    async (
      { id, ...body }: UpdateApplicationBody & { id: string },
      idempotencyKey,
    ) => {
      const accessToken = await getAccessToken(auth)
      return request<UpdatedApplication>(
        `/api/v1/recruitment/applications/${encodeURIComponent(id)}`,
        {
          method: 'PUT',
          headers: {
            Authorization: `Bearer ${accessToken}`,
            'Content-Type': 'application/json',
          },
          body: JSON.stringify(body),
          idempotencyKey,
        },
      )
    },
  )
}

/** `DELETE /api/v1/recruitment/applications/{applicationId}/documents/{documentId}`: remove a candidate's document. */
export function useDeleteApplicationDocument() {
  const auth = useStaffAuth()

  return useCommand(
    async (
      { applicationId, documentId }: { applicationId: string; documentId: string },
      idempotencyKey,
    ) => {
      const accessToken = await getAccessToken(auth)
      return request<{ fileId: string; fileName: string }>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/documents/${encodeURIComponent(documentId)}`,
        {
          method: 'DELETE',
          headers: {
            Authorization: `Bearer ${accessToken}`,
          },
          idempotencyKey,
        },
      )
    },
  )
}

interface UploadIntent {
  fileId: string
  uploadUrl: string
  uploadHeaders: Record<string, string>
}

export interface AddedApplicationDocument {
  fileId: string
  fileName: string
}

/**
 * Attach a document to a candidate in 3 steps per docs/api/files/files.md:
 * 1. Request presigned upload URL (`POST /api/v1/files/uploads`)
 * 2. Upload raw bytes to storage (`PUT <uploadUrl>`)
 * 3. Reference `fileId` on the application (`POST /api/v1/recruitment/applications/{applicationId}/documents`)
 */
export function useAddApplicationDocument() {
  const auth = useStaffAuth()

  return useCommand(
    async (
      {
        applicationId,
        type,
        file,
      }: { applicationId: string; type: string; file: File },
      idempotencyKey,
    ) => {
      const contentType = file.type || 'application/octet-stream'

      const intent = await request<UploadIntent>('/api/v1/files/uploads', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          purpose: 'application_document',
          fileName: file.name,
          contentType,
          sizeBytes: file.size,
        }),
        idempotencyKey,
      })

      const putResponse = await fetch(intent.uploadUrl, {
        method: 'PUT',
        headers: intent.uploadHeaders,
        body: file,
      })
      if (!putResponse.ok) {
        throw new Error(`Súbor ${file.name} sa nepodarilo nahrať do úložiska.`)
      }

      const accessToken = await getAccessToken(auth)
      const added = await request<{ fileId: string; fileName: string }>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/documents`,
        {
          method: 'POST',
          headers: {
            Authorization: `Bearer ${accessToken}`,
            'Content-Type': 'application/json',
          },
          body: JSON.stringify({
            type,
            fileId: intent.fileId,
          }),
          idempotencyKey,
        },
      )
      return { fileId: added.fileId, fileName: added.fileName } satisfies AddedApplicationDocument
    },
  )
}

/** The body of `POST /job-posts/{id}/applications/search`; the API checks the same limits (1 to 100 a page). */
export interface ApplicationFilter {
  offset: number
  limit: number
  /** The applicant's name (ignoring case and accents, forgiving a typo) or e-mail (contains). */
  search?: string
  /** Any of these; every state when empty or left out. */
  statuses?: readonly ApplicationStatus[]
  sort?: 'newest' | 'oldest' | 'lastName'
}

export interface DashboardSummary {
  openJobPostCount: number
  candidateCount: number
  candidatesByStatus: { status: ApplicationStatus; count: number }[]
}

/** Aggregate counts for the signed-in staff member, returned by the existing dashboard endpoint. */
export function useDashboardSummary() {
  const auth = useStaffAuth()

  return useQuery({
    queryKey: ['recruitment', 'dashboard', 'summary'],
    queryFn: async ({ signal }) =>
      request<DashboardSummary>('/api/v1/recruitment/dashboard/summary', {
        headers: { Authorization: `Bearer ${await getAccessToken(auth)}` },
        signal,
      }),
  })
}

/**
 * One page of a job post's applicants, searched and filtered on the server. Only staff who may work with the post get
 * them; anyone else gets a 404. Each filter is its own query key, so a late answer to an older search never replaces
 * a newer one (see `useManagedJobPosts`).
 */
export function useJobPostApplications(
  jobPostId: string,
  filter: ApplicationFilter,
) {
  const auth = useStaffAuth()

  return useQuery({
    queryKey: ['recruitment', 'job-posts', jobPostId, 'applications', filter],
    queryFn: async ({ signal }) =>
      request<ApplicationPage>(
        `/api/v1/recruitment/job-posts/${encodeURIComponent(jobPostId)}/applications/search`,
        {
          method: 'POST',
          headers: {
            Authorization: `Bearer ${await getAccessToken(auth)}`,
            'Content-Type': 'application/json',
          },
          body: JSON.stringify(filter),
          signal,
        },
      ),
    placeholderData: keepPreviousData,
  })
}

/** Load every page of applicants for dashboard aggregates using the existing search endpoint. */
export function useAllJobPostApplications(jobPostId: string) {
  const auth = useStaffAuth()

  return useQuery({
    queryKey: ['recruitment', 'job-posts', jobPostId, 'applications', 'all'],
    queryFn: async ({ signal }) => {
      const limit = 100
      const items: ApplicationListItem[] = []
      let total = 0

      do {
        const page = await request<ApplicationPage>(
          `/api/v1/recruitment/job-posts/${encodeURIComponent(jobPostId)}/applications/search`,
          {
            method: 'POST',
            headers: {
              Authorization: `Bearer ${await getAccessToken(auth)}`,
              'Content-Type': 'application/json',
            },
            body: JSON.stringify({ offset: items.length, limit }),
            signal,
          },
        )
        items.push(...page.items)
        total = page.total
        if (page.items.length === 0) break
      } while (items.length < total)

      return { items, total }
    },
  })
}

export type EvaluationRecommendation =
  | 'odporúčam pokračovať'
  | 'neodporúčam pokračovať'

export interface ApplicationEvaluationItem {
  id: string
  rating: number
  recommendation: EvaluationRecommendation
  comment: string
  createdAt: string
  createdBy: string
  createdByName: string
  createdByRole: string
  updatedAt: string | null
  version: number
  isMine: boolean
}

export interface ApplicationEvaluationsResponse {
  applicationId: string
  averageRating: number | null
  count: number
  items: ApplicationEvaluationItem[]
}

/** `GET /api/v1/recruitment/applications/{applicationId}/evaluations` */
export function useApplicationEvaluations(applicationId: string) {
  const auth = useStaffAuth()

  return useQuery({
    queryKey: ['recruitment', 'applications', applicationId, 'evaluations'],
    queryFn: async ({ signal }) =>
      request<ApplicationEvaluationsResponse>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/evaluations`,
        {
          headers: { Authorization: `Bearer ${await getAccessToken(auth)}` },
          signal,
        },
      ),
    enabled: Boolean(applicationId),
  })
}

/** `POST /api/v1/recruitment/applications/{applicationId}/evaluations` */
export function useEvaluateApplication() {
  const auth = useStaffAuth()

  return useCommand(
    async (
      {
        applicationId,
        rating,
        recommendation,
        comment,
      }: {
        applicationId: string
        rating: number
        recommendation: EvaluationRecommendation
        comment: string
      },
      idempotencyKey,
    ) => {
      const accessToken = await getAccessToken(auth)
      return request<ApplicationEvaluationItem>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/evaluations`,
        {
          method: 'POST',
          headers: {
            Authorization: `Bearer ${accessToken}`,
            'Content-Type': 'application/json',
          },
          body: JSON.stringify({ rating, recommendation, comment }),
          idempotencyKey,
        },
      )
    },
  )
}

/** `PUT /api/v1/recruitment/applications/{applicationId}/evaluations/{evaluationId}` */
export function useUpdateApplicationEvaluation() {
  const auth = useStaffAuth()

  return useCommand(
    async (
      {
        applicationId,
        evaluationId,
        rating,
        recommendation,
        comment,
        version,
      }: {
        applicationId: string
        evaluationId: string
        rating: number
        recommendation: EvaluationRecommendation
        comment: string
        version: number
      },
      idempotencyKey,
    ) => {
      const accessToken = await getAccessToken(auth)
      return request<ApplicationEvaluationItem>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/evaluations/${encodeURIComponent(evaluationId)}`,
        {
          method: 'PUT',
          headers: {
            Authorization: `Bearer ${accessToken}`,
            'Content-Type': 'application/json',
          },
          body: JSON.stringify({ rating, recommendation, comment, version }),
          idempotencyKey,
        },
      )
    },
  )
}

/** `DELETE /api/v1/recruitment/applications/{applicationId}/evaluations/{evaluationId}` */
export function useDeleteApplicationEvaluation() {
  const auth = useStaffAuth()

  return useCommand(
    async (
      {
        applicationId,
        evaluationId,
      }: { applicationId: string; evaluationId: string },
      idempotencyKey,
    ) => {
      const accessToken = await getAccessToken(auth)
      return request<void>(
        `/api/v1/recruitment/applications/${encodeURIComponent(applicationId)}/evaluations/${encodeURIComponent(evaluationId)}`,
        {
          method: 'DELETE',
          headers: {
            Authorization: `Bearer ${accessToken}`,
          },
          idempotencyKey,
        },
      )
    },
  )
}
