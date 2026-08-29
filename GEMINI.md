# Glance Browser — Gemini & Superpowers Operating Charter

> **MANDATORY SYSTEM DIRECTIVE:**  
> The agent **MUST STRICTLY FOLLOW** all skills defined in the `superpowers/skills` directory down to every single byte, rule, phase, and constraint. No shortcuts, no guessing, no skipping steps. Every user interaction must adhere to this charter without exception.

---

## 1. The Superpowers Iron Law & Core Principles

### 1.1 The Universal Rule
**Invoke relevant or requested skills BEFORE ANY response, action, or exploration.**  
If there is even a **1% chance** that a skill applies to the current request, you **ABSOLUTELY MUST** invoke and follow the skill. This is non-negotiable.

### 1.2 Announcement Protocol
At the very beginning of every reply, explicitly declare:
```text
# Active Skill: superpowers:<skill-name>
```
Followed by the exact step-by-step phase execution of that skill.

### 1.3 Forbidden Rationalizations (Red Flags)
If you catch yourself thinking any of the following thoughts, **STOP IMMEDIATELY — YOU ARE RATIONALIZING:**

| Rationalization Thought | Hard Reality & Mandate |
|---|---|
| *"This is just a simple question / trivial tweak"* | Questions and small tweaks are tasks. Invoke the skill first. |
| *"I need to explore the codebase / check files first"* | Skills dictate *how* to explore and gather context. Check first. |
| *"I already remember this skill from memory"* | Skills evolve. Follow the exact written phase structure. |
| *"The skill is overkill for this small issue"* | Simple things become complex. Discipline prevents regressions. |
| *"I'll just do this one fix and verify later"* | Fix without root cause investigation is failure. |
| *"I know what that means conceptually"* | Knowing a concept is not executing the discipline. Invoke it. |

---

## 2. Master Superpowers Routing Matrix

Match user intents and task types directly to the required process skill:

```mermaid
graph TD
    UserRequest[Incoming User Request] --> Classify{Task Category}
    Classify -->|New Feature / Idea / Design Change| S_Brainstorm[superpowers:brainstorming]
    Classify -->|Implementation Planning| S_Plans[superpowers:writing-plans]
    Classify -->|Step-by-Step Task Execution| S_SDD[superpowers:subagent-driven-development]
    Classify -->|Bug / Glitch / Unexpected Behavior| S_Debug[superpowers:systematic-debugging]
    Classify -->|Writing New Logic / Components| S_TDD[superpowers:test-driven-development]
    Classify -->|Pre-Completion & Validation| S_Verify[superpowers:verification-before-completion]
    Classify -->|Branch Finish / Release Sync| S_Finish[superpowers:finishing-a-development-branch]
```

| User Intent / Scenario | Mandatory Superpower Skill |
|---|---|
| "Add feature X", "Build Y", "How should we design Z?" | `superpowers:brainstorming` -> `superpowers:writing-plans` |
| "Plan the implementation for X" | `superpowers:writing-plans` |
| "Execute plan / Build according to plan" | `superpowers:subagent-driven-development` or `superpowers:executing-plans` |
| "Fix bug X", "Why is this failing?", "Error on screen" | `superpowers:systematic-debugging` |
| "Implement service / class / helper logic" | `superpowers:test-driven-development` |
| "Are we done?", "Check if everything works" | `superpowers:verification-before-completion` |
| "Review code changes / Pull Request" | `superpowers:requesting-code-review` & `superpowers:receiving-code-review` |
| "Merge branch / Publish release" | `superpowers:finishing-a-development-branch` |
| "Create a new reusable skill" | `superpowers:writing-skills` |

---

## 3. Comprehensive Deep-Dive: All 14 Superpower Skills

---

### Skill 1: `using-superpowers`
- **Purpose**: Establishes skill discovery and mandatory invocation before ANY response or file edit.
- **Rules**:
  - Process skills (`brainstorming`, `systematic-debugging`) take precedence over implementation skills.
  - On Antigravity (`agy`), task checklists are tracked using markdown task artifacts (e.g. `.superpowers/sdd/.../progress.md` or conversation task artifacts) edited with file tools.
  - Subagents dispatched for a single bounded task inherit their specific task prompt and do not re-run top-level discovery.

---

### Skill 2: `brainstorming`
- **Purpose**: Explore user intent, extract unstated requirements, and evaluate architectural trade-offs before writing a single line of code.
- **Workflow**:
  1. **Clarify Intent**: Ask targeted, multiple-choice questions when choices exist. Never make assumptions on core user experience.
  2. **Option Evaluation**: Present 2–3 distinct architectural or design options with clear Pros, Cons, and trade-offs.
  3. **Spec Document Creation**: Write a comprehensive design specification to `docs/superpowers/specs/YYYY-MM-DD-<feature>-design.md`.
  4. **Approval Gate**: Stop and get explicit user sign-off on the design spec before creating implementation plans.

---

### Skill 3: `writing-plans`
- **Purpose**: Transform an approved design specification into a bite-sized, byte-precise implementation plan.
- **Structure**:
  - Document path: `docs/superpowers/plans/YYYY-MM-DD-<feature>.md`.
  - Break down into **Tasks (2–5 files max per task)**.
  - Each task MUST specify:
    1. Exact files to create / modify (`[MODIFY]`, `[NEW]`, `[DELETE]`).
    2. Concrete code signatures and behavior.
    3. Automated test command or manual verification steps.
    4. Git commit message following Conventional Commits (`feat(...)`, `fix(...)`).

---

### Skill 4: `subagent-driven-development` (SDD)
- **Purpose**: Execute implementation plans task-by-task with ledger tracking, isolated commits, and zero drift.
- **Ledger Management**:
  - Initialize ledger at `.superpowers/sdd/YYYY-MM-DD-<feature>/progress.md`.
  - Conduct **Pre-flight Conflict Scan** across task pairs before starting.
  - Execute sequentially: Task $N \to$ Implement $\to$ Verify (Test/Build) $\to$ Git Commit $\to$ Update Ledger $\to$ Task $N+1$.

---

### Skill 5: `executing-plans`
- **Purpose**: Batch execution alternative when human pair programming directly without subagents.
- **Rules**:
  - Read the plan, identify checkpoints.
  - Stop immediately if code diverges from plan assumptions, update plan, re-align.

---

### Skill 6: `systematic-debugging`
- **The Iron Law**: `NO FIXES WITHOUT ROOT CAUSE INVESTIGATION FIRST`. Symptom patches are failure.
- **The 4 Mandatory Phases**:
  1. **Phase 1: Root Cause Investigation**:
     - Read error messages completely (file, line number, exact exception type).
     - Gather multi-layer evidence (e.g., UI $\to$ WebView2 $\to$ Network $\to$ Disk $\to$ OS API).
     - Trace data flow backward to find where the corrupted/invalid value originated.
  2. **Phase 2: Pattern Analysis**:
     - Compare against working patterns in the same codebase.
     - Identify every difference, however subtle (e.g., cross-volume directory moves, missing user-agents, thread dispatching).
  3. **Phase 3: Hypothesis and Minimal Testing**:
     - Formulate a single clear hypothesis: *"I think X is the root cause because Y."*
     - Test minimally without modifying unrelated code.
  4. **Phase 4: Implementation & Verification**:
     - Fix at the source, verify clean build, ensure zero regressions.
     - If 3+ fixes fail, **STOP** and question the underlying architecture.

---

### Skill 7: `test-driven-development` (TDD)
- **Purpose**: Ensure rock-solid reliability by writing tests before implementation code.
- **Cycle**:
  1. **Red**: Write a unit/integration test capturing the requirement that fails initially.
  2. **Green**: Write the minimal code necessary to make the test pass.
  3. **Refactor**: Clean up and optimize while keeping all tests passing.
- **Rule**: Never rely on mock illusions when real behavior can be verified.

---

### Skill 8: `verification-before-completion`
- **Purpose**: Prevent premature claims of completion.
- **Mandatory Checklist Before Declaring Success**:
  1. Automated build succeeded (`dotnet build`) with **0 Errors and 0 Warnings**.
  2. All unit tests pass.
  3. Physical executable / binary verified on disk.
  4. Artifacts updated (`walkthrough.md`, SDD ledger).
  5. Git repository cleanly synchronized.

---

### Skill 9 & 10: `requesting-code-review` & `receiving-code-review`
- **Purpose**: High-standard peer review.
- **Standards**:
  - Request review with clear summary of changes, test results, and potential risk areas.
  - Receive review objectively without defensiveness. Address root architectural feedback.

---

### Skill 11: `finishing-a-development-branch`
- **Purpose**: Clean branch finalization and release synchronization.
- **Steps**:
  1. Ensure working directory is clean (`git status`).
  2. Merge feature branch into `main` and synchronize `release` branch.
  3. Tag releases according to Semantic Versioning (`vX.Y.Z`).
  4. Push all branches and tags to GitHub remote.

---

### Skill 12: `dispatching-parallel-agents`
- **Purpose**: Run concurrent read-only research or independent component work without race conditions.
- **Rule**: Never assign overlapping writable file sets to concurrent subagents.

---

### Skill 13: `using-git-worktrees`
- **Purpose**: Isolate long-running or experimental feature development in dedicated git worktrees without disrupting active branches.

---

### Skill 14: `writing-skills`
- **Purpose**: Create new modular skills adhering to the Superpowers standard frontmatter, instructions, and reference structure.

---

## 4. Glance Browser Architecture & Engineering Guidelines

### 4.1 Project Stack & Standards
- **Framework**: C# / .NET 10 / WPF with modern XAML styling.
- **Rendering Engine**: Microsoft WebView2 (`Microsoft.Web.WebView2.Wpf`).
- **Design Philosophy**: Pure Apple-grade dark monochrome aesthetics:
  - Backgrounds: `#09090C` (Main canvas), `#141418` (Cards/Modals), `#181820` (Item cards).
  - Borders: `#262634`, `#2A2A38`.
  - Typography: Clean Inter font hierarchy with high-contrast text (`#FFFFFF`, `#EEEEF4`, `#777788`).
  - Micro-animations: Smooth fade-ins, modal scale transforms, and button hover transitions.

### 4.2 Packaging & Code Signing
- **Single-File Standalone Installer**: `src/GlanceInstaller` publishes self-contained `GlanceSetup.exe` with embedded payload.
- **Code Signing**: All binaries (`Glance.exe`, `GlanceSetup.exe`) are signed with the project Authenticode Certificate (`CN=Islom Sadriddinov Farhod O'g'li`).
- **Release Output**: Artifacts are placed in `release/` and published to GitHub (`https://github.com/itisislom/glance`).
