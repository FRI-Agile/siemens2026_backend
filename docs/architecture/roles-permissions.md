# Staff Roles & Permissions

**Scope:** What each staff role in HealthyHires may do: job posts, candidates (applications), candidate status changes and their history, and staff accounts. It is the target model; [§7](#7-implementation-status) lists where the code does not match it yet.

**Out of scope:**

- Applicants (the public). They are anonymous, browse published job posts and submit one application each; see [iam.md §3](iam.md#3-applicants--anonymous-access).
- How staff sign in and how roles reach the API (Entra app roles, the `roles` claim, the `staff-*` policies); see [iam.md §2.3](iam.md#23-roles-and-claims).

## 1. Roles

| Role | App role (value) | Who | In one sentence |
| ---- | ---------------- | --- | --------------- |
| **Admin** | `Admin` | Administrators (*administrátori*) | Can do everything below, on every job post and candidate. |
| **Hiring manager** | `HiringManager` | Hiring managers (*prijímajúci manažéri*), for whose team a position is filled | Creates and manages their own job posts and assigns a recruiter to them; moves their candidates from `predvýber` on. |
| **Recruiter** | `Recruiter` | Recruiters (*náboroví pracovníci*), who run the hiring process | Works the candidates of the job posts they are assigned to and screens new ones (`nová žiadosť`); only reads the posts. |

A user can hold more than one role; their permissions are then the union of the roles' permissions.

**Which posts a role reaches.** Every permission below applies only within the role's reach:

| Role | Reaches |
| ---- | ------- |
| Admin | Every job post and every candidate |
| Hiring manager | The job posts they are the hiring manager of (`hiring_manager_id`), and the candidates on them |
| Recruiter | The job posts they are assigned to (`recruiter_id`), and the candidates on them |

A post outside the caller's reach is answered `404`, as if it did not exist, so its existence is not revealed.

## 2. Job posts

| Action | Admin | Hiring manager | Recruiter |
| ------ | :-----: | :--------------: | :---------: |
| See the list and detail of job posts (every status) | ✅ all | ✅ own | ✅ assigned |
| Create a job post (as a draft or published) | ✅ | ✅ | ❌ |
| Edit a job post, publish a draft | ✅ | ✅ own | ❌ |
| Close a published job post | ✅ | ✅ own | ❌ |
| Reopen a closed job post | ✅ | ✅ own | ❌ |
| Assign or change the recruiter of a job post | ✅ | ✅ own | ❌ |
| Name or change the hiring manager of a job post | ✅ | ❌ | ❌ |

**Rules**

- **Every job post has a hiring manager and a recruiter.** Neither can be left out.
  - A **hiring manager** creating a post is its hiring manager; they name its recruiter.
  - An **administrator** creating a post must name **both** its hiring manager and its recruiter.
- **An administrator can change a post's hiring manager** at any time, like its recruiter. The post then leaves the old hiring manager's reach and enters the new one's.
- **The named staff must hold the role.** The recruiter must have the `Recruiter` role and the hiring manager the `HiringManager` role; the pickers offer only such users.
- **Status moves `draft → published ⇄ closed`.** A published post never returns to a draft (applicants may have seen it); it is closed instead, and reopening publishes it again. See [recruitment.md](../db/modules/recruitment.md#job_post).

## 3. Candidates

A candidate is one application to one job post ([`recruitment.application`](../db/modules/recruitment.md#application)).

| Action | Admin | Hiring manager | Recruiter |
| ------ | :-----: | :--------------: | :---------: |
| See the list and detail of candidates | ✅ all | ✅ own posts | ✅ assigned posts |
| See candidates in `nová žiadosť` | ✅ | ❌ | ✅ |
| See candidates in every other state | ✅ | ✅ | ✅ |
| Create a candidate manually | ✅ | ❌ | ✅ |
| Update a candidate's details | ✅ | ❌ | ✅ |
| Attach a document to a candidate (one CV, one cover letter, up to 3 others) | ✅ | ❌ | ✅ |
| Delete a candidate's document (the client asks the user to confirm first) | ✅ | ❌ | ✅ |
| Replace a candidate's document with a newer file | ✅ | ❌ | ✅ |
| Change a candidate's status | ✅ | ⚠️ from `predvýber` on, see [§4](#4-candidate-status) | ⚠️ only from `nová žiadosť`, see [§4](#4-candidate-status) |
| Reject a candidate (`odmietnutý`) | ✅ | ⚠️ from `predvýber` on | ⚠️ only from `nová žiadosť` |
| See a candidate's status history | ✅ | ✅ own posts | ✅ assigned posts |
| Evaluate a candidate (mark 1–5, recommendation, written evaluation) | ✅ all | ✅ own posts | ✅ assigned posts |
| See a candidate's evaluations and their average | ✅ all | ✅ own posts | ✅ assigned posts |
| Change or delete one's own evaluation | ✅ all | ✅ own posts | ✅ assigned posts |
| Change or delete someone else's evaluation | ❌ | ❌ | ❌ |
| Correct a wrongly recorded status to any other state | ✅ | ❌ | ❌ |

**Rules**

- **The hiring manager never sees `nová žiadosť`.** A new application is first looked at by the recruiter, who either moves it to `predvýber` or rejects it. Only from `predvýber` on is it shown to the hiring manager, in the list, in the detail and in any counts.
- **A manually created candidate starts in `nová žiadosť`**, like a submitted application, and goes through the recruiter's `predvýber` in the same way.
- **The recruiter screens, the hiring manager decides.** The recruiter only moves a new candidate on (`predvýber`) or rejects it; every later move, rejection included, is the hiring manager's (or an administrator's). The hiring manager does not create or update a candidate, nor touch their documents.
- **Whoever sees a candidate sees their status history**: the recruiter on the posts assigned to them, the hiring manager on their own posts (from `predvýber` on), an administrator on every post ([§4](#status-history)).
- **Only an administrator corrects a status** outside the process, when it was recorded wrongly ([§4](#status-correction)).
- **Whoever sees a candidate may evaluate them, once**: an administrator on every post, the recruiter and the hiring manager only on their own posts (the hiring manager from `predvýber` on). Each staff member evaluates a candidate at most once, and only the author changes or deletes it — not even an administrator someone else's. The evaluation is stored with its author's name and role and the time ([`recruitment.application_evaluation`](../db/modules/recruitment.md#application_evaluation)).

## 4. Candidate status

A candidate moves through the states in this order, and can be rejected (`odmietnutý`) from any of them before `prijatý`:

`nová žiadosť → predvýber → pohovor → ponuka → prijatý`

![Candidate status](../diagrams/api/application-status.svg)

Source: [application-status.plantuml](../diagrams/api/application-status.plantuml).

| From | To | Admin | Hiring manager | Recruiter |
| ---- | -- | :---: | :------------: | :-------: |
| — (new) | `nová žiadosť` | ✅ manual create | ❌ | ✅ manual create |
| `nová žiadosť` | `predvýber` | ✅ | ❌ | ✅ |
| `nová žiadosť` | `odmietnutý` | ✅ | ❌ | ✅ |
| `predvýber` | `pohovor` | ✅ | ✅ | ❌ |
| `pohovor` | `ponuka` | ✅ | ✅ | ❌ |
| `ponuka` | `prijatý` | ✅ | ✅ | ❌ |
| `predvýber`, `pohovor` or `ponuka` | `odmietnutý` | ✅ | ✅ | ❌ |

**Rules**

- **The recruiter only screens.** From `nová žiadosť` they move a candidate to `predvýber` or reject it, and nothing
  else: once a candidate is in `predvýber`, the recruiter can no longer move or reject it.
- **The hiring manager takes over from `predvýber`.** They never see `nová žiadosť` ([§3](#3-candidates)), so they
  neither screen nor reject a new candidate; every move after it, and the rejection from any of those states, is
  theirs.
- **`prijatý` and `odmietnutý` are final**: a hired candidate cannot be rejected. No other move (skipping a state, going
  back, leaving `odmietnutý`, "moving" to the state the candidate is already in) is allowed: such a request is `409`.
  A move that exists but is not the caller's (a recruiter moving `predvýber → pohovor`) is `403`.
- **Every move carries the `version` the caller read** ([optimistic locking](../db/conventions.md#optimistic-locking-version)).
- **The rules are one class**, `ApplicationStatusMachine` (Recruitment module, `Domain`): the table above is its
  transition table, and the endpoint only asks it whether the caller, in the roles they hold *on this post*, may make
  the move. Someone who is an administrator moves as `Admin`; otherwise as the post's hiring manager or its recruiter,
  whichever the move belongs to.
- **The client offers what the machine allows.** The candidate detail (`GET /applications/{id}`) carries
  `allowedStatuses`: the next phase and `odmietnutý`, only those the caller's role on this post may make, in process
  order, and empty in a final state or for a recruiter past `nová žiadosť`. `canCorrectStatus` says whether the caller
  may correct the status ([below](#status-correction)). The client shows exactly these and repeats none of the rules.

### Status correction

When a status was recorded wrongly, an administrator corrects it: they set the candidate to **any other state**,
outside the process above, so also back, past a skipped step or out of `prijatý` and `odmietnutý`.

| Action | Admin | Hiring manager | Recruiter |
| ------ | :---: | :------------: | :-------: |
| Correct a candidate's status (`PUT /applications/{id}/status/correction`) | ✅ any → any other | ❌ | ❌ |

- **A correction is a separate action**, not a move of the process: the hiring manager and the recruiter keep using
  `PUT /applications/{id}/status` and its rules, and a correction does not widen them.
- **The only limit is a real change:** correcting to the state the candidate already is in is `409`, as is a stale
  `version`. Anyone but an administrator is `403`.
- **It is recorded in the status history** like a move, as `Admin`, and marked as a correction (`isCorrection`), so a
  reader tells it apart from the process.
- **The rule lives in `ApplicationStatusMachine` too** (`Correct`), next to the moves.

### Status history

Every move is recorded in the candidate's status history
([`recruitment.application_status_history`](../db/modules/recruitment.md#application_status_history)), oldest first:

| What | Example |
| ---- | ------- |
| From which state to which | `predvýber → pohovor` |
| When, date and time | `20. 11. 2026 · 11:30` |
| Who made it: their name | `Peter Kováč` |
| …and the role (*pozícia*) they made it in | `HiringManager` |
| Whether it was an administrator's correction ([above](#status-correction)) | `false` |

The name and the role are stored as they were at the time of the move, so the history does not change when the staff
member is renamed or changes role in Entra. A candidate who has not moved yet has an empty history (*Zatiaľ bez zmien
stavu*).

| Action | Admin | Hiring manager | Recruiter |
| ------ | :---: | :------------: | :-------: |
| Read a candidate's status history (`GET /applications/{id}/status-history`) | ✅ all | ✅ own posts | ✅ assigned posts |

The history has the same reach as the candidate detail: a candidate the caller may not see (another recruiter's or
manager's post, or one in `nová žiadosť` for the hiring manager) answers `404`.

## 5. Staff accounts and pickers

| Action | Admin | Hiring manager | Recruiter |
| ------ | :-----: | :--------------: | :---------: |
| Create a staff account (`POST /staff-users`) | ✅ | ❌ | ❌ |
| List staff accounts and their state (`GET /staff-users/manage`) | ✅ | ❌ | ❌ |
| List recruiters, to assign one to a post (`GET /recruiters`) | ✅ | ✅ | ❌ |
| List hiring managers, to assign one to a post (`GET /hiring-managers`) | ✅ | ❌ | ❌ |

Roles other than `Recruiter` are assigned in the Entra admin center ([iam.md §2.4](iam.md#24-session-management)).

## 6. API policies

The endpoints enforce the role with the `staff-*` policies ([iam.md §2.3](iam.md#23-roles-and-claims)); `Admin` passes every policy. The reach of [§1](#1-roles) (own, assigned, all) is not a policy: the handler filters on it with `JobPostAccess`, built from the caller's token.

| Policy | Admitted roles | Used for |
| ------ | -------------- | -------- |
| `staff` | Recruiter, Hiring manager, Admin | Reading posts and candidates within reach, a candidate's status history and evaluations; evaluating candidates; moving and rejecting candidates, where `ApplicationStatusMachine` decides per move ([§4](#4-candidate-status)) |
| `staff-recruiter` | Recruiter, Admin | Creating and updating candidates, attaching, replacing and deleting their documents |
| `staff-hiring-manager` | Hiring manager, Admin | Creating, editing, closing and reopening posts; the recruiter picker |
| `staff-admin` | Admin | Staff accounts; the hiring-manager picker; correcting a candidate's status |

## 7. Implementation status

The Recruitment module implements the model above; there is no known difference.

| Area | Model | Code |
| ---- | ----- | ---- |
| Candidate status change | [§4](#4-candidate-status) | `PUT /applications/{id}/status` (`ChangeApplicationStatus`), rules in `ApplicationStatusMachine` |
| Candidate status correction | [§4](#status-correction) | `PUT /applications/{id}/status/correction` (`CorrectApplicationStatus`), rule in `ApplicationStatusMachine.Correct` |
| Candidate status history | [§4](#status-history) | `GET /applications/{id}/status-history` (`GetApplicationStatusHistory`) |
| Candidate evaluation | [§3](#3-candidates) | `POST /applications/{id}/evaluations` (`EvaluateApplication`) |
| Candidate evaluations and average | [§3](#3-candidates) | `GET /applications/{id}/evaluations` (`GetApplicationEvaluations`) |
| Changing and deleting one's own evaluation | [§3](#3-candidates) | `PUT` / `DELETE /applications/{id}/evaluations/{evaluationId}` (`UpdateApplicationEvaluation`, `DeleteApplicationEvaluation`) |
| Dashboard: open posts and candidates by status | [§3](#3-candidates) | `GET /dashboard/summary` (`GetDashboardSummary`): reach by `JobPostAccess`, `nová žiadosť` hidden from the hiring manager in the counts |
| Dashboard: open posts with filled places and hires, paged | [§3](#3-candidates) | `GET /dashboard/job-posts` (`ListDashboardJobPosts`): the same reach |

## 8. Open questions

None at present. Settled:

- [x] *May a recruiter move a candidate past `predvýber`?* No: the recruiter only screens `nová žiadosť` (to
  `predvýber` or `odmietnutý`); every later move, rejection included, is the hiring manager's or an administrator's.
