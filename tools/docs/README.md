# Documentation JSON references

The archive exporter reads the exact `.gh` downloads without loading components, running Rhino, solving a definition, or modifying the source files.

From the repository root, with .NET 8, an installed Grasshopper `GH_IO.dll`, and Python:

```powershell
. ./tools/Resolve-RhinoRoot.ps1
$ghIo = Join-Path (Resolve-RhinoRoot -Major 9) 'Plug-ins/Grasshopper/GH_IO.dll'
dotnet run --project tools/docs/DefinitionArchiveExporter -- $ghIo docs/user-guide/examples/files .codex-temp/definition-json-export/xml
python tools/docs/build_json_references.py .codex-temp/definition-json-export/xml
```

Always export fresh XML immediately before rebuilding JSON. The builder attaches the current `.gh` hash, resolves every saved data wire, and records missing group members and omitted binary payloads. It preserves the existing example prose and component contracts. Schemas are maintained in `docs/user-guide/reference/`; their semantics are explained in `reading-json.md`.

Validate the generated files with a JSON Schema Draft 2020-12 validator before publishing. Also verify source hashes, node and parameter IDs, wire endpoints and ordering, and parity between embedded JSON and downloads. The schema alone cannot check graph references or simulation behavior.

## GH1 GitBook example refresh

From the repository root, with Rhino 9, Python 3, .NET 8 and `jsonschema` installed:

```powershell
./tools/docs/Refresh-Gh1GitBook.ps1
```

The command stages the 18 top-level `examples/v4/*.gh` files, exports GH_IO XML, captures native GH1 canvases in one isolated Rhino process, builds JSON and page tables, and validates source hashes, schema, wires, component links, loaded control values, image width and inline/download JSON parity. The output is under `.codex-temp/gh1-gitbook-refresh-YYYY-MM-DD/`; publication is a separate step. Use `-SkipCapture` only when the recorded source and plugin hashes still match.
