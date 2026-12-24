# Security policy

## Reporting a vulnerability

Do not open a public issue. Use GitHub's private reporting: **Security > Report a vulnerability**. State the `tiagen` version, the TIA Portal version, the steps to reproduce and the impact. Remove project names, device names, addresses and passwords from logs and exports first.

## Supported versions

Fixes go into the latest version only.

## What the tool protects

- `topology`, `inspect` and `export` never save the source project.
- `apply`, `cax import` and `build` on an existing project archive it first, unless `--no-backup` is given.
- Safety (`F_*`) and Know-How protected blocks are not changed without `--allow-safety` or `--allow-protected`. A block whose protection cannot be read counts as protected.
- The MCP server grants these exceptions only through options given at its start (`tiagen mcp --allow-safety`, `--allow-protected`, `--allow-no-backup`). The connected client cannot grant them to itself.
- Passwords from a manifest are masked in plans, logs and MCP answers.

## What it does not protect

- A manifest stores passwords in plain text. Keep manifests of real plants out of public repositories.
- `tiagen` runs with the rights of the Windows user, and members of the `Siemens TIA Openness` group can change any project they can open.
- `tiagen` writes projects only. It does not download to a PLC, and a successful compilation does not prove that a program is safe for the machine.
