# Nuclei repository instructions

- Keep responses brief and practical.
- Do not pull from or push to GitHub unless the user explicitly asks.
- Preserve unrelated working-tree changes.
- Before the first GitHub push, confirm that the default branch is named `main`.
- Before a push, update `README.md` only for major features or material improvements; do not add minor-change notes.
- Use clear, commit-specific descriptions for committed files and folders.
- Do not store credentials, API keys, or private account information in the repository.
- Run relevant verification before claiming a code, packaging, or documentation change is complete.

## Nuclei 5

- Use the `nuclei5` branch and `src/v5/` for V5 development. Start with the [V5 build guide](src/v5/README.md) and [validation baseline](src/v5/BASELINE.md). Preserve the frozen internal package. Keep new results separate.
- D5 Studio Opaque and Luminous Honey 128 Translucent have visual approval for the frozen reference build. Repeat angle sweeps only after rendering changes or a reported defect. Visual approval alone does not establish performance or release readiness.
- Use the [offline checks](tools/benchmarks/README.md) where applicable. When local validation tools are available, follow their local preflight instructions. Report offline checks separately from live Rhino tests. Verify the exact loaded build for runtime claims. Preserve the installed V4 plugin.
- Keep private development history and local validation references off public branches. Do not publish private packages or install over a reference build without explicit authorization.

## Project folders

- Work inside this checkout. On the primary Windows machine the repository root is `C:\Nuclei`. Resolve paths from the repository root so other checkouts work too.
- Start each new effort in `development/<project-name>/`. Use a short lowercase name with hyphens, such as `development/voxel-preview/`. Continue an existing project when the work belongs there.
- Put prototypes, experiments, worktrees, scripts and build staging inside that project. Do not create sibling repositories at the drive root or new temporary folders at the repository root. Keep existing maintained files in their canonical locations. Integrate finished work into `src/`, `tools/`, `examples/`, `design/` or `docs/` as appropriate.
- Use project subfolders as needed. Keep reusable scripts in `tools/`, lasting results in `evidence/<milestone>/` and disposable output in `scratch/<run-id>/`. Never develop inside backups or releases.
- Check existing consumers before changing a path. If an older tool writes elsewhere, redirect it into the project or document the exception and its exact outputs. Verify its replacement before retiring the old path.

## Test output and retention

1. Before a run, create or update the project's `RETENTION.md`. Record the run path, owner, purpose, status, dependencies, evidence location and cleanup trigger. Use `TEMP` for disposable files, `KEEP` for durable work and `HOLD` for unresolved items. Give each hold a reason and a condition for resolving it.
2. Keep generated builds, copied test inputs, logs, buffers, profiles, screenshots, recordings and review variants in scratch. Never put original documents, approved assets or the sole copy of a dependency there.
3. Keep benchmark tools and a concise results document. Record the method, build and input identifiers, sample counts, measurements, verdict, limitations and how to generate fresh inputs. Summarize useful findings from failed experiments. Preserve maintained examples and required production inputs.
4. Before cleanup, verify that retained work functions without scratch. Check required paths and hashes. Close only processes you started. Remove only your own registered TEMP run after its trigger is met, with no pending review or unresolved dependency. Resolve the absolute path and verify it is inside that project's scratch directory. Never follow links, delete shared files or infer permission from age or folder names. Respect explicit instructions to keep files or await review.
5. Update the register and report what was retained, removed or held. Do not archive temporary runs. For legacy cleanup, show exact paths, proposed destinations, dependencies and reasons before acting.

## Publication

- Keep scratch out of Git and backups. Treat development folders as local by default. Check ignore coverage before staging. Stage only explicitly selected public paths and inspect the staged diff for private data, machine paths, generated binaries and unrelated edits.
- Keep private evidence, original user documents, calibration data, installers, local recovery references and crash records off public branches. Never mirror the repository or push all branches or tags.
- Confirm the destination branch and reviewed file list before publishing. Leave other branches unchanged. Source publication does not authorize a release, a Package Manager upload or Food4Rhino publication.

## Output locations

- Use `development/gh2-validation/scratch/` for validation runs and `development/gh2-layouts/scratch/` for layout reviews. Keep approved examples in the maintained examples tree. GitBook staging belongs in `development/gh1-gitbook/scratch/`.
- Renderer diagnostic files go to `development/renderer-diagnostics/scratch/<run-id>/`. The default Windows checkout is `C:\Nuclei`. For another checkout, set `NUCLEI_REPO_ROOT` to its absolute path before starting Rhino. Renderer probes use `development/renderer-probes/scratch/`. Keep the original benchmark source projects in place.
- Use Node.js with Playwright available to the project or via `NODE_PATH` for browser report checks. Keep screenshots and generated reports local.
- Preview rebuilds go to `development/preview-rebuild/scratch/<run-id>/`.
