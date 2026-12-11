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
| Eval | `Eval/**` | `/eval/*` (evaluation loop) |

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
| POST | `/projects` | `{ name, customer, deadline?, ownerName, templateKey? }` | `Project`. Also creates one `Section` per `SectionConfig` (ordered), items copied from the checklist with state `missing`, status `pending`. Without `templateKey` the generic default is included; with it (see `/outline-templates`) the template's parts are included in its order with title, form, instructions, budgets and checklist items (`origin = template`), and `project.templateKey` / `tenderType` are set. 400 for an unknown template. |
| GET | `/projects/{id}` | – | `ProjectDetail` (sections ordered by `order`) |
| DELETE | `/projects/{id}` | – | deletes project and everything under it |
| POST | `/projects/{id}/files` | multipart `file`, `uploadedBy` | `FileSummary`; kind `rfp`; text extracted (pdf, docx, xlsx, csv, txt, md; each PDF page or spreadsheet sheet starts with `[page N]`) |
| DELETE | `/projects/{id}/files/{fileId}` | – | 204 |
| GET | `/projects/{id}/events?after={lastId}` | – | `AgentEvent[]` with id > after, ascending, max 200 |
| GET | `/projects/{id}/export.docx` | – | DOCX of the included `document` parts in outline order (all included parts when none is a document) |
| GET | `/projects/{id}/export.pptx` | – | PPTX (16:9) of the included `slides` parts: title slide, divider per part, one slide per `###` block (all included parts when none is slides) |
| GET | `/sections/{id}` | – | `SectionDetail` |
| PUT | `/sections/{id}/content` | `{ content, author }` | manual edit by the expert; `version++`; revision (`origin = manual`, actor = author); event |
| POST | `/sections/{id}/files` | multipart `file`, `uploadedBy` | `FileSummary`; kind `material`, `sectionId` set; event |
| POST | `/sections/{id}/items/{key}/approve` | `{ author }` | item state → `approved`; readiness recomputed (`Readiness.Apply`); event |
| POST | `/sections/{id}/questions/{qid}/answer` | `{ answer, author }` | (agents track) question → `answered`, sets `answeredBy`, `answeredAt`, `agentVerdict = pending`. Items and readiness do **not** change: the agent reviews the answer (debounced ~5 s, see *Answer review*) and proposes a change. Closes the person's "Answer N questions in …" task when they have no open questions left in the section. Event. Returns `Section`. |
| POST | `/sections/{id}/assign` | `{ expertId }` | changes `ownerExpertId`; event |
| POST | `/sections/{id}/approve` | `{ author }` | status → `approved`; event |
| POST | `/patches/{id}/accept` | `{ author }` | applies `newContent` (if not null) and `itemUpdates` (by key: state, note, sources); `version++`; readiness recomputed; patch `accepted`; revision (`origin = answers` / `assistant` / `improve`, actor `AI`, reason = summary + whose answers / chat / who asked for Improve with AI); event. An accepted `improve` patch starts a background AI score (trigger `accept`, W5). For `origin = answers` also one event per item change with its `reason` ("Offer validity → sourced: …"). 409 if `baseVersion != section.version` or status is not `proposed` (e.g. `superseded`). |
| POST | `/patches/{id}/reject` | `{ author }` | patch `rejected`; for `origin = answers` the answers stay recorded (verdict stays `used`); event |
| POST | `/sections/{id}/visit` | `{ viewer }` | `{ previousVisitAt: string \| null }`; records now as the viewer's last visit (persona name). 400 without `viewer`. |
| GET | `/sections/{id}/changes?since=<ISO>&viewer=` | – | `ChangesView` (shape in [`.appdoc/workspace/README.md`](../.appdoc/workspace/README.md), W1): counts and one-line summaries for AI vs. people, timeline (revisions, answers, accepted / rejected patches, section / item approvals, figure / coverage / grounding check events), paragraph diff between the content at `since` (last revision at or before it) and now with the revision that made each change, `current` attribution per paragraph, `scoreTrend` (every stored AI score of the section `{ at, score }`, oldest first, W5) and `score` timeline events ("AI score 64 → 72 (v5)", why = trigger note) plus an AI summary line "AI score 64 → 72" for the window. Without `since` the viewer's last recorded visit is used; without both, the whole history. 400 for an invalid `since`. |
| GET | `/sections/{id}/revisions` | – | `SectionRevision[]` newest first (`{ id, sectionId, version, content, createdAt, actorKind, actor, origin, reason, patchId, questionIds }`) |
| GET | `/tasks?expertId=` | – | `TaskView[]` (all when expertId missing) |
| POST | `/tasks/{id}/done` | – | task `done` |
| GET/POST | `/kb/experts` | `Expert` | list / create |
| PUT/DELETE | `/kb/experts/{id}` | `Expert` | update / delete |
| GET/POST | `/kb/projects`, PUT/DELETE `/kb/projects/{id}` | `KbProject` | same pattern |
| GET/POST | `/kb/documents`, PUT/DELETE `/kb/documents/{id}` | `KbDocument` | same pattern. `type` includes `winning-section` (a section of a proposal we won) with `sectionKey` (section type key), `language` (`en` · `de` · `cs` · `sk` · `pl`) and `whyWon`; these three fields are null for other types. Winning sections are a pattern for the drafter only, never searched or accepted as a source. |
| GET | `/kb/sections` | – | `SectionConfig[]` ordered |
| PUT | `/kb/sections/{key}` | `SectionConfig` | update |

### Knowledge-base intake

Upload a company document, the reader agent proposes entries, a person approves them. Only approved entries reach the
knowledge base. Entities: `Data/KbIngest.cs`; reader: `Agents/KbReader.cs`; UI: simple mode → Knowledge base.

| Method | Route | Body | Returns |
|---|---|---|---|
| GET | `/kb/sources` | – | `KbSourceView[]` newest first: `{ id, fileName, sizeBytes, pageCount, textLength, uploadedBy, createdAt, status, summary, error, proposed, known, approved, rejected }`. `status`: `reading` · `review` · `done` · `failed` |
| POST | `/kb/sources` | multipart `file`, `uploadedBy` | `KbSourceView`; the text is extracted (pdf, docx, xlsx, csv, md, txt) and reading starts in the background. 400 for an unsupported file or one without text |
| POST | `/kb/sources/text` | `{ title, text, uploadedBy }` | `KbSourceView`; pasted text as a source |
| GET | `/kb/sources/{id}` | – | `{ source, text, suggestions }`; `text` is the extracted document (`[page N]` marks a page start), `suggestions` are `KbSuggestion[]` |
| POST | `/kb/sources/{id}/read` | – | `KbSourceView`; reads the document again. Suggestions nobody decided are replaced, decided ones stay. 409 while it is being read |
| DELETE | `/kb/sources/{id}` | – | 204; removes the upload and its suggestions. Entries already approved stay in the knowledge base |
| POST | `/kb/suggestions/{id}/approve` | `{ author, title?, content?, scope?, asOf?, clearAsOf?, validUntil?, clearValidUntil?, referenceApproved?, area?, topic?, asNew? }` | `KbSuggestion` `approved` with `targetRef`. A fact or text becomes a `KbDocument` (type `fact`, or the suggestion's `docType`), a reference a `KbProject`. When the suggestion matches an existing record (`matchRef`), that record is updated in place, unless `asNew` adds it as a separate record. Optional fields are the reviewer's corrections; `area` / `topic` (facts and texts) file the entry under another checklist area / topic (400 if unknown) |
| POST | `/kb/suggestions/{id}/reject` | `{ author }` | `KbSuggestion` `rejected` |
| POST | `/kb/suggestions/{id}/restore` | – | `KbSuggestion` back to `proposed` (rejected ones only) |
| POST | `/kb/sources/{id}/approve-verified` | `{ author }` | `{ approved }`; approves every open suggestion that has no `warning` and is new to the knowledge base |
| GET | `/kb/overview` | – | `{ areas, toReview }`; per area of the company checklist (`KbAreas`): `{ key, title, hint, priority, count, target, topics: [{ key, label, covered }], entries }` |

`KbSuggestion`: `kind` (`fact` · `text` · `reference`), `area`, `topic`, `title`, `content`, `scope`, `asOf`, `validUntil`,
`quote` (verbatim excerpt of the document), `page`, `warning` (null when the engine found the quote and every number in
the document), `match` (`new` · `same` · `changed`) with `matchRef` and `matchNote`, `status` (`proposed` · `known` ·
`approved` · `rejected`). A suggestion the knowledge base already holds (`same`) starts as `known`.

## Agents routes

| Method | Route | Body | Returns / effect |
|---|---|---|---|
| GET | `/llm/ping` | – | `{ ok, model, reply, ms }` |
| POST | `/projects/{id}/analyze` | – | 202 `{ started: true }`. Background run: project `analyzing` → `analyzed` / `failed`. Assigns section owners (expert matcher), drafts every section (items, content, questions), readiness via `Readiness.Apply`, routes questions (playbook contributors, else owner: `assigneeExpertId`, `assigneeReason`) and creates tasks per section and person: owner "Complete <section>", contributors "Answer N questions in <section>". Writes `AgentEvent`s all along. Re-running resets sections and tasks. At the end every included section with content gets one AI score (W5, trigger `analysis`, `Llm:MaxConcurrency` at a time, summary event with the LLM calls; config `Score:AfterAnalysis=false` skips it); the project is `analyzed` before that, `/analyze` keeps answering "already running" until the scores are stored. |
| POST | `/sections/{id}/analyze` | – | 202; re-drafts one section (uses uploaded materials too) |
| POST | `/sections/{id}/review-answers` | – | 202 `{ started: true }`. Reviews the section's pending answers now (no debounce). Manual fallback. |
| POST | `/sections/{id}/chat` | `{ author, message }` | `ChatResult`. The assistant may call `propose_patch`; the patch is stored as `proposed` and never applied without `/patches/{id}/accept`. Figures in its `newContent` are checked like the drafter's: unsourced ones get one correction round, then `**[TBD: verify source]**` and a note in `summary`; a figure only the chat gives is kept and named in `summary` ("figures only from the chat (author), no document backs them: …"). The same check applies to `answers` patches. |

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
| GET | `/projects/{id}/outline` | – | `OutlineView { projectId, status, running, instructions, plan, sections[], types[], tenderType?, templateKey?, template? }`; `templateKey` = the template the bid manager chose (null = the agent picks it), `template` = the one the current outline starts from `{ key, title, tenderType, builtIn, chosenBy: "bid manager" · "agent" }` (null = generic default); `plan.tenderType`, `plan.tenderTypeReason`, `plan.templateKey`, `plan.templateTitle`, `plan.templateChosenBy` record the classification and the template used; each section has `extraChecklist[]` (client-specific items `{ key, text, weight }`, keys `rfp-N` / `user-N`), `outputForm` (`document` · `slides`), `budgetPages?`, `budgetMinutes?`, `contentLength` and `size` (`BudgetCheck { form, pages?, slides?, budgetPages?, budgetMinutes?, maxSlides?, over, message? }`). View-level `pageLimit?`, `documentPages` (estimate of the included document parts), `slideCount`. `status`: `none` (default outline) · `planning` · `proposed` · `confirmed`. `plan.requestedParts[]`: what the RFP asks to be submitted, with the covering `sectionId` or a `note`. Adds a not-included section for every library type the project lacks. |
| POST | `/projects/{id}/outline/propose` | `{ instructions?, author?, templateKey? }` | 202 `{ started }`. `templateKey`: omit = unchanged, `""` = the agent picks the template for the tender type, a key = start from that template (400 when unknown). Background: RFP brief (reused when fresh) → outline planner (classifies the tender type; precedence RFP structure → bid manager → template → generic default) → sections included/excluded, ordered, client-facing `title`, `rfpRef`, `outlineReason`, `instructions`; `status = proposed`. Each part also gets client-specific checklist items (what this client explicitly asks to see there); items join the section's checklist at once and readiness is recomputed. A re-proposal keeps the current outline and changes only what instructions or new RFP content require; an item with unchanged text keeps its key and state. Sections edited by a person (`origin = user`) keep their title, instructions and items; sections a person excluded stay excluded. 409 while the analysis runs. |
| PUT | `/projects/{id}/outline` | `{ sections: [{ id?, configKey, title, included, instructions, checklist?, outputForm?, budgetPages?, budgetMinutes? }], confirm?, instructions?, author?, pageLimit? }` | `OutlineView`. The list is the new order; a row without `id` creates a section (`custom` needs `instructions`); standard sections missing from the list are excluded, empty custom ones deleted. Open tasks of excluded sections are closed. `checklist` (texts, `!` prefix = weight 2; omit = unchanged) replaces the client-specific items; unchanged texts keep their key and state, items and readiness update at once. `outputForm`, `budgetPages`, `budgetMinutes`, `pageLimit`: omit = unchanged, `0` = no budget. `confirm: true` → `status = confirmed`. 400 with `message` on invalid input, 409 while an agent works. |

Outline templates per tender type (`OutlineTemplate { key, title, tenderType, description, parts[], builtIn, order, sourceProjectId?, createdBy, createdAt }`,
`TemplatePart { type, title, form, instructions?, pages?, minutes?, checklist[] }`, checklist texts with `!` = mandatory). Tender types:
`formal-rfp` · `invitation-workshop` · `rfi` · `framework` · `other`. Built-in templates come from `Seed/templates.json` (updated on startup).

| Method | Route | Body | Returns / effect |
|---|---|---|---|
| GET | `/outline-templates` | – | `OutlineTemplate[]`: built-in first (seed order), then saved ones newest first |
| POST | `/projects/{id}/outline/template` | `{ title, tenderType?, description?, author? }` | `OutlineTemplate` saved from the project's included sections (order, titles, forms, instructions, budgets, client checklist items); key `saved-<slug>`; `tenderType` defaults to the project's. 400 without title or included parts. |
| DELETE | `/outline-templates/{key}` | – | 204; 400 for a built-in template, 404 unknown. Projects that chose it go back to automatic choice; their sections stay. |

### Answer review (agents track)

After an answer the section shows `agentState`: `queued` ("Waiting a few seconds for more answers…") → `working`
("Reviewing 2 answers from …") → `idle` with `agentNote` = one-line outcome ("Used 1 answer, asked 1 follow-up, change #2
waiting for acceptance"). All pending answers of a section are coalesced into one run; answers arriving during a run
trigger one more run. Drafting also sets `agentState` (`queued` "Waiting to be drafted" → `working` → `idle`).

Per reviewed answer (`SectionQuestion`): `agentVerdict` `used` | `insufficient` | `conflict`, `agentNote` (one sentence for
the user: what the agent did and why), `patchId` (for `used`). For `insufficient` / `conflict` (and for the open rest of a
partial `used` answer) the agent adds a
**follow-up question** right away: `followUpOf` = original question id, same `itemKey`, `assigneeExpertId` = the expert who
answered (by `answeredBy` name, else the original assignee); that person's "Answer N questions in …" task is (re)opened.

Content / item changes come as **one** `SectionPatch` with `origin = answers`, `questionIds` (the used answers),
`baseVersion = section.version`, each `itemUpdates[].reason` filled. Sources cite the answer as
`{ kind: "expert", ref: "expert:<name>", quote: <verbatim part of the answer> }`. An older still-`proposed` `answers` patch
of the section becomes `superseded`. "I don't know" / "no" answers never make an item `sourced`. When an answer affects
another section the trace gets an `info` event "Affects <section title>: <note>".

### Closed-form questions (W3)

`SectionQuestion` also carries how the expert answers (old rows read as `text`, 0 points):

```ts
kind: 'text' | 'confirm' | 'choice' | 'number' | 'upload',   // default 'text'
options: string[],               // choice: 2–5 options; [] otherwise
suggestion: string | null,       // AI's proposed answer (confirm: always; choice: one of the options; number: the value)
suggestionSource: SourceRef | null,   // a suggestion with a figure, date or requirement ID has one that contains it
unit: string | null,             // number: "%", "EUR / month", "MD"
points: number                   // impact, engine-computed (0–100); show the top 3 first
```

Engine rules: `confirm` only with a suggestion (else asked as `text`); `choice` needs 2–5 options; a suggestion whose
figure is not in its (verbatim / existing) source is dropped (trace event "question suggestion dropped …"), never
invented. `points` = share of the checklist weight of the item the question closes × (1 + weight of the evaluation
criteria the outline maps to the section / 100) + 10 per MUST requirement of the brief the question names (max 20),
capped at 100. One draft gives at most 5 open questions per section, ordered by points; duplicates (same item, ≥ 60 %
same words) are merged; the rest is listed in the trace and the owner's task ("Missing: …"). Answering is unchanged:
confirm = the suggestion text (a bare "yes" also confirms it), choice = the option (or free text), number = value with
unit, upload = first `POST /sections/{id}/files`, then answer `"uploaded: <file name>"` — the reviewer reads that section
material and may cite it as `material`. Reviewer follow-ups get a closed form as well, the same points rule, and are not
asked when an open question already asks the same; a partial answer is `used` for what it gives with a follow-up for the rest.

New fields: `Section.agentState | agentNote | agentUpdatedAt`; `SectionQuestion.answeredBy | answeredAt | agentVerdict |
agentNote | patchId | followUpOf` (plus `assigneeExpertId | assigneeReason` from playbook routing);
`SectionPatch.origin | questionIds`, status `superseded`; `ItemUpdate.reason`.

### Section workspace: expectations, gates, review (W2), annotations (W6)

Deterministic, no LLM. Shapes and rules: [`.appdoc/workspace/`](../.appdoc/workspace/README.md) (`ExpectationsView`, `Expectation`, `Gate`, `CriterionView`, `SectionReviewView`).

| Method | Route | Body | Returns / effect |
|---|---|---|---|
| GET | `/sections/{id}/expectations` | – | `ExpectationsView { sectionId, expectations[], gates[], criteria[] }`. Expectations: the bid manager's instructions (`instr`), the evaluation criteria the outline maps to the section (`crit:C1`), the checklist items (playbook and client `rfp-N` / `user-N`), and for the section that holds the compliance matrix one per brief requirement (`req:FR-07`). `points` sum to 100 per section; `state` `done` · `partial` · `missing` · `decision`; `action` `answer` (+ `questionId`) · `upload` · `kb` · `decide` · `ai` · null; `paragraph` = index of the paragraph (blank-line split, a table or list is one) holding the evidence quote or requirement ID. Gates `must` (blocking for the matrix holder), `figures` (blocking), `tbd`, `length` (blocking when over budget), `decisions`. Criteria carry `expertScore` / `expertComment` from the review and `aiScore` (the judge's 0–5, null when it found the criterion not applicable to this part or no score exists), `aiRationale`, `aiLosingPoints` from the latest stored AI score (W5; stale scores included, see `GET /score`). Decisions of the last finished Improve with AI round are expectations `ai-decision:N` (origin `ai`, state `decision`, action `decide`, weight 1) until the section is approved. 404 unknown section. |
| GET | `/sections/{id}/annotations` | – | W6, deterministic: `AnnotationsView { sectionId, version, paragraphs[], ghosts[], summary }` for the annotated section editor (shapes and rules in [`.appdoc/workspace/`](../.appdoc/workspace/README.md), "W6"). Per paragraph (shared paragraph rule) `{ index, heading, kind, text, state: ok · partial · problem · changed, reasons[], spans[], expectationKeys[], proposal }`; spans `{ id, start, end (UTF-16 offsets into text), kind: tbd · unsourced · requirement · finding · changed, label, severity: ok · warn · error · ai · info, detail, questionId, expectationKey, findingIndex }` from `[TBD …]` markers, figures marked `[TBD: verify source]`, requirement IDs with their matrix row state, the latest AI score's finding quotes; `problem` = blocking (unsourced figure, missing MUST row), `changed` = a proposed patch on the current version changes / removes it. Ghosts `{ key, afterParagraph (-1 = top), heading, kind: missing · confirm · decision · proposed, text, detail, origin, points, expectationKey, action, questionId, patchId }` for open expectations without a paragraph and paragraphs a proposal would add. `summary { pointsDone, pointsPartial, pointsOpen, byOrigin[], gates[], blocking, paragraphs{ok,partial,problem,changed}, ghosts, placeholders, unsourcedFigures, findingsTotal, findingsAnchored, lastChange, activity { state: idle · drafting · queued · working · scoring · improving, note, since } }`. 404 unknown section. |
| GET | `/sections/{id}/review` | – | `SectionReviewView { sectionId, author, scores[{ criterionId, score, comment }], verdict, comment, overriddenGates[], updatedAt }` or `null` |
| PUT | `/sections/{id}/review` | `{ author, scores?: [{ criterionId, score (1–5, null clears), comment? }], verdict?: approve · return, comment?, override? }` | `SectionReviewView`. Scores merge by criterion (400 for an unknown criterion of the section or a score outside 1–5). `approve` → section `approved` when no blocking gate fails; otherwise 409 `{ message, gates }` (all gates; nothing saved) unless `override: true` with a `comment` (failing gate keys recorded in `overriddenGates`). `return` → section `needs_expert` (kept while drafting), `overriddenGates` cleared. Events for scores, approval (with overridden gates), return and comments. `POST /sections/{id}/approve` is unchanged. |

### Section workspace: AI score and Improve with AI (W5)

The client-criteria judge (`SectionJudge`, DR-06) per section, stored; shapes in [`web/src/api/score.ts`](../web/src/api/score.ts), rules in [`.appdoc/workspace/`](../.appdoc/workspace/README.md) ("W5 as built"). "Busy" (409) = a score / improve round runs on the section, the project analysis runs, or the section's agent state is `working` / `queued` (younger than 15 min).

| Method | Route | Body | Returns / effect |
|---|---|---|---|
| GET | `/sections/{id}/score` | – | `{ sectionId, sectionVersion, running, stale, latest: SectionScore \| null, history[{ id, version, at, overall, trigger, note }] }`. `SectionScore { id, sectionId, version, createdAt, overall (0–100 \| null), trigger: analysis · manual · improve · accept, note, perCriterion[{ criterionId, criterion, weightPct, applicable, score 0–5, rationale, whereWeLosePoints[] }], findings[{ text, kind: style · missing-fact · decision · compliance, quote }] }`. `stale` = the section has a newer version than `latest`. 404 unknown section. |
| POST | `/sections/{id}/score` | `{ author? }` | 202 `{ started: true }`; judges the current content in the background (1 LLM call, sometimes 2), stores a score (trigger `manual`), event "AI score 64 → 72 (v5, requested by …)". 400 without content, 409 when busy. |
| POST | `/sections/{id}/improve` | `{ author }` | 202 `{ started: true, roundId }`: background round — score (a fresh stored score is reused), then one agent run triages the findings: ONE proposed patch (`origin = improve`, summary lists every fix with its finding number) checked like the assistant's (figure check, `[TBD]` placeholders only removed with a cited source, compliance rows kept, length budget, no truncation); at most 3 closed-form questions (`QuestionForms`) to the section owner, one fact each, never one already asked, max 5 open; decisions → events for the bid manager + `ai-decision:N` expectations. 200 `{ started: false, stopped: true, message, openPoints[] }` when the stop rule fires on a fresh score (the last two finished rounds gained < 3 points: "AI cannot improve this much further — open points for the expert: …"; no LLM call). 400 not included / no content; 409 when busy or when the last round's `improve` patch is still `proposed` (`{ message, patchId }`). |
| GET | `/sections/{id}/improve` | – | `ImproveRound[]` newest first (max 10): `{ id, sectionId, author, createdAt, finishedAt, status: running · done · stopped · failed, scoreId, scoreBefore, scoreAfter (after the patch was accepted and re-scored), patchId, outcomes[{ finding, kind, text, outcome: fixed · question · decision · skipped, what }], questionIds[], decisions[], message, openPoints[], llmCalls, tokensIn, tokensOut }` |

## Evaluation loop

Measures the drafting flow on cases with a hidden truth (`.appdoc/drafting/README.md`, "Evaluation loop"; case format
`.appdoc/drafting/eval/README.md`). Cases are read from `<Eval:Dir>/cases/<id>/case.json`, reports written to
`<Eval:Dir>/runs/<id>/` (`Eval:Dir` / env `Eval__Dir`, default `<content root>/../../data/eval`, gitignored).

| Method | Route | Body | Returns / effect |
|---|---|---|---|
| GET | `/eval/cases` | – | `{ dir, errors[], cases: [{ id, name, description, files, truth, expected, traps, requestedParts, error }] }` (`error` when a tender file is missing) |
| POST | `/eval/runs` | `{ cases?: string[], parallel?: bool }` | 202 `EvalRunLine`. Background, one run at a time (400 with `message` while one runs, for unknown cases or missing files). Per case: project `[eval <run id>] …` with the tender files → outline proposed and confirmed → analysis → `Eval:Rounds` rounds of simulated expert answers (from the truth only, "unknown" otherwise) → answer review → proposed `answers` patch accepted → scores and LLM judge. Eval projects stay in the database. |
| GET | `/eval/runs` | – | `EvalRunLine[]` newest first: `{ id, status, startedAt, finishedAt, model, rounds, cases: [{ caseId, status, stage, projectId, truthPct, contradicted, unsourcedFigures, flaggedFigures, tbdLeft, questions, unknown, judgePct, outlinePct, unrequestedOfSize, traps ("3/5"), readinessAfterAnalysis, readinessFinal, durationS, llmCalls, error }] }` |
| GET | `/eval/runs/{id}` | – | full `EvalRunReport` (= `runs/<id>/report.json`): per case `llm`, `outline`, `afterAnalysis` / `final` snapshots, `rounds[]`, `questions`, `truth` (per fact verdict and whether the expert gave it), `traps[]`, `judge` (`scorePct` 0–100; `criteria[]` per criterion: mean 0–5 over the parts that contribute, part count, weakest part; `sections[]` = `SectionScore` per part: `overall`, `perCriterion[] { criterionId, criterion, weightPct, applicable, score 0–5, rationale, whereWeLosePoints[] }`, `findings[] { text, kind: style · missing-fact · decision · compliance, quote? }`; from `Agents/SectionJudge`), `warnings[]` |
| POST | `/eval/runs/{id}/rescore` | – | 202 `EvalRunLine`. Re-computes the scores of a finished run from its projects (snapshot, outline, truth and traps, criteria judge) without a new analysis or new answers; 400 while a run is active. |
| GET | `/eval/runs/{id}/summary` | – | `text/markdown` summary (= `runs/<id>/summary.md`) |

## Rules every track keeps

- Readiness % comes from `Readiness.Compute` over item states. The model never writes a percentage.
- An item is `sourced` only with a source. RFP quotes must be literal substrings of the RFP text, otherwise it is downgraded to `drafted`.
- The agent proposes, the expert decides: nothing the assistant suggests changes a section until a patch is accepted.
- Every change of `Section.content` / `version` writes a `SectionRevision` through `SectionHistory.Record` (drafts and
  accepted patches: actor `AI`; manual edits: the person). Who accepted a patch is `patch.decidedBy`, shown as its own
  change event.
