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

## Built-in desktop modules

Open **Modules** in a writable course and clear or tick **This course** beside a module. Review the proposed change and confirm it. The change takes effect when you return to the editor. **Block** overrides course settings, including for courses opened later. **Allow on this device** restores each course’s own choice.

| Module | What turning it off removes | What stays |
| --- | --- | --- |
| Media library | Library media list, media insertion commands and bulk replacement | Existing media, playback, captions, descriptions and transcripts |
| Block templates | Template list, saving, insertion and removal | Saved templates on the device and content already inserted |
| Appearance editor | Appearance controls and command | Applied colours, type, spacing and logo, including in preview |
| SCORM 1.2 | New 1.2 builds and edition selection | Presets, release history and the independent 2004 publisher |
| SCORM 2004 4th Edition | New 2004 builds and edition selection | Presets, release history and the independent 1.2 publisher |

The Library entry disappears when both library modules are off. Publish disappears when both publishers are off. The outline, content editors, course checks, saving, recovery, local preview, archive export and module manager stay available.

### New course defaults

In **Modules**, tick **New courses** beside the tools to enable when creating a blank or starter course. Changes save immediately on this device. **Restore new course defaults** ticks every built-in tool again. A blocked tool can still be checked here. It stays unavailable on this device until you allow it.

New courses record disabled tools in the course lock at creation. Unpinned built-ins remain enabled for compatibility. Changing the defaults never changes an open or saved course. Save As and archive import keep the source course's choices. To change one course, open it and use **Turn on** or **Turn off** under **Available modules**.

Opening a course does not write pins. An explicit course change stores the built-in version, manifest digest and enabled state in the existing lock. Built-in IDs are reserved. These compiled tools run independently of trust in course packages. Enabling a tool cannot grant permission to an installed package.

## Opening a course

For course packages, resolution uses only what the project pins and enables, including dependencies. A module with a problem is left out with everything that needs it, and each problem carries the chain to its cause.

| Mode | When | Course packages |
| --- | --- | --- |
| Restricted | The course is not trusted on this device. | None run. |
| Safe | Trusted, safe mode asked for. | Optional modules stay off. |
| Trusted | Trusted. | The resolved ones, dependencies first. |

On **Courses**, select **Safe mode for this session** before creating, opening or importing a course. All built-in tools pause, including the publishers. Required packages still need trust and permission. To restore optional tools, close the course, clear the checkbox and reopen, or restart Enlight. Safe mode itself writes no pins, defaults or trust decisions.

Device rules (denied modules, publisher keys, developer mode, trusted courses) are kept in one device-local file. Trust is bound to the course folder, its ID and its enabled package pins.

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

The host answers two requests. `enlight.ui.notify(text)` needs no permission. `enlight.course.outline()` needs `course.read`, declared in the manifest and approved for the project and package digest. The worker uses the course and lock approved during resolution. The broker checks course trust, device blocks, publisher trust and grants before execution, at each request and before accepting a result. Revocation blocks subsequent requests and discards pending results. A module that asks for any other permission is not activated.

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
