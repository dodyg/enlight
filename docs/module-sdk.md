# Module SDK

H04. A module is a folder with a manifest and JavaScript, packed into a [package](plugin-packages.md). [sdk/checklist](../sdk/checklist) is the sample: an activity type, a validator and a command.

## Folder

| Path | Content | Packed |
| --- | --- | --- |
| `manifest.json` | The [manifest](../src/Enlight.Plugin.Abstractions/plugin-manifest.schema.json). | Yes |
| `editor/` | The code named by `entry.editor`. | Yes |
| `player/` | The code named by `entry.player`. | Yes |
| `assets/` | Reserved for learner files. | Yes |
| `sample.json` | An activity payload for the test host. | No |

What code can register, what it is given and what it may ask for is in [running package code](plugin-packages.md#running-package-code). Nothing else of the application is reachable. An activity keeps its data in its payload, which the course preserves byte for byte, also while the module is off, missing or uninstalled.

## Activity editor panels (MOD02)

The desktop supports a version 1 `panel` inside an activity declaration. Start with a generated note module or add this to the `activity` object of a package with a `text` property named `note`.

```json
{
  "schemaVersion": 1,
  "triggers": ["completed"],
  "maxStateCharacters": 0,
  "learner": { "note": "text" },
  "panel": {
    "version": 1,
    "fields": [
      { "name": "note", "label": "Note text", "hint": "Write for the learner.", "transform": "trim" }
    ]
  }
}
```

The host renders fields in panel order, followed by any remaining learner fields. Omit the panel to keep the standard editor. Use 1 to 30 unique field names from this activity. Labels and optional hints are single lines of at most 80 characters. For a single text field choose an optional `trim`, `uppercase` or `lowercase` action. The author must press the action button. The change follows the standard draft and undo workflow.

The panel version is independent of the activity schema version. Unsupported panel versions, undeclared properties and incompatible transforms fail validation. Use this extension only with desktop versions that understand the new manifest field. The host reads it from the resolved, trusted package. Panel metadata never grants new permissions or enters the learner payload. Keep secrets out of learner fields. Package scripts still use the existing permission broker and worker.

## Developer workflow (MOD03)

From the repository root, create a starter activity with a fixture, check its package and run the sandbox console.

```powershell
dotnet run --project tools/Enlight.ModuleHost -c Release -- new examples/note org.example.note
dotnet run --project tools/Enlight.ModuleHost -c Release -- lint examples/note
dotnet run --project tools/Enlight.ModuleHost -c Release -- console examples/note --worker artifacts/worker/Enlight.Scripting.Worker.exe
```

The console accepts `lint`, `test` and `quit`. Edit the files between commands. Lint verifies the packed folder in temporary developer mode and reports host compatibility, contributions, dependencies and permissions. Test reloads the fixture in an isolated course and runs the worker. It grants declared permissions only on the temporary device. Check actual player behavior separately.

### Signed offline catalogs

Keep one publisher per repository directory. Put its signed `.enlplugin` files there. Keep the private key outside that directory. Recipients should obtain the public key independently.

```powershell
dotnet run --project tools/Enlight.ModuleHost -c Release -- catalog packages Sample --key publisher.pem
dotnet run --project tools/Enlight.ModuleHost -c Release -- verify packages Sample --public publisher-public.pem
```

Catalog verifies every signature and signs a sorted inventory of package IDs, versions and content digests as `catalog.sig`. Verify rechecks signatures, recomputes the inventory and rejects additions, removals, duplicate identities or changed content. Both commands report compatibility with the current host API. Copy the complete directory for offline distribution. Use Modules to review publisher trust and install selected packages separately. There is no background discovery or automatic installation.

Run `./tools/Test-ModuleSdk.ps1 -Worker artifacts/worker/Enlight.Scripting.Worker.exe` to rehearse this flow with an ephemeral key.

## In-app help

A module can include a `help` array in its manifest. The [checklist sample](../sdk/checklist/manifest.json) shows the format. Each entry has a unique `title` and a `markdown` string. Use up to 20 topics, 80 characters per title and 50,000 characters per body. Keep the title on one line. The desktop displays the body as plain text, so write short instructions that make sense without formatting or external links.

When a trusted course has the package enabled and resolved, open **Help → Module guides** to read its topics. Search covers the title, instructions, publisher and module ID. The reader uses the verified manifest without starting the worker. Close and reopen Help after a module change.

## Learner side

An activity reaches learners when the manifest names `entry.player` and declares under the activity's `learner` which payload properties they receive:

```json
"activity": { "schemaVersion": 1, "triggers": ["completed"], "maxStateCharacters": 200, "learner": { "items": "texts" } }
```

| Type | Value |
| --- | --- |
| `text` | A string of at most 10,000 characters. |
| `texts` | At most 100 such strings. |
| `number`, `flag` | A number, or true or false. |

Every declared property has to be there in its type. Nothing else of the payload leaves the course, and no module code runs to build learner data. Triggers are `view`, `acknowledge` or `completed`.

`entry.player` is one script, loaded in a [sandboxed frame](player-contract.md#hosted-frames) without an origin. It reaches no network, storage, desktop or LMS API, has no inline styles and cannot load further files. It calls `enlightComponent(({ root, data, state, complete, save }) => …)`. `save` takes an object; one whose JSON is longer than `maxStateCharacters` (at most 4096) is ignored. Publishing counts that size against each target's saved-progress limit, and reads `src=`, `href=` or `import` followed by a quoted path in the script as a file the package has to hold.

The code is delivered and previewed only for a course that is trusted here, with the module enabled, pinned, not blocked, and the package unchanged and accepted by the signing rules. It goes into each package as `modules/<id>.js` with the module's name, version, publisher and licence in `modules/NOTICES.txt`.

## In the editor

Once a course uses the module, is trusted and may run it, the command palette (Ctrl+K) offers **Insert** with the module's name, and the editor shows one field for each declared property, under the property's name. A new activity starts with "New text", one "New item", 0 or off, and with the module's first player trigger. It is required when that trigger is `completed`.

Only a property the author changes is written. Properties the module does not declare stay, and an activity that is only looked at keeps its payload byte for byte. Without the module the editor keeps the title, completion rules and placement editable and leaves the content alone.

Ctrl+K also lists installed commands for trusted courses. Each item shows the module name and command title. Selection checks the current lock and grants again before invoking the worker. The editor reports elapsed time and the command’s notices or failure. A changed version requires fresh approval.

## Test

For a learner activity the host reads the verified player file and projects the sample through the same allowlist as delivery. Missing fields, malformed projections, error findings and worker failures fail the check. Warnings alone are allowed. Exercise the JavaScript itself in the browser fixtures. Changing a used activity schema is blocked even when a migration is declared, until an atomic migration implementation exists.

Publish the worker once, then run the module the way publishing does:

```powershell
dotnet publish src/Enlight.Scripting.Worker -r win-x64 -c Release --self-contained true -p:PublishSingleFile=true -o artifacts/worker
```

```powershell
dotnet run --project tools/Enlight.ModuleHost -c Release -- test sdk/checklist --worker artifacts/worker/Enlight.Scripting.Worker.exe
```

The test host installs the folder into a temporary device, puts one activity with `sample.json` into a course, approves the declared permissions, runs the publish checks and then every command. It prints findings and notices, and exits with 1 when the module fails.

## Pack and sign

```powershell
dotnet run --project tools/Enlight.ModuleHost -c Release -- pack sdk/checklist checklist.enlplugin --key publisher.pem
```

`publisher.pem` is an ECDSA private key that stays with the publisher. An author accepts the matching public key under the publisher's name in the module manager. Without `--key` the package is unsigned and loads only in developer mode.

## Versions

A course locks one version and its content digest. Changing the content needs a new version. A newer activity `schemaVersion` is offered for a course only when the manifest lists a migration from the stored version to it. The host does not run migrations: the module has to read what the course holds.

## Not yet

The test host does not check the learner side. A module has one player file and no learner assets. Editor panels customize existing activity properties. New native widget types, themes, navigation and publishers remain unavailable to packages. No real LMS has loaded a module's frame.
