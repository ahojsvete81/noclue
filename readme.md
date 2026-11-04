<p align="center">
  <a href="https://ahojsvete81.github.io/noclue/mascot/">
    <picture>
      <source srcset="assets/mascot/noclue-bot.webp" type="image/webp">
      <img src="assets/mascot/noclue-bot.gif" width="400" alt="Clue-bot, the NoCLUE mascot: a detective robot searches with a magnifying glass, has no clue, then gets an idea">
    </picture>
  </a>
</p>

<h1 align="center">NoCLUE</h1>

<p align="center">
  <b>Hackathon team</b> · we start with no clue and end with a pipeline 💡
</p>

<p align="center">
  🕹️ <a href="https://ahojsvete81.github.io/noclue/mascot/">Play with Clue-bot in 3D</a>
  &nbsp;·&nbsp;
  📄 <a href="https://ahojsvete81.github.io/noclue/noclue-brief.html">Architecture brief</a>
  &nbsp;·&nbsp;
  📝 <a href="docs/architecture-proposal.md">Proposal</a>
</p>

---

## 💡 The idea

**NoCLUE** is a small demo project for **designing and running process pipelines**.

1. A user describes their ideas in plain language and connects the **data sources** the pipeline may **read** from or **write** to.
2. NoCLUE designs a **process pipeline** from reusable blocks (tools, like the ones in our Karel5 project).
3. The pipeline runs with **people, agents and deterministic sub-pipelines** working together.
4. Every run ends in an **output**: a report, or a projection into another system.

> The starting point was a classic process or data pipeline, like the EVA agentic integration in ANA.
> NoCLUE aims to make it more interesting by letting the user author the process themselves.

```mermaid
flowchart LR
    A["🗣️ Describe<br/>ideas + data sources"] --> B["🧠 Design<br/>AI builds the pipeline"]
    B --> C["▶️ Run<br/>6 steps"]
    C --> D["📤 Output<br/>report / projection"]
```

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

## 📤 Outputs and projections

The whole pipeline produces an output. Which kinds of output make sense is part of the analysis:

- **Report**: an HTML or PDF summary for people
- **Export**: files such as `payout_lines.csv`
- **Projection**: writing results into another system (preview → confirm → undo)

## 📚 Materials

| What | Where |
|---|---|
| Architecture brief (interactive) | [docs/noclue-brief.html](https://ahojsvete81.github.io/noclue/noclue-brief.html) |
| Architecture proposal | [docs/architecture-proposal.md](docs/architecture-proposal.md) |
| Example pipeline definitions | [docs/examples/](docs/examples/) |
| Clue-bot, interactive 3D mascot | [docs/mascot/](https://ahojsvete81.github.io/noclue/mascot/) |
| Mascot source (Blender script) | [assets/mascot/noclue_mascot.py](assets/mascot/noclue_mascot.py) |

## 🗂️ Repository layout

```text
noclue/
├── readme.md                     you are here
├── assets/mascot/                README animation + Blender source
└── docs/
    ├── architecture-proposal.md  discussion material for the architecture session
    ├── noclue-brief.html         visual brief (GitHub Pages)
    ├── examples/                 sample process and data pipeline JSON
    └── mascot/                   interactive three.js mascot (GitHub Pages)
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

<p align="center"><sub>Made with 🧠, ☕ and zero clues by team <b>NoCLUE</b>.</sub></p>
