# NoCLUE: architecture proposal for the hackathon

> Discussion material for the architecture session.
> Status: draft v0.1 (2026-11-04). Everything here is open for debate.

## 1. The idea in one paragraph

NoCLUE is a small demo product for **designing and running process pipelines**.

- A user describes in plain language what they want to happen, and connects the data sources the process may **read** from or **write** to.
- An AI designer turns the description into a **process pipeline**: a short, versioned graph of steps.
- Each step has one of three kinds:
  - **user**: a person provides input or makes a decision;
  - **agent**: an LLM does one narrow piece of judgement work;
  - **deterministic**: a sub-pipeline of data tools, built by AI at design time and then frozen, so it always computes the same result from the same input.
- A run ends in an **output**: a report, an export, or a projection that writes into another system.

The hackathon challenge pins the shape: **6 steps, made of 2 user steps, 2 agentic steps and 2 deterministic steps.**

## 2. Where this comes from

NoCLUE does not start from zero. Two in-house projects already solved half of the problem each.

| | ANA / EVA (`C:\_git\ANA`) | Karel5 (`C:\_git\Karel5`) |
|---|---|---|
| What it is | HRIS with "EVA", an autonomous payroll-accountant agent | A normalization tool: an agent builds deterministic data pipelines |
| Strong part for NoCLUE | **Process orchestration.** JSON process definitions, step kinds (`system / eva / clovek / externi / kontrola`), an idempotent advance engine, blockers, approvals, human-in-the-loop | **Deterministic data plane.** Self-describing tools, pipeline-as-JSON, `Frame` with cell-level lineage, expectations, gates, an LLM builder loop |
| Key classes | `PipelineDefinice`, `KrokDefinice`, `PipelineMotor.PosunAsync`, `IKrokVykonavatel`, `KrokVysledek`, `PipelinePrekazka`, `AkceKatalog`, `ProfilBehu` | `ITool`, `Tool<TParameters>`, `ToolCatalogue`, `PipelineDefinition`, `PipelineRunner`, `Frame`/`Origin`, `Expectations`, `Gates`, `KarelLoop` |
| Gap | Process definitions are hand-written by developers, so there is no user-authored design | Pipelines are purely deterministic, with no user or agent steps inside |

**NoCLUE = EVA's process engine + Karel5's data engine + an AI designer that lets a user author both.**

That is the gap neither project fills today.

## 3. Principles

These are lessons both projects already paid for. We keep them.

1. **The model plans, the engine computes.** An LLM never produces a number that ends up in an output. Numbers come from deterministic steps. (Karel5, decision D6)
2. **A step is done when a check over data says so,** never when the model says so. (EVA invariant)
3. **The process is data.** Process and sub-pipeline definitions are versioned JSON. A running instance stays pinned to the version it started with.
4. **Agentic steps are narrow.** Each one gets a single instruction, an allowlist of tools, an output schema, a budget and a verification. Free-form agents are expensive: EVA's pilot onboarding took 8 runs and 2.8M tokens.
5. **Irreversible effects need a person.** Every write to an external system goes through *preview, then confirm, then execute*, with undo where possible.
6. **Words from the model, numbers from the engine.** Agent-written narrative refers to values by binding (`{{steps.payout.dept_summary.total}}`) and never types a value itself.
7. **Ask, don't guess.** When an agent lacks data it raises a blocker addressed to a person rather than inventing an answer.

## 4. The three step kinds

| | User step | Agent step | Deterministic step |
|---|---|---|---|
| Who decides | A person | An LLM, inside a narrow contract | Code: a frozen sub-pipeline |
| Typical work | Pick scope, upload a file, approve or adjust items, give a comment | Classify, explain, spot anomalies, extract from text, write narrative | Read, clean, join, aggregate, compute, validate |
| Defined by | Form schema (JSON Schema), assignee, deadline | Instruction, tool allowlist, output schema, budget, grounding rule | Sub-pipeline reference (`key` + `version`) and input/output frame mapping |
| Same input, same output? | No | No (but the output is recorded and replayable) | **Yes** |
| Cost per run | Human time | Tokens and latency | Milliseconds |
| Verified by | Form validation | Output schema, citations that resolve to real rows, deterministic rules | Expectations, gates, output schema |
| When it fails | Waits, reminds, escalates | Retries within budget, then a blocker for a person | Fails loudly with an explained message, or quarantines rows |
| Origin | EVA `clovek` | EVA `eva` and `ProfilBehu` | Karel5 pipeline, EVA "Datové úlohy" |

## 5. Demo scenario: monthly overtime review

We need one concrete story for the demo. It fits the 2 + 2 + 2 rule naturally, alternates the kinds, and uses the domain the team knows.

> *"Every month I want to check overtime from the attendance export, have someone look at the unusual cases, let the manager decide, and get a payout list for payroll plus a short summary for management."*

| # | Step | Kind | Does | Produces |
|---|---|---|---|---|
| 1 | `scope` | user | Picks the month and uploads the attendance CSV | `month`, attendance file |
| 2 | `overtime` | deterministic | Sub-pipeline: parse times, compute hours, join contracts, weekly overtime, monthly totals, legal-limit flags | Frame `overtime_by_employee` |
| 3 | `anomalies` | agent | Reviews the overtime table and classifies unusual cases (data error / expected peak / needs decision), citing rows | `findings[]` with evidence |
| 4 | `decision` | user | The manager approves, reduces or rejects each finding, with a comment | `decisions[]` |
| 5 | `payout` | deterministic | Sub-pipeline: apply decisions, compute the 25 % premium, department totals | Frames `payout_lines`, `dept_summary` |
| 6 | `summary` | agent | Writes the management summary; every number is a binding to step 5 | Report narrative |

**Outputs:**
- an HTML report (step 6 narrative plus step 5 tables);
- a CSV export of `payout_lines`;
- a **projection** of payout lines into a mock payroll-input table, with preview, confirm and undo.

**Domain detail used by the deterministic steps**, kept as knowledge entries with a citation:
- Czech Labour Code §93: ordered overtime at most 8 h per week on average and 150 h per calendar year.
- §114: an overtime premium of at least 25 % of average earnings.

The demo uses **synthetic data only**.

Example definitions:
- process: [examples/overtime-review.process.json](examples/overtime-review.process.json)
- deterministic sub-pipeline for step 2: [examples/overtime-calc.pipeline.json](examples/overtime-calc.pipeline.json)

### Alternative scenarios

These use the same engine with a different story, in case the jury prefers a non-HR domain.

- **Supplier invoice check.**
  1. User uploads invoices.
  2. Deterministic: match against orders.
  3. Agent: explain mismatches.
  4. User: decides.
  5. Deterministic: posting lines.
  6. Agent: writes the vendor email draft.
- **Customer feedback triage.**
  1. User picks a period.
  2. Deterministic: deduplicate and aggregate.
  3. Agent: classify themes.
  4. User: confirms the themes.
  5. Deterministic: compute trends.
  6. Agent: writes the product brief.

## 6. Design time vs run time

The most important split in the architecture. Most of the AI work happens **once, at design time**. Runs are cheap and predictable.

```mermaid
flowchart LR
  subgraph DT[Design time: once per version]
    I[Intent + data sources] --> D[Designer agent:<br/>drafts 6-step process]
    D --> G1{Process gates}
    G1 -->|fail: explained| D
    G1 --> E[Step elaboration]
    E --> EU[User steps:<br/>form schemas]
    E --> EA[Agent steps:<br/>instruction, tools, schema]
    E --> ED[Deterministic steps:<br/>Builder agent builds<br/>sub-pipeline on samples]
    ED --> G2{Pipeline gates}
    G2 -->|fail| ED
    EU & EA & G2 --> DR[Dry run on samples<br/>with simulated answers]
    DR --> F[Freeze + release v1]
  end
  subgraph RT[Run time: every run]
    T[Trigger] --> N[Instance pinned to v1]
    N --> A[advance]
    A --> S1[user] & S2[agent] & S3[deterministic]
    S1 & S2 & S3 --> A
    A --> O[Outputs]
  end
  F --> T
```

### Design-time stages

1. **Intent capture.** A chat plus a source picker. The user connects sources and marks each one as read or write and as static (reference data) or dynamic (new for every run), a distinction taken from Karel5's `mode`. Sample files are attached.
2. **Process drafting.** The Designer agent proposes the step skeleton: ids, kinds, titles, the reason for each step, dependencies and input bindings.
   - Process gates check: it is a DAG, the challenge mix is satisfied (2 user / 2 agent / 2 deterministic), every binding resolves, writes happen only through projections, and every agent step has an output schema.
   - Failures come back as explained messages, the way Karel5's tool errors do.
3. **Step elaboration.**
   - *User step:* generate a JSON Schema form and a UI hint (form, review table, upload).
   - *Agent step:* instruction, tool allowlist, output schema, budget, verification rules.
   - *Deterministic step:* the **Builder agent** (a port of `KarelLoop`) builds a sub-pipeline on the sample files using the tool catalogue, predicts rows, runs, verifies and passes the gates. This is the expensive part, and it is **done once**.
4. **Dry run.** The whole process is run on the samples. User steps are answered by simulated answers (generated or recorded), and agent outputs are recorded. Every step is shown on the canvas with its data.
5. **Freeze and release.** The process and its sub-pipelines become immutable versions.

### Run-time loop

The orchestrator is a single **idempotent `advance(instance)` function**, the same pattern as EVA's `PipelineMotor.PosunAsync`. Every event calls it:
- a trigger;
- a submitted form;
- an agent run finishing;
- a sub-pipeline finishing;
- a watchdog.

On each call it walks the steps in topological order and starts every step whose dependencies are done. It needs no long-running workflow process.

```mermaid
stateDiagram-v2
  [*] --> blocked
  blocked --> ready: dependencies done
  ready --> skipped: relevance = false
  ready --> running
  running --> waiting_for_user: user step / agent asks
  waiting_for_user --> running: answer arrives
  running --> verifying
  verifying --> done: check over data passes
  verifying --> failed: retries exhausted
  failed --> running: person resolves blocker
  done --> invalidated: upstream input changed
  invalidated --> ready
```

## 7. Component architecture

```mermaid
flowchart TB
  subgraph UI[NoCLUE Studio - React]
    CH[Intent chat]
    CV[Process canvas<br/>xyflow]
    IN[Step inspector]
    RV[Run view + lineage]
    BX[Inbox: my tasks]
  end
  subgraph API[NoCLUE API - .NET minimal API + SSE]
    DS[Designer service]
    BL[Builder service<br/>KarelLoop port]
    OR[Orchestrator<br/>advance + state machine]
    subgraph EX[Step executors]
      XU[UserStepExecutor]
      XA[AgentStepExecutor]
      XD[DeterministicStepExecutor]
    end
    OUT[Output layer:<br/>renderers + projections]
  end
  subgraph CORE[Reused libraries]
    ENG[Karel5.Engine<br/>Tools, Frame, PipelineRunner, Gates]
    LLM[LLM layer<br/>IChatClient, provider-agnostic]
  end
  subgraph REG[Registries]
    CON[Connectors]
    TC[Tool catalogue]
    PD[Process definitions<br/>versioned]
    SP[Sub-pipelines<br/>versioned]
  end
  ST[(Store: instances, step attempts,<br/>append-only events, frames)]
  UI <--> API
  DS --> LLM
  BL --> LLM
  BL --> ENG
  XA --> LLM
  XD --> ENG
  OR --> EX
  OR --> ST
  OUT --> CON
  DS & BL --> REG
  OR --> REG
```

| Component | Responsibility | Borrowed from |
|---|---|---|
| Designer service | Turns intent and sources into a process draft; applies change patches; runs process gates | New, using the `KarelChange` patch pattern |
| Builder service | Builds and repairs deterministic sub-pipelines on samples | Karel5 `KarelLoop`, `IKarelWorld`, `KarelTools` |
| Orchestrator | `advance()`, step state machine, blockers, retries, invalidation | EVA `PipelineMotor`, `PipelinePrekazka`, `KrokVysledek` |
| UserStepExecutor | Creates an inbox task from a form schema and validates the answer | EVA `clovek` steps and the "Co po vás chci" queue |
| AgentStepExecutor | Runs one narrow agent with allowlisted, read-only tools over the step's input frames, validates output and citations | EVA `EvaVykonavatel` + `ProfilBehu`, `GroundingAudit` |
| DeterministicStepExecutor | Runs the pinned sub-pipeline in `PipelineRunner`, maps frames in and out, applies gates | Karel5 `PipelineRunner`, `PipelineGates` |
| Output layer | Report renderer, exports, projections (preview, confirm, undo) | EVA P7 contracts `IModulProjekce`, `IModulVystup`, `IModulVraceni` |
| Connectors | Read and write adapters with a declared direction and trust | Karel5 `SourceDefinition` / `SourceBinding`, EVA `IModulDatovyZdroj` |
| Store | Definitions, instances, append-only attempts and events | EVA `PipelineInstance`, `PipelineKrokBeh`, `PipelineUdalost` |

## 8. Process definition format (draft)

The format uses English field names, modelled on EVA's `KrokDefinice` with Karel5's style.

```jsonc
{
  "key": "overtime-review",
  "version": 1,
  "name": "Monthly overtime review",
  "intent": "Every month I want to check overtime ...",
  "sources": [ { "id": "attendance", "kind": "csv", "direction": "read", "mode": "dynamic" } ],
  "steps": [
    {
      "id": "anomalies",
      "kind": "agent",                       // user | agent | deterministic
      "title": "Classify unusual overtime",
      "why": "Somebody must look at outliers before the manager decides.",
      "dependsOn": ["overtime"],
      "inputs": { "table": "$steps.overtime.frames.overtime_by_employee" },
      "agent": {
        "instruction": "Classify each employee with flags ...",
        "tools": ["inspect_data", "read_rows", "knowledge_search"],
        "outputSchema": { "$ref": "#/schemas/findings" },
        "grounding": "every finding cites at least one row of the input table",
        "budget": { "maxTurns": 12, "maxTokens": 150000, "timeoutSec": 120 }
      },
      "verify": [ "schema", "citations-resolve", "every flagged employee classified" ],
      "maxAttempts": 2
    }
  ],
  "outputs": [ { "kind": "report", "from": ["summary", "payout"] } ]
}
```

The binding language is a small `$path` lookup taken from EVA's `PipelineVazby`:
- `$context.month`
- `$steps.<id>.output.<field>`
- `$steps.<id>.frames.<name>`

It also allows `==` / `!=` predicates for `relevance`.

## 9. Outputs and projections

This part deserves its own discussion. Outputs differ in how reversible they are, how much a person must confirm, and how much effort they take to build.

| Output | Example | Deterministic content | Reversible | Needs a person to confirm | Hackathon effort | Recommendation |
|---|---|---|---|---|---|---|
| **Report** (HTML / PDF) | Monthly overtime summary | Numbers yes, narrative bound | Yes (it is a document) | No | Low | **MVP** |
| **Table export** (CSV / XLSX) | `payout_lines.csv` | Yes | Yes | No | Low | **MVP** |
| **Projection to a system of record** | Write payout lines into payroll inputs | Yes | With undo | **Yes**: preview, confirm, execute | Medium | **MVP, to a mock target** |
| Interactive dashboard | Overtime by department, drill-down | Yes | Yes | No | Medium | Stretch |
| Notification / message | Email or Teams to the manager with a link | Template + bound values | **No** (it is sent) | Yes | Low–medium | Stretch |
| Dataset for another process | `overtime_by_employee` feeds a "yearly limit" process | Yes | Yes | No | Medium | Stretch: process chaining |
| Knowledge update | Agent proposes a new rule or code-list entry | Proposal only | Yes | Yes (accept or reject) | Medium | Later |
| API / webhook | POST results to an external endpoint | Yes | No | Yes | Low | Later |

### Projection contract

Taken from EVA's P7 contracts.

```text
Preview(run, target)  -> rows before/after, warnings, fingerprint      (pure, no side effects)
Execute(previewId)    -> only after a person confirms; idempotent by previewId;
                         rejected as "stale" if the target changed since the preview
Undo(executionId)     -> where the target supports it
```

### Report composition

**Numbers from the engine, words from the model.**
- The agent writes the narrative with placeholders, for example `Overtime reached {{payout.dept_summary[dept='Logistics'].hours}} hours`.
- The renderer fills the values from the frames.
- A grounding check rejects any digit the model typed outside a binding.
- Every number in the report links back through lineage to the source cell (Karel5 `Origin`).

## 10. Making it more interesting

The challenge alone is a workflow engine. These ideas make the demo memorable. Pick one or two.

1. **Graduation: an agentic step becomes deterministic.**
   - After several runs, NoCLUE notices that an agent step's decisions follow a stable pattern.
   - It proposes a deterministic sub-pipeline that reproduces them, measured as agreement with past runs, for example "reproduces 47 of 50 past classifications".
   - The user can swap the step kind. Cost per run drops visibly.
   - This is the story: *agents explore, the engine crystallizes.*
2. **Explain any number.** Click a number in the report and follow its lineage back through the steps to the original cell in the uploaded file (`attendance.csv!row 214`). Karel5's `Origin` already provides this.
3. **What-if replay.** Re-run the process with different user answers (for example, the manager rejects one more finding) while reusing the recorded agent outputs. The result is instant, costs nothing and is reproducible.
4. **Kind trade-off meter.** The canvas shows, for every step, its kind, expected cost, latency and determinism. The designer can try changing a step's kind and see the effect before committing.
5. **Self-repairing deterministic steps.** When a new file breaks a sub-pipeline (a new column name, a new date format), the Builder proposes a patch. The patch is proven on the samples and the failing file, and a person accepts it. This follows Karel5's adaptive-pipeline design: *AI repairs the pipeline, never the data.*

## 11. Technical options

| Option | Description | Pros | Cons |
|---|---|---|---|
| **A: .NET, reuse Karel5.Engine** (recommended) | New NoCLUE API + orchestrator in .NET 10; reference `Karel5.Engine` as a library; React + xyflow UI based on the Karel5 web app | Proven tools, lineage, gates, builder loop; UI pieces exist; the team knows the stack | Tied to the Karel5 engine API; .NET-only tools |
| B: Reuse ANA `Hris.Data` / EVA directly | Build NoCLUE inside ANA | Most features already exist | HRIS-coupled (tenants, Czech domain, modules); too heavy for a demo |
| C: Greenfield in Python (e.g. LangGraph + pandas/DuckDB) | New stack | Large ecosystem, fast notebooks | Rebuild tools, lineage, gates; high risk in hackathon time |

### Stack for option A

| Layer | Choice |
|---|---|
| Backend | .NET 10 minimal API, SSE for live updates |
| Data engine | `Karel5.Engine` (Tools, Frame, PipelineRunner, Expectations, Gates) |
| LLM | `Microsoft.Extensions.AI` `IChatClient`. The provider is configurable, since both projects already switch between models |
| Store | SQLite or in-memory for the demo: definitions, instances, append-only events |
| UI | React 19 + TypeScript + Vite, `@xyflow/react` canvas, JSON Schema forms |
| Tests | Recorded LLM sessions replayed deterministically (`KarelRecording`), with the synthetic overtime case as a golden test |

## 12. Hackathon scope

**MVP (must work in the demo):**
- intent chat that produces a 6-step draft passing the process gates;
- a canvas showing the kinds;
- a step inspector for each kind;
- the Builder producing at least one deterministic sub-pipeline live (the other may be pre-built);
- a run with an inbox for both user steps;
- both agent steps working, with schema and citation verification;
- an HTML report with bound numbers, a CSV export, and a projection with preview and confirm to a mock target;
- an event log / run timeline.

**Stretch:** graduation (idea 1), explain-any-number (idea 2), what-if replay (idea 3), notifications, process chaining.

**Out of scope:** auth and tenants, a real payroll write, scheduling beyond a manual trigger, scale.

### Team split (5 people)

| Track | Owner | First deliverable |
|---|---|---|
| Orchestrator + store + API | 1 | `advance()` running the example JSON with stubbed executors |
| Designer agent + process gates | 1 | Intent → valid 6-step JSON |
| Builder integration (Karel5) + deterministic executor | 1 | Step 2 sub-pipeline built and run from the samples |
| Agent step executor + output layer | 1 | Steps 3 and 6 with verification; report renderer |
| Studio UI | 1 | Canvas, inspector, inbox, run view |

The integration contract on day 1 is the **process definition JSON** and the **step executor interface**. When both are agreed, all five tracks can work in parallel.

```csharp
interface IStepExecutor
{
    StepKind Kind { get; }
    Task<StepOutcome> ExecuteAsync(StepContext ctx, CancellationToken ct);
}
// StepOutcome = Done(output) | WaitingForUser(taskId) | Running(runId)
//             | Rejected(findings) | Technical(error) | Blocked(blocker)
```

## 13. Risks

| Risk | Mitigation |
|---|---|
| The Designer produces invalid or odd processes | JSON schema + process gates with explained errors + patch-based editing; offer a template gallery as a fallback |
| The Builder is slow or expensive live on stage | Pre-build one sub-pipeline; record sessions; show the live build on the smaller sub-pipeline |
| Agent output is ungrounded | Output schema + citations that must resolve to rows + a ban on digits outside bindings |
| Prompt injection through data (for example a comment field in the CSV) | Data is passed as data, tools are read-only, writes only through confirmed projections |
| LLM rate limits during the demo (EVA hit 429s with parallel runs) | A per-pass budget (`PipelineRozpocetModelu` pattern), sequential agent steps, a replay fallback |
| Personal data | Synthetic data only; no real HR exports |
| Scope creep | MVP list above; ideas 1–3 only after the MVP runs end to end |

## 14. Questions for the architecture discussion

1. **Reuse boundary.** Do we reference `Karel5.Engine` as-is, fork it, or extract a shared package that ANA's `Hris.Data` also uses? (`Hris.Data` is already a port of it.)
2. **Process model.** Is a DAG with `dependsOn` + `relevance` enough, or do we need explicit branching or loops (for example "repeat step 3 until the manager is satisfied")?
3. **Granularity of agent steps.** One agent step = one tool-calling run with a budget? Or can an agent step contain several sub-steps?
4. **User steps.** Are JSON Schema forms enough, or do we need special widgets (a review table with per-row decisions, a file upload, approval with four-eyes)?
5. **Where do agent outputs live?** As JSON on the step attempt, or as frames, so deterministic steps can consume them directly?
6. **Determinism of the whole run.** Do we promise replayability (recorded agent outputs + frozen sub-pipelines = identical rerun)? That enables what-if replay and tests.
7. **Projection safety.** Is preview / confirm / undo the right default for all writes? Which targets for the demo (SQLite table, Excel file, mock REST)?
8. **Connector model.** Should one connector abstraction cover both read and write, or should sources and sinks stay separate types as in Karel5 and EVA?
9. **Graduation (idea 1).** Is it worth building in the hackathon? It is the most distinctive story, but it needs run history.
10. **LLM provider.** Which models do we use at design time (builder, designer) and at run time (agent steps), and do we need a fallback model for the demo?
11. **UI.** Do we build on the Karel5 web app (xyflow canvas, grids) or start a lean new Studio?

## Appendix: reference map

| Topic | ANA / EVA | Karel5 |
|---|---|---|
| Process / pipeline JSON | `App/Hris.Eva/Pipeline/Definice/*.v<N>.json`, `PipelineDefinice.cs` | `src/Karel5.Engine/Pipelines/PipelineDefinition.cs`, `cases/*/reference-pipeline.json` |
| Engine | `App/Hris.Eva/Pipeline/PipelineMotor.cs` | `src/Karel5.Engine/Pipelines/PipelineRunner.cs` |
| Step executors | `PipelineVykonavatele.cs`, `PipelinePorty.cs` | n/a |
| Tools | `App/Hris.Agent/.../AkceKatalog.cs` (agent actions) | `src/Karel5.Engine/Tools/` (23 data tools) |
| Agent loop | `App/Hris.Agent/AgentRunner.cs`, `App/Hris.Data.Stavba/EvaLoop.cs` | `src/Karel5.Agent/KarelLoop.cs` |
| Narrow agent profiles | `App/Hris.Eva/Lifebook/`, `ProfilBehu.cs` | n/a |
| Gates | `Hris.Data/Gates/` | `src/Karel5.Engine/Gates/` |
| Outputs / projections | `Hris.Data/Moduly/Kontrakty.cs` (P7) | `src/Karel5.Api/Run/SqlOutputWriter.cs` |
| Design docs | `.doc/EVA/architektura.md`, `.doc/EVA/jak-eva-funguje.md`, `.doc/EVA/tickety/2026-10-23-agenticke-rizeni/architektura-pipeline-2026-10-24.md` | `docs/analysis-2026-10-16.md`, `docs/adaptive-pipeline-2026-10-16.md` |
