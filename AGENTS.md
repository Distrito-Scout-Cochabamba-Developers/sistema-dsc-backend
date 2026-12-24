## Documentation

- Specs, tickets and progress live only in Azure DevOps Boards. Don't create feature docs, trackers or plans in the repo.
- Vocabulary goes in `GLOSSARY.md`; how it works stays in code and tests.
- Write an ADR in `docs/adr/` only when a decision is hard to reverse, surprising without context, and the result of a real trade-off.

## Agent skills

### Issue tracker

Track work items in Azure DevOps Boards (org: wimpi, project: Sistema Distrito Scout Cochabamba) via azure-devops MCP. See `docs/agents/issue-tracker.md`.

### Triage labels

When triaging or publishing work items, use the Azure DevOps tags in `docs/agents/triage-labels.md`.

### Domain docs

Use the single-context domain-docs layout. Read relevant glossary terms and ADRs before domain or architecture work; missing docs are fine. See `docs/agents/domain.md`.
Al cambiar términos compartidos, actualiza y mantén sincronizados `GLOSSARY.md` y `../sistema-dsc-frontend/GLOSSARY.md`.
