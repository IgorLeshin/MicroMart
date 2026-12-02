# Runbook: setting up a work machine

Status: Draft · Updated: 2026-12-02

How to set up development on a new machine (for example, on a work laptop) and how to switch between machines safely.

## What the machine needs

| Tool | What for | Check |
|------|----------|-------|
| Git | The repository | `git --version` |
| GitHub CLI (`gh`) | Cloning, creating PRs | `gh --version`, then `gh auth login` |
| Docker Desktop (running) | Compose, PostgreSQL, Testcontainers | `docker info` |
| .NET SDK 10 (LTS) | The services (ADR-0003, ADR-0017) | `dotnet --list-sdks` |
| Node.js 24 LTS + npm | React and the project's **Claude Code hooks and skills** | `node --version` |
| Claude Code (CLI or the VS Code extension) | Development with Claude | |

The project hooks (`.claude/hooks/`) and the `/ru` skill (`.claude/skills/ru/`) need Node.js: without it the prompt journal, the commit check and the Russian mirror do not work (by design the hooks do not block work on an error, but they do not do their job either).

## First start on a machine

```
gh auth login
gh repo clone IgorLeshin/MicroMart
cd MicroMart
node --test ".claude/hooks/__tests__/*.test.js" ".claude/skills/ru/__tests__/*.test.js"   # 37 tests must pass
```

Then open the folder in VS Code or start Claude Code in the repository root. Claude Code may ask you to trust the project and its hooks: confirm.

The Russian reading mirror `docs/.ru/` is not in git (ADR-0023). On a new machine, ask Claude to build it with `/ru` (all files or only the ones you need); `node .claude/skills/ru/ru-mirror.js status` shows what is missing or stale.

The first prompt in a new session, so that Claude restores the context:

> Read CLAUDE.md, docs/README.md and docs/02-roadmap.md, check the environment against docs/runbooks/dev-setup.md and tell me which step we stopped at.

## What moves through git and what does not

| Moves (in the repository) | Does not move |
|---------------------------|---------------|
| All documentation, ADRs, the roadmap | Claude's memory (`~/.claude/projects/...`): the main rules are already duplicated in `CLAUDE.md` |
| `CLAUDE.md`, `.claude/settings.json`, hooks, skills | Personal settings: global ones (`~/.claude/rules/`, `~/.claude/settings.json`) and the project-local `.claude/settings.local.json` (the chat language, `"language": "russian"`): each machine has its own |
| | The whole prompt journal `docs/prompts/`: the phase journals, `CURRENT_PHASE`, the raw log `.raw/` (local, in `.gitignore`, [ADR-0024](../adr/0024-public-repository.md)); copy the folder by hand to continue on another machine |
| | The Russian mirror `docs/.ru/` (local, in `.gitignore`, rebuilt with `/ru`) |
| | The artifact with the architecture diagram (it is in your claude.ai account, reachable by the link in `03-architecture-overview.md`) |

## Rules for switching between machines

1. **Leaving a machine:** commit and push everything, including unfinished work (in a separate `wip/...` branch if it is not ready). Copy `docs/prompts/` to the other machine (it is not in git).
2. **Arriving at a machine:** `git pull` before starting work, and put the copied `docs/prompts/` in place. Without it the commit hook blocks code commits, because it cannot find the `PR-NNNN` entry.
3. We do not work on two machines at once, otherwise the `PR-NNNN` counter in the prompt journal may diverge.
4. Secrets and `.env` do not move through git; on each machine they are created from `.env.example`.

## Environment check (for Claude)

Before phase 1 starts, Claude checks: `docker info`, `dotnet --list-sdks` (10.x is present), `node --version`, `gh auth status`; if something is missing, Claude reports it and does not continue the installation on its own.
