# docfx/guide Agent Guide

## Directory map

- Architecture map:
  - Authored Markdown pages provide guide content.
  - `toc.yml` exposes those pages in the DocFX guide navigation alongside the API reference.
- `start.md` is the current getting-started page and contains placeholder content; examples must use the public library API.
- `toc.yml` defines guide navigation; update its targets when pages are added, removed, or renamed.

## Coordination

- Coordinate examples that use new or changed APIs with the owner of `src/Omm` because examples must work with the produced assembly.

## Working rules

- Ensure guide steps can be reproduced with the current public library because readers follow them outside the repository.
- Update navigation when adding, moving, or deleting pages because `toc.yml` is the guide's entry-point list.
- Put user-facing explanations in this directory's Markdown files; leave generated API pages as API reference so they remain distinct from tutorials.

## Special file standards

- `start.md` is the current getting-started page and still contains placeholder content; use verified steps when completing it because it appears in navigation.
- `toc.yml` controls which pages appear in the guide section; paths must be valid relative to this directory because DocFX resolves them from here.

## Common tasks

- Minimum guide check: `docfx docfx/docfx.json` builds authored pages and validates links and navigation.
- Install or update DocFX: run `dotnet tool install -g docfx` for a first-time installation or `dotnet tool update -g docfx` to update it.
