# Module SDK

H04. A module is a folder with a manifest and JavaScript, packed into a [package](plugin-packages.md). [sdk/checklist](../sdk/checklist) is the sample: an activity type, a validator and a command.

## Folder

| Path | Content | Packed |
| --- | --- | --- |
| `manifest.json` | The [manifest](../src/Enlight.Plugin.Abstractions/plugin-manifest.schema.json). | Yes |
| `editor/` | The code named by `entry.editor`. | Yes |
| `player/`, `assets/` | Reserved for learner code and files. | Yes |
| `sample.json` | An activity payload for the test host. | No |

What code can register, what it is given and what it may ask for is in [running package code](plugin-packages.md#running-package-code). Nothing else of the application is reachable. An activity keeps its data in its payload, which the course preserves byte for byte, also while the module is off, missing or uninstalled.

## Test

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

Player code of a module does not run until the preview host and bridge (L03). Packages cannot add fields, themes, navigation or publishers.
