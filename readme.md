<p align="center">
  <img src="assets/inception/noclue-levels.svg" width="100%" alt="NoCLUE: an animated dive through three levels. Level 1 is the process pipeline, level 2 the deterministic sub-pipeline inside one of its steps, level 3 the logic inside one tool. A kick brings the results back to the surface.">
</p>

<p align="center">
  <b>Hackathon team NoCLUE</b> · plant an idea, wake up with a pipeline
</p>

<p align="center">
  📄 <a href="https://ahojsvete81.github.io/noclue/noclue-brief.html">Architecture brief</a>
  &nbsp;·&nbsp;
  📝 <a href="docs/architecture-proposal.md">Proposal</a>
  &nbsp;·&nbsp;
  🧪 <a href="docs/examples/">Example pipelines</a>
</p>

---

## 🌀 The concept: a pipeline within a pipeline

In the film *Inception*, a team goes **deeper and deeper**: a dream inside a dream inside a dream.
NoCLUE works the same way with pipelines. The user **plants an idea**, and NoCLUE grows it into a process pipeline.
Some steps of that pipeline are **deterministic**, and each of them is a whole pipeline of its own.

```mermaid
flowchart TB
    subgraph L1["LEVEL 1 · process pipeline · days, people in the loop"]
        direction LR
        A1["👤 Upload attendance"] --> A2["⚙️ Compute overtime"] --> A3["🤖 Flag anomalies"] --> A4["👤 Manager decides"] --> A5["⚙️ Apply & pay out"] --> A6["🤖 Write summary"]
    end
    subgraph L2["LEVEL 2 · deterministic sub-pipeline · seconds"]
        direction LR
        B1["load_csv"] --> B2["normalize"] --> B3["join_contracts"] --> B4["overtime_calc"] --> B5["expect"] --> B6["gate"]
    end
    subgraph L3["LEVEL 3 · tool logic · milliseconds"]
        direction LR
        C1["group by employee"] --> C2["sum hours"] --> C3["− contract hours"] --> C4["max(0, x)"] --> C5["round to ¼ h"]
    end
    A2 -. "go deeper" .-> L2
    B4 -. "go deeper" .-> L3
    A6 == "kick: results back to the surface" ==> OUT["📤 Report / projection"]
```

### 🎬 From the film to NoCLUE

| In the film | In NoCLUE |
|---|---|
| 💭 **Inception**: plant an idea so deep it feels like your own | The user describes an idea in plain language. NoCLUE turns it into a pipeline the user recognises as theirs |
| 📐 **The architect** designs the levels of the dream | The **AI designer** builds the pipeline and its deterministic sub-pipelines at authoring time |
| 🌀 **A dream within a dream** | A **pipeline within a pipeline**: a deterministic step holds a sub-pipeline of tools, and a tool holds its own logic |
| ⏳ **Time runs differently** on each level | Level 1 takes days (people decide), level 2 seconds, level 3 milliseconds |
| 🪀 **The totem** tells a dream from reality | **Expectations and gates** tell computed facts from model guesses. Numbers never come from an LLM |
| 🔔 **The kick** wakes everyone up level by level | Results ride back up the levels into the **output**: a report or a projection |
| ♾️ **Limbo**: go too deep and you get lost | Unbounded nesting or agent loops. NoCLUE caps depth and steps |

## 🧩 The challenge: a 6-step pipeline

| Kind | Steps | Who does the work |
|---|:---:|---|
| 👤 **User** | 2 | A person enters input or makes a decision |
| 🤖 **Agentic** | 2 | An AI agent evaluates one narrow piece of judgement work |
| ⚙️ **Deterministic** | 2 | A sub-pipeline of data tools, designed by AI at authoring time, then frozen |

A **deterministic step** is itself a small data pipeline, like the ones in Karel5. It has tools for manipulating data and tools for more complex logic, so it always computes the same result from the same input.

### Example: monthly overtime review

| # | Kind | Step | Produces |
|:---:|---|---|---|
| 1 | 👤 User | Choose month and upload attendance | `month`, `attendance.csv` |
| 2 | ⚙️ Deterministic | Compute overtime per employee | `overtime_by_employee` |
| 3 | 🤖 Agent | Classify unusual overtime | `findings[]` with evidence |
| 4 | 👤 User | Manager decides on findings | `decisions[]` |
| 5 | ⚙️ Deterministic | Apply decisions and compute payout | `payout_lines`, `dept_summary` |
| 6 | 🤖 Agent | Write management summary | report narrative |

## 📤 The kick: outputs and projections

Every run ends with results travelling back up to the surface. Which kinds of output make sense is part of the analysis:

- **Report**: an HTML or PDF summary for people
- **Export**: files such as `payout_lines.csv`
- **Projection**: writing results into another system (preview → confirm → undo)

## 📚 Materials

| What | Where |
|---|---|
| Architecture brief (interactive) | [docs/noclue-brief.html](https://ahojsvete81.github.io/noclue/noclue-brief.html) |
| Architecture proposal | [docs/architecture-proposal.md](docs/architecture-proposal.md) |
| Example pipeline definitions | [docs/examples/](docs/examples/) |
| Banner generator (animated SVG) | [assets/inception/make_banner.py](assets/inception/make_banner.py) |

## 🗂️ Repository layout

```text
noclue/
├── readme.md                     you are here (level 0)
├── assets/inception/             animated "levels" banner + its generator
└── docs/
    ├── architecture-proposal.md  discussion material for the architecture session
    ├── noclue-brief.html         visual brief (GitHub Pages)
    └── examples/                 sample process and data pipeline JSON
```

<details>
<summary><b>📜 Original assignment</b> (as written)</summary>

<br>

I would like to prepare an analysis for an architecture discussion at the hackathon, based on this assignment.

The original idea was to build some kind of process pipeline or data pipeline, like the one we have in the EVA agentic integration in the ANA project (`C:\_git\ANA`).

But I would like to make it more interesting.

I want a small demo project called NoCLUE, used for designing and running process pipelines.

The user describes their ideas and thoughts, and the data sources the pipeline can connect to, either read or write.

A typical pipeline consists of different blocks. We have Tools for this, for example in the Karel5 project (`C:\_git\Karel5`).

The assignment: a user wants to design a process pipeline with 6 steps.

- 2 steps are entered by the user
- 2 steps are evaluated by an agent
- 2 steps are deterministic

A deterministic step is another sub-pipeline, like our data pipeline in the Karel5 project. It is designed at AI authoring time and has tools for manipulating data and tools for implementing more complex logic.

The whole process pipeline then produces an output, either a report or some other projection. The options for outputs and projections will also be interesting to analyze.

Prepare materials for this idea in English, and a Claude artifact as well.

</details>

---

<p align="center"><sub>Team <b>NoCLUE</b> · visual style inspired by the film <i>Inception</i> (2010); all graphics are original.</sub></p>
