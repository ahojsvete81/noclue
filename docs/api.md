# NoClue API contract (hackathon)

Backend: `src/NoClue.Api` (.NET 10 Minimal API), `http://localhost:5080`, all routes under `/api`.
JSON is camelCase. Entity shapes are in `src/NoClue.Api/Data/Entities.cs` and are returned as-is unless a
view shape is described below. No user accounts: the web app sends the acting person's name as `author` /
`uploadedBy` (persona switcher).

Access gate (`Endpoints/AccessGate.cs`): one shared password in configuration `Access:Password`
(`appsettings.Local.json` locally, app setting `Access__Password` on Azure, never in git). `POST /auth/login
{ password }` sets an auth cookie, `POST /auth/logout` clears it, `GET /auth/me` → `{ enabled, authenticated }`.
With the gate on, every `/api` route except `/auth/*` and `/health` answers 401 without the cookie. Without a
configured password the gate is open in Development and closed elsewhere.

## Ownership (who writes which files)

| Track | Files | Routes |
|---|---|---|
| Integrator | `Program.cs`, `Data/**`, `docs/api.md`, `Seed/sections.json` | `/health`, `/admin/reset` |
| Core API | `Endpoints/**`, `Documents/**`, csproj package references | projects, files, sections, patches, tasks, knowledge base, export |
| Agents | `Agents/**` | `/llm/ping`, analyze, section chat |
| Web | `web/**` | (client) |
| Demo data | `Seed/experts.json`, `Seed/kb-projects.json`, `Seed/kb-documents.json`, `demo/**` | – |

Do not edit files owned by another track. If a shared shape must change, say so in your final report.

## Expert roles (Expert.role ↔ SectionConfig.ownerRole)

`bid_manager`, `solution_architect`, `project_manager`, `security_architect`, `cloud_architect`,
`legal_counsel`, `commercial_controller`, `presales_consultant`, `delivery_lead`.

Skills use dotted ids, e.g. `bid.management`, `analysis.requirements`, `architecture.solution`, `cloud.azure`,
`integration.api`, `security.identity`, `delivery.planning`, `delivery.agile`, `delivery.leadership`,
`delivery.risk`, `presales.references`, `commercial.pricing`, `legal.contracts`, `legal.gdpr`.

## View shapes

```ts
FileSummary   = { id, projectId, sectionId, kind, fileName, contentType, sizeBytes, pageCount, textLength, uploadedBy, createdAt }
ProjectDetail = { project: Project, files: FileSummary[], sections: Section[], tasks: TaskItem[] }
SectionDetail = { section: Section, config: SectionConfig, owner: Expert | null, backups: Expert[],
                  patches: SectionPatch[], messages: ChatMessage[], materials: FileSummary[] }
TaskView      = { task: TaskItem, projectName: string, sectionTitle: string, expertName: string }
ChatResult    = { messages: ChatMessage[], patch: SectionPatch | null }
```

## Core API routes

| Method | Route | Body | Returns / effect |
|---|---|---|---|
| GET | `/projects` | – | `Project[]` newest first |
| POST | `/projects` | `{ name, customer, deadline?, ownerName }` | `Project`. Also creates one `Section` per `SectionConfig` (ordered), items copied from the checklist with state `missing`, status `pending`. |
| GET | `/projects/{id}` | – | `ProjectDetail` (sections ordered by `order`) |
| DELETE | `/projects/{id}` | – | deletes project and everything under it |
| POST | `/projects/{id}/files` | multipart `file`, `uploadedBy` | `FileSummary`; kind `rfp`; text extracted (pdf, docx, xlsx, csv, txt, md; each PDF page or spreadsheet sheet starts with `[page N]`) |
| DELETE | `/projects/{id}/files/{fileId}` | – | 204 |
| GET | `/projects/{id}/events?after={lastId}` | – | `AgentEvent[]` with id > after, ascending, max 200 |
| GET | `/projects/{id}/export.docx` | – | DOCX of the included `document` parts in outline order (all included parts when none is a document) |
| GET | `/projects/{id}/export.pptx` | – | PPTX (16:9) of the included `slides` parts: title slide, divider per part, one slide per `###` block (all included parts when none is slides) |
| GET | `/sections/{id}` | – | `SectionDetail` |
| PUT | `/sections/{id}/content` | `{ content, author }` | manual edit by the expert; `version++`; event |
| POST | `/sections/{id}/files` | multipart `file`, `uploadedBy` | `FileSummary`; kind `material`, `sectionId` set; event |
| POST | `/sections/{id}/items/{key}/approve` | `{ author }` | item state → `approved`; readiness recomputed (`Readiness.Apply`); event |
| POST | `/sections/{id}/questions/{qid}/answer` | `{ answer, author }` | (agents track) question → `answered`, sets `answeredBy`, `answeredAt`, `agentVerdict = pending`. Items and readiness do **not** change: the agent reviews the answer (debounced ~5 s, see *Answer review*) and proposes a change. Closes the person's "Answer N questions in …" task when they have no open questions left in the section. Event. Returns `Section`. |
| POST | `/sections/{id}/assign` | `{ expertId }` | changes `ownerExpertId`; event |
| POST | `/sections/{id}/approve` | `{ author }` | status → `approved`; event |
| POST | `/patches/{id}/accept` | `{ author }` | applies `newContent` (if not null) and `itemUpdates` (by key: state, note, sources); `version++`; readiness recomputed; patch `accepted`; event. For `origin = answers` also one event per item change with its `reason` ("Offer validity → sourced: …"). 409 if `baseVersion != section.version` or status is not `proposed` (e.g. `superseded`). |
| POST | `/patches/{id}/reject` | `{ author }` | patch `rejected`; for `origin = answers` the answers stay recorded (verdict stays `used`); event |
| GET | `/tasks?expertId=` | – | `TaskView[]` (all when expertId missing) |
| POST | `/tasks/{id}/done` | – | task `done` |
| GET/POST | `/kb/experts` | `Expert` | list / create |
| PUT/DELETE | `/kb/experts/{id}` | `Expert` | update / delete |
| GET/POST | `/kb/projects`, PUT/DELETE `/kb/projects/{id}` | `KbProject` | same pattern |
| GET/POST | `/kb/documents`, PUT/DELETE `/kb/documents/{id}` | `KbDocument` | same pattern |
| GET | `/kb/sections` | – | `SectionConfig[]` ordered |
| PUT | `/kb/sections/{key}` | `SectionConfig` | update |

## Agents routes

| Method | Route | Body | Returns / effect |
|---|---|---|---|
| GET | `/llm/ping` | – | `{ ok, model, reply, ms }` |
| POST | `/projects/{id}/analyze` | – | 202 `{ started: true }`. Background run: project `analyzing` → `analyzed` / `failed`. Assigns section owners (expert matcher), drafts every section (items, content, questions), readiness via `Readiness.Apply`, routes questions (playbook contributors, else owner: `assigneeExpertId`, `assigneeReason`) and creates tasks per section and person: owner "Complete <section>", contributors "Answer N questions in <section>". Writes `AgentEvent`s all along. Re-running resets sections and tasks. |
| POST | `/sections/{id}/analyze` | – | 202; re-drafts one section (uses uploaded materials too) |
| POST | `/sections/{id}/review-answers` | – | 202 `{ started: true }`. Reviews the section's pending answers now (no debounce). Manual fallback. |
| POST | `/sections/{id}/chat` | `{ author, message }` | `ChatResult`. The assistant may call `propose_patch`; the patch is stored as `proposed` and never applied without `/patches/{id}/accept`. |

`/projects/{id}/analyze` drafts only sections with `included = true` (the outline) and reuses the RFP brief when it is
newer than the RFP files (and of the current brief version). `/sections/{id}/analyze` returns 400 for a section that is not included.

`Project.rfpBrief` (JSON string) has `requirements[] { id, priority, category, text }` and, separately,
`issues[] { id, kind: issue | risk | other, text }` (entries of the client's issue / risk lists, never requirements),
plus `version` (2). Requirement coverage: the section that holds the compliance matrix (`requirements-response`, else
`solution`) gets one row per brief requirement; missing rows are appended as `[TBD]` rows and a MUST row marked Full
without evidence is marked `[TBD: confirm]`. The result is in an event (`<title> · requirement coverage 38/41 answered
(23/25 MUST) · …`), in that section's `agentNote` (`… · 38/41 requirements answered`) and in the note of its
`coverage` / `requirement-mapping` item.

### Outline (agents track)

Which parts a proposal has. Every standard section type has one `Section` per project (`included` true/false); type
`custom` may occur several times. Excluded sections keep their work. Details: [`.appdoc/outline/`](../.appdoc/outline/README.md).

| Method | Route | Body | Returns / effect |
|---|---|---|---|
| GET | `/projects/{id}/outline` | – | `OutlineView { projectId, status, running, instructions, plan, sections[], types[] }`; each section has `extraChecklist[]` (client-specific items `{ key, text, weight }`, keys `rfp-N` / `user-N`), `outputForm` (`document` · `slides`), `budgetPages?`, `budgetMinutes?`, `contentLength` and `size` (`BudgetCheck { form, pages?, slides?, budgetPages?, budgetMinutes?, maxSlides?, over, message? }`). View-level `pageLimit?`, `documentPages` (estimate of the included document parts), `slideCount`. `status`: `none` (default outline) · `planning` · `proposed` · `confirmed`. `plan.requestedParts[]`: what the RFP asks to be submitted, with the covering `sectionId` or a `note`. Adds a not-included section for every library type the project lacks. |
| POST | `/projects/{id}/outline/propose` | `{ instructions?, author? }` | 202 `{ started }`. Background: RFP brief (reused when fresh) → outline planner → sections included/excluded, ordered, client-facing `title`, `rfpRef`, `outlineReason`, `instructions`; `status = proposed`. Each part also gets client-specific checklist items (what this client explicitly asks to see there); items join the section's checklist at once and readiness is recomputed. A re-proposal keeps the current outline and changes only what instructions or new RFP content require; an item with unchanged text keeps its key and state. Sections edited by a person (`origin = user`) keep their title, instructions and items; sections a person excluded stay excluded. 409 while the analysis runs. |
| PUT | `/projects/{id}/outline` | `{ sections: [{ id?, configKey, title, included, instructions, checklist?, outputForm?, budgetPages?, budgetMinutes? }], confirm?, instructions?, author?, pageLimit? }` | `OutlineView`. The list is the new order; a row without `id` creates a section (`custom` needs `instructions`); standard sections missing from the list are excluded, empty custom ones deleted. Open tasks of excluded sections are closed. `checklist` (texts, `!` prefix = weight 2; omit = unchanged) replaces the client-specific items; unchanged texts keep their key and state, items and readiness update at once. `outputForm`, `budgetPages`, `budgetMinutes`, `pageLimit`: omit = unchanged, `0` = no budget. `confirm: true` → `status = confirmed`. 400 with `message` on invalid input, 409 while an agent works. |

### Answer review (agents track)

After an answer the section shows `agentState`: `queued` ("Waiting a few seconds for more answers…") → `working`
("Reviewing 2 answers from …") → `idle` with `agentNote` = one-line outcome ("Used 1 answer, asked 1 follow-up, change #2
waiting for acceptance"). All pending answers of a section are coalesced into one run; answers arriving during a run
trigger one more run. Drafting also sets `agentState` (`queued` "Waiting to be drafted" → `working` → `idle`).

Per reviewed answer (`SectionQuestion`): `agentVerdict` `used` | `insufficient` | `conflict`, `agentNote` (one sentence for
the user: what the agent did and why), `patchId` (for `used`). For `insufficient` / `conflict` the agent adds a
**follow-up question** right away: `followUpOf` = original question id, same `itemKey`, `assigneeExpertId` = the expert who
answered (by `answeredBy` name, else the original assignee); that person's "Answer N questions in …" task is (re)opened.

Content / item changes come as **one** `SectionPatch` with `origin = answers`, `questionIds` (the used answers),
`baseVersion = section.version`, each `itemUpdates[].reason` filled. Sources cite the answer as
`{ kind: "expert", ref: "expert:<name>", quote: <verbatim part of the answer> }`. An older still-`proposed` `answers` patch
of the section becomes `superseded`. "I don't know" / "no" answers never make an item `sourced`. When an answer affects
another section the trace gets an `info` event "Affects <section title>: <note>".

New fields: `Section.agentState | agentNote | agentUpdatedAt`; `SectionQuestion.answeredBy | answeredAt | agentVerdict |
agentNote | patchId | followUpOf` (plus `assigneeExpertId | assigneeReason` from playbook routing);
`SectionPatch.origin | questionIds`, status `superseded`; `ItemUpdate.reason`.

## Rules every track keeps

- Readiness % comes from `Readiness.Compute` over item states. The model never writes a percentage.
- An item is `sourced` only with a source. RFP quotes must be literal substrings of the RFP text, otherwise it is downgraded to `drafted`.
- The agent proposes, the expert decides: nothing the assistant suggests changes a section until a patch is accepted.
