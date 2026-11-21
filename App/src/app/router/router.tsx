import { createBrowserRouter } from 'react-router'
import { PublicLayout } from '../layout/PublicLayout.tsx'
import { AccessDeniedPage } from './Error/AccessDeniedPage.tsx'
import { NotFoundPage } from './Error/NotFoundPage.tsx'
import { HomePage } from './PublicUser/HomePage.tsx'
import { LoginPage } from './PublicUser/LoginPage.tsx'
import { JobOfferDetailPage } from './PublicUser/JobOfferDetailPage.tsx'
import { JobApplicationPage } from './PublicUser/JobApplicationPage.tsx'
import { JobOffersPage } from './PublicUser/JobOffersPage.tsx'

// Two route trees (ADR-F004). Everything under /staff is lazy: applicants never download staff code or MSAL.
export const router = createBrowserRouter([
  {
    path: '/',
    Component: PublicLayout,
    children: [{ index: true, Component: HomePage }],
  },
  {
    path: '/aktualne-pozicie',
    Component: PublicLayout,
    children: [{ index: true, Component: JobOffersPage }],
  },
  {
    path: '/aktualne-pozicie/:offerId',
    Component: PublicLayout,
    children: [{ index: true, Component: JobOfferDetailPage }],
  },
  {
    path: '/aktualne-pozicie/:offerId/ziadost',
    Component: PublicLayout,
    children: [{ index: true, Component: JobApplicationPage }],
  },
  { path: '/login', Component: LoginPage },
  { path: '/access-denied', Component: AccessDeniedPage },
  {
    path: '/staff',
    lazy: () =>
      import('./Staff/staffRoute.tsx').then((m) => m.loadStaffRoute()),
    children: [
      {
        index: true,
        lazy: () =>
          import('./Staff/StaffHomePage.tsx').then((m) => ({
            Component: m.StaffHomePage,
          })),
      },
      {
        path: 'access-denied',
        lazy: () =>
          import('./Error/AccessDeniedPage.tsx').then((m) => ({
            Component: m.StaffAccessDeniedPage,
          })),
      },
      {
        path: 'jobs',
        lazy: () =>
          import('./Staff/StaffJobPostsPage.tsx').then((m) => ({
            Component: m.StaffJobPostsPage,
          })),
      },
      {
        path: 'jobs/new',
        lazy: () =>
          import('./Staff/StaffJobsPage.tsx').then((m) => ({
            Component: m.StaffJobsPage,
          })),
      },
      {
        path: 'jobs/:jobPostId',
        lazy: () =>
          import('./Staff/StaffJobPostDetailPage.tsx').then((m) => ({
            Component: m.StaffJobPostDetailPage,
          })),
      },
      {
        path: 'jobs/:jobPostId/upravit',
        lazy: () =>
          import('./Staff/StaffJobPostEditPage.tsx').then((m) => ({
            Component: m.StaffJobPostEditPage,
          })),
      },
      {
        path: 'jobs/:jobPostId/kandidat',
        lazy: () =>
          import('./Staff/StaffManualCandidatePage.tsx').then((m) => ({
            Component: m.StaffManualCandidatePage,
          })),
      },
      {
        path: 'jobs/:jobPostId/kandidati/:applicationId',
        lazy: () =>
          import('./Staff/StaffCandidateDetailPage.tsx').then((m) => ({
            Component: m.StaffCandidateDetailPage,
          })),
      },
      {
        path: 'jobs/:jobPostId/kandidati/:applicationId/upravit',
        lazy: () =>
          import('./Staff/StaffCandidateEditPage.tsx').then((m) => ({
            Component: m.StaffCandidateEditPage,
          })),
      },
    ],
  },
  { path: '*', Component: NotFoundPage },
])
