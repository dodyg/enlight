# Module packages and course opening

H02. Code is in [Plugin.Hosting](../src/Enlight.Plugin.Hosting).

## Package

A ZIP named `*.enlplugin`, at most 64 MiB expanded and 1,000 files, with no directory entries or links.

| Entry | Content |
| --- | --- |
| `manifest.json` | The [manifest](../src/Enlight.Plugin.Abstractions/plugin-manifest.schema.json). |
| `checksums.json` | `{"files":[{"path":"…","size":0,"sha256":"…"}]}` for every other file except the signature. |
| `signature.sig` | ECDSA with SHA-256 over the bytes of `checksums.json`, in .NET's default fixed-length form. |

A project pins the SHA-256 of `checksums.json`. A key is accepted for one publisher name and verifies only packages of that publisher. No key ships with Enlight and there is no signing authority yet. Unsigned packages, and packages of publishers without a key here, load only in developer mode, never in a release build.

A dependency asks for an exact version or `^x.y.z`.

## Opening a course

Resolution uses only what the project pins and enables, including dependencies. A module with a problem is left out with everything that needs it, and each problem carries the chain to its cause.

| Mode | When | Modules |
| --- | --- | --- |
| Restricted | The course is not trusted on this device. | None run. |
| Safe | Trusted, safe mode asked for. | Optional modules stay off. |
| Trusted | Trusted. | The resolved ones, dependencies first. |

Device rules (denied modules, publisher keys, developer mode, trusted courses) are kept in one device-local file. Trust is bound to the course folder, its ID and its enabled pins.

## Running package code

H03. `entry.editor` is one JavaScript file. Activation runs nothing: contributions are registered from the manifest, and a worker starts only when one is used. Each use verifies the package again against the locked digest, under the signing policy of that moment, and runs the code in a new sandboxed worker.

A package can contribute these. A module that declares any other kind is not activated.

| Kind | Manifest | Registered in code with | Given | Returns |
| --- | --- | --- | --- | --- |
| Command | | `enlight.command(id, f)` | `null` | Ignored. |
| Validator | | `enlight.validator(id, f)` | `{activities}`, those of its own module | Findings. |
| Activity | `activity`: schema version, triggers, state size | `enlight.activity(id, f)` | One activity | Findings. |
| Listener | `on`: `courseOpened`, `courseSaved` or `activitySelected` | `enlight.listener(id, f)` | `{kind, nodeId}` | Ignored. |

A finding is `{severity, code, nodeId, message, repair}`. Publish checks run every validator and check every activity, opened or not. A module that is locked but cannot run them is an error.

The host answers two requests. `enlight.ui.notify(text)` needs no permission. `enlight.course.outline()` needs `course.read`, declared in the manifest and approved for the project and package digest. Approval is checked at each request, and a result made with an approval that was revoked meanwhile is discarded. A module that asks for any other permission is not activated.

### Worker protocol, version 1

The worker is started with `--module`. Each line of standard input and output is one JSON object. The host sends the request (code, contribution, argument and interpreter limits). The worker sends `call` messages, which the host answers with `result`, then one `done`. An unknown version, a longer line or more calls than allowed ends the run.

| Limit | Default |
| --- | --- |
| Time | 5 s |
| Characters of a message | 1,048,576 |
| Calls in a run | 100 |
| Statements, recursion | 1,000,000, 64 |
| Interpreter memory, process memory | 32 MiB, 256 MiB |

If the sandbox cannot be set up, nothing runs.

## Module manager

H04. **Modules**, on the start screen and in a course, installs packages from a file into a store on this device, where versions live side by side. No step needs a network.

| Action | Effect |
| --- | --- |
| Use a version | Locks it for the course with what it needs. Upgrade and rollback are the same action. |
| Turn off | Turns off the module and all that need it, after listing them and the affected activities. Pins are kept. |
| Uninstall | Removes one version from this device, after naming the recent courses that lock it. |
| Block, approve, trust | Device decisions. They are not part of a course. |

A change is shown before it is written, and is written in one transaction. It is refused when the course changed meanwhile, when a dependency cannot be met or when a version cannot read the stored activity data. The lock is not part of undo. A trusted course stays trusted through a change made here. A release build takes signed packages only.
